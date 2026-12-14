"""Variant scope of get_products (finding 01, deployed 2026-12-14).

A backpack shown in black (one SKU on the card); "יש את הזול בעוד צבעים?" called get_products on the shown
SKU without a color. .NET returned that one SKU, the projection marked it allVariantsListed (1 of 1), and the
advisor said "only in black" — the catalog has it in black, navy and khaki. .NET now returns every active SKU
with the shown one first (variantScope shown_and_others) and the item's availability stays the shown SKU's.
These tests pin the Python side: what the model sees, which SKU each price belongs to, and when "only/none" is
supported (allVariantsListed) versus complete only within the asked color/size.
"""

import json
from typing import Any

from app.chat.schemas import DisplayedProduct
from tests.test_chat_orchestrator import ScriptedLlm, StubDotnet, call, final, make, sent_to, turn

BAG = [DisplayedProduct(position=1, ref="d1", product_id="40", variant_id="4013", name_he="תיק גב מתגלגל")]
COAT = [DisplayedProduct(position=1, ref="d1", product_id="34", variant_id="3469", name_he="מעיל גשם")]


def _sku(vid: str, code: str, name: str, size: str | None, price: str, stock: int, sale: str | None = None):
    return {
        "variantId": vid,
        "sku": f"SKU-{vid}",
        "colorCode": code,
        "colorNameHe": name,
        "size": {"system": "clothing_alpha", "label": size} if size else None,
        "price": price,
        "salePrice": sale,
        "effectivePrice": sale or price,
        "stockQuantity": stock,
        "isActive": True,
        "availability": "available" if stock else "out_of_stock",
        "matchedBranchIds": [],
        "variantVersion": f"v{vid}",
    }


def _item(pid: str, name: str, availability: str, variants: list[dict[str, Any]], scope: str, **kw: Any):
    item = {
        "productId": pid,
        "productVersion": "pv",
        "productSlug": f"slug-{pid}",
        "nameHe": name,
        "descriptionHe": "",
        "primaryCategoryCode": "bags",
        "availability": availability,
        "variantCount": kw.get("count", len(variants)),
        "variantsTruncated": kw.get("truncated", False),
        "variants": variants,
        "facts": [],
        "variantScope": scope,
    }
    return {"status": "success", "items": [item], "warnings": []}


# Three colors, no sizes; the khaki SKU has a different price and stock than the black one that was shown.
BAG_ALL = _item(
    "40",
    "תיק גב מתגלגל",
    "available",
    [
        _sku("4013", "black", "שחור", None, "209.90", 1),
        _sku("4014", "navy", "כחול נייבי", None, "209.90", 3),
        _sku("4015", "khaki", "חאקי", None, "199.90", 4),
    ],
    "shown_and_others",
)
# Two colors x four sizes (the raincoat): the shown SKU is charcoal M.
COAT_ALL = _item(
    "34",
    "מעיל גשם",
    "available",
    [_sku("3469", "charcoal", "אפור פחם", "M", "329.90", 36)]
    + [_sku(str(3470 + i), "charcoal", "אפור פחם", s, "329.90", 20) for i, s in enumerate(["L", "XL", "S"])]
    + [_sku(str(3473 + i), "sage", "ירוק מרווה", s, "329.90", 14) for i, s in enumerate(["S", "M", "L", "XL"])],
    "shown_and_others",
)
GENERAL = {"references": [{"kind": "position", "value": "1"}], "questionKind": "details"}


def _draft(text: str, recs: list[dict[str, str]]) -> str:
    return json.dumps(
        {
            "action": "answer",
            "conversational": "none",
            "recommendations": recs,
            "segments": [{"id": "s1", "text": text, "products": ["c1"]}],
            "claims": [],
        },
        ensure_ascii=False,
    )


async def _view(get_result: dict, displayed=BAG, args: dict | None = None, text: str = "יש בעוד צבעים?"):
    dotnet = StubDotnet(get=[get_result])
    llm = ScriptedLlm(
        call("get_products", args or GENERAL), final(_draft("יש.", [{"product": "c1", "variant": "c1.v1"}]))
    )
    response = await turn(make(llm, dotnet), text, displayed_products=displayed)
    return llm.received[1][0].response["items"][0], sent_to(dotnet), response


async def test_a_general_color_question_on_the_shown_sku_sees_every_color_of_the_product() -> None:
    view, sent, _ = await _view(BAG_ALL)
    assert sent["resolvedReferences"][0]["variantId"] == "4013" and "variantConstraints" not in sent
    assert view["variantScope"] == "shown_and_others" and view["shownVariant"] == "c1.v1"
    assert [v["color"] for v in view["variants"]] == ["שחור", "כחול נייבי", "חאקי"]
    assert view["allVariantsListed"] is True  # every SKU: "only black" would now be visibly false


async def test_a_general_size_question_on_a_color_and_size_product_sees_every_combination() -> None:
    view, _, _ = await _view(COAT_ALL, COAT, text="באילו צבעים ומידות יש אותו?")
    pairs = {(v["color"], v["size"]) for v in view["variants"]}
    assert ("ירוק מרווה", "M") in pairs and ("אפור פחם", "M") in pairs and len(pairs) == 8
    assert view["shownVariant"] == "c1.v1" and view["variants"][0]["size"] == "M"
    assert view["allVariantsListed"] is True and "sizes" not in view


async def test_each_skus_price_and_stock_stay_with_that_sku() -> None:
    """Khaki is cheaper and has more stock than the shown black SKU: the answer's price for khaki is khaki's."""
    dotnet = StubDotnet(get=[BAG_ALL])
    answer = _draft(
        "כן, יש אותו גם בחאקי ב-{{c1.v3.price}} ובכחול נייבי.", [{"product": "c1", "variant": "c1.v3"}]
    )
    llm = ScriptedLlm(call("get_products", GENERAL), final(answer))
    response = await turn(make(llm, dotnet), "יש את הזול בעוד צבעים?", displayed_products=BAG)
    view = llm.received[1][0].response["items"][0]
    assert [(v["color"], v["price"], v["stock"]) for v in view["variants"]] == [
        ("שחור", "209.90", 1),
        ("כחול נייבי", "209.90", 3),
        ("חאקי", "199.90", 4),
    ]
    assert response.verification == "verified"
    assert "199.90 ₪" in response.text and "209.90" not in response.text
    assert response.products[0].color_name == "חאקי" and response.products[0].variant_id == "4015"


async def test_a_specific_sku_question_keeps_the_shown_sku_first_with_its_own_availability() -> None:
    """"Is it in stock?" about the shown SKU: the item's availability is that SKU's (sold out here), even though
    other colors are in stock and listed after it."""
    sold_out = json.loads(json.dumps(BAG_ALL))
    sold_out["items"][0]["availability"] = "out_of_stock"
    sold_out["items"][0]["variants"][0] |= {"stockQuantity": 0, "availability": "out_of_stock"}
    view, _, _ = await _view(sold_out, args={**GENERAL, "questionKind": "availability"}, text="יש במלאי?")
    assert view["availability"] == "out_of_stock" and view["shownVariant"] == "c1.v1"
    assert view["variants"][0] == {
        "ref": "c1.v1", "color": "שחור", "price": "209.90", "onSale": False, "stock": 0,
        "availability": "out_of_stock",
    }  # fmt: skip
    assert all(v["stock"] > 0 for v in view["variants"][1:])


async def test_an_inactive_shown_sku_is_not_listed_and_is_marked_so() -> None:
    gone = json.loads(json.dumps(BAG_ALL))
    gone["items"][0]["availability"] = "unavailable"
    gone["items"][0]["variants"] = gone["items"][0]["variants"][1:]
    gone["items"][0]["variantCount"] = 2
    view, _, _ = await _view(gone)
    assert view["availability"] == "unavailable" and view["shownVariant"] == "not_active"
    assert [v["color"] for v in view["variants"]] == ["כחול נייבי", "חאקי"]


async def test_a_truncated_list_is_never_presented_as_every_color() -> None:
    cut = json.loads(json.dumps(BAG_ALL))
    cut["items"][0] |= {"variantCount": 24, "variantsTruncated": True}
    view, _, _ = await _view(cut)
    assert view["allVariantsListed"] is False


async def test_colors_in_an_asked_size_are_complete_for_that_size_only() -> None:
    """"באילו צבעים יש במידה M?": the SKUs in M (both colors). Complete for M; not every size of the product."""
    in_m = _item(
        "34",
        "מעיל גשם",
        "available",
        [_sku("3469", "charcoal", "אפור פחם", "M", "329.90", 36), _sku("3474", "sage", "ירוק מרווה", "M", "329.90", 14)],
        "requested",
    )
    args = {
        **GENERAL,
        "variantConstraints": [
            {"field": "size", "operator": "eq", "values": ["clothing_alpha:M"], "sourceText": "במידה M"}
        ],
    }
    view, sent, _ = await _view(in_m, COAT, args, "באילו צבעים יש במידה M?")
    assert sent["variantConstraints"][0]["values"] == ["clothing_alpha:M"]
    assert [v["color"] for v in view["variants"]] == ["אפור פחם", "ירוק מרווה"]
    assert view["allVariantsListed"] is False and view["allInAskedColorSizeListed"] is True
    assert "sizes" not in view and "shownVariant" not in view


async def test_sizes_in_an_asked_color_without_sizes_do_not_claim_the_product_has_no_sizes() -> None:
    """A subset (one color) whose SKUs have no size says nothing about the product's sizes ("sizes": "none" needs
    every SKU)."""
    khaki = _item("40", "תיק גב מתגלגל", "available", [_sku("4015", "khaki", "חאקי", None, "209.90", 4)], "requested")
    args = {
        **GENERAL,
        "variantConstraints": [{"field": "color", "operator": "eq", "values": ["khaki"], "sourceText": "בחאקי"}],
    }
    view, _, _ = await _view(khaki, args=args, text="יש אותו בחאקי?")
    assert view["availability"] == "available" and view["variants"][0]["color"] == "חאקי"
    assert view["allVariantsListed"] is False and "sizes" not in view


async def test_a_question_without_a_shown_sku_lists_the_whole_product_as_before() -> None:
    """A reference without a SKU (no constraint) is the whole product, unchanged ("requested", every SKU)."""
    whole = json.loads(json.dumps(BAG_ALL))
    whole["items"][0]["variantScope"] = "requested"
    view, _, _ = await _view(whole)
    assert view["allVariantsListed"] is True and "shownVariant" not in view and "variantScope" not in view
