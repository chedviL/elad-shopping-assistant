"""Conversation continuity (deployed conversation 1dcf9a22, 2026-12-13).

Turn 1 showed a quilted coat in sand (one SKU on the card). Turn 2, "יש את זה בשחור?", called
get_products on that coat with a color constraint. .NET checked the constraint against the shown
SKU only and answered not_carried with no SKUs; the model's honest "no black" had nothing to stand
on, the audit blocked it, and the fallback found no product to show: the customer got
"לא הצלחתי להשלים את הבקשה". .NET now checks every SKU of the product and, when none matches,
lists what the product does come in (variantScope other_options). These tests pin the Python side.
"""

import json
from typing import Any

from app.chat.schemas import DisplayedProduct, RecentMessage
from tests.test_chat_orchestrator import ScriptedLlm, StubDotnet, call, final, make, sent_to, turn

COAT = [
    DisplayedProduct(position=1, ref="d1", product_id="31", variant_id="311", name_he="מעיל קווילט עם ברדס")
]
ASK_BLACK = {
    "references": [{"kind": "position", "value": "1"}],
    "questionKind": "availability",
    "variantConstraints": [{"field": "color", "operator": "eq", "values": ["black"], "sourceText": "בשחור"}],
}
GENERIC_ERROR = "לא הצלחתי להשלים את הבקשה"


def _sku(vid: str, sku: str, code: str, name: str, size: str, price: str, stock: int = 3) -> dict[str, Any]:
    return {
        "variantId": vid,
        "sku": sku,
        "colorCode": code,
        "colorNameHe": name,
        "size": {"system": "clothing_alpha", "label": size},
        "price": price,
        "salePrice": None,
        "effectivePrice": price,
        "stockQuantity": stock,
        "isActive": True,
        "availability": "available",
        "matchedBranchIds": [],
        "variantVersion": f"v{vid}",
    }


def _coat(availability: str, variants: list[dict[str, Any]], scope: str | None) -> dict[str, Any]:
    item = {
        "productId": "31",
        "productVersion": "pv",
        "productSlug": "quilted",
        "nameHe": "מעיל קווילט עם ברדס",
        "descriptionHe": "מעיל קווילט חם",
        "primaryCategoryCode": "coats",
        "availability": availability,
        "variantCount": len(variants),
        "variantsTruncated": False,
        "variants": variants,
        "facts": [],
    }
    if scope:
        item["variantScope"] = scope
    return {"status": "success", "items": [item], "warnings": []}


OTHER_OPTIONS = _coat(
    "not_carried",
    [
        _sku("312", "QLT-CH-M", "charcoal", "אפור פחם", "M", "489.90"),
        _sku("313", "QLT-FG-L", "forest_green", "ירוק יער", "L", "489.90"),
    ],
    "other_options",
)


def _draft(text: str, products: list[str], recs: list[dict[str, str]]) -> str:
    return json.dumps(
        {
            "action": "answer",
            "conversational": "none",
            "recommendations": recs,
            "segments": [{"id": "s1", "text": text, "products": products}],
            "claims": [],
        },
        ensure_ascii=False,
    )


def _blocking(segment: str = "s1") -> str:
    return json.dumps(
        {
            "verdict": "repair_required",
            "reviewedSegmentIds": [segment],
            "findings": [
                {
                    "segmentId": segment,
                    "surfaceText": "x",
                    "issueType": "unsupported",
                    "reason": "r",
                    "blocking": True,
                    "segmentRemovable": False,
                }
            ],
        }
    )


async def test_another_color_of_the_shown_product_is_asked_with_get_products_and_answered_honestly() -> None:
    """The original conversation: no black, and the colors it does come in, with live prices."""
    dotnet = StubDotnet(get=[OTHER_OPTIONS])
    answer = _draft(
        "את המעיל הזה אין בשחור. יש אותו באפור פחם, ב-{{c1.v1.price}}, וגם בירוק יער.",
        ["c1"],
        [{"product": "c1", "variant": "c1.v1"}],
    )
    llm = ScriptedLlm(call("get_products", ASK_BLACK), final(answer))
    response = await turn(make(llm, dotnet), "יש את זה בשחור?", displayed_products=COAT)

    sent = sent_to(dotnet)
    assert sent["resolvedReferences"][0]["productId"] == "31"
    assert sent["variantConstraints"][0]["values"] == ["black"]
    view = llm.received[1][0].response["items"][0]
    assert view["availability"] == "not_carried" and view["variantScope"] == "other_options"
    assert [v["color"] for v in view["variants"]] == ["אפור פחם", "ירוק יער"]  # the model sees what exists
    assert view["allVariantsListed"] is True  # ...and that this is every size and color of the product
    assert response.verification == "verified" and GENERIC_ERROR not in response.text
    assert "489.90 ₪" in response.text and response.products[0].color_name == "אפור פחם"
    assert response.displayed_list == "keep"  # a question about one product keeps "the first one"


async def test_a_follow_up_keeps_the_size_asked_earlier_quoted_from_the_earlier_customer_message() -> None:
    """A coat in size L, then "in black?": black AND L. The size is quoted from the customer's own earlier
    message (never the assistant's), so .NET can trace it."""
    dotnet = StubDotnet(get=[OTHER_OPTIONS])
    ask = {
        **ASK_BLACK,
        "variantConstraints": [
            *ASK_BLACK["variantConstraints"],
            {"field": "size", "operator": "eq", "values": ["clothing_alpha:L"], "sourceText": "במידה L"},
        ],
    }
    answer = _draft("בשחור במידה L אין.", ["c1"], [{"product": "c1", "variant": "c1.v1"}])
    llm = ScriptedLlm(call("get_products", ask), final(answer))
    history = [
        RecentMessage(role="user", text="מעיל חם במידה L", message_id="m1"),
        RecentMessage(role="assistant", text="במידה L יש מעיל קווילט", message_id="m1-a"),
    ]
    await turn(make(llm, dotnet), "יש את זה בשחור?", displayed_products=COAT, recent_messages=history)

    sent = sent_to(dotnet)
    assert [c["sourceText"] for c in sent["variantConstraints"]] == ["בשחור", "במידה L"]
    assert sent["contextMessages"] == [{"messageId": "m1", "text": "מעיל חם במידה L"}]


async def test_a_truncated_variant_list_is_marked_as_not_every_size_and_color() -> None:
    """A statement Not in X" holds for the whole product only when every SKU is listed (allVariantsListed)."""
    truncated = json.loads(json.dumps(OTHER_OPTIONS))
    truncated["items"][0]["variantCount"] = 14
    truncated["items"][0]["variantsTruncated"] = True
    dotnet = StubDotnet(get=[truncated])
    answer = _draft("את המעיל הזה אין בשחור.", ["c1"], [{"product": "c1", "variant": "c1.v1"}])
    llm = ScriptedLlm(call("get_products", ASK_BLACK), final(answer))
    await turn(make(llm, dotnet), "יש את זה בשחור?", displayed_products=COAT)

    view = llm.received[1][0].response["items"][0]
    assert view["variantCount"] == 14 and view["allVariantsListed"] is False


async def test_a_rejected_answer_about_another_color_falls_back_to_what_exists_not_an_error() -> None:
    dotnet = StubDotnet(get=[OTHER_OPTIONS])
    answer = _draft("אין בשחור, אבל יש בכל צבעי הקשת.", ["c1"], [])
    llm = ScriptedLlm(call("get_products", ASK_BLACK), final(answer), audits=[_blocking()])
    response = await turn(make(llm, dotnet), "יש את זה בשחור?", displayed_products=COAT)

    assert response.verification == "fallback" and GENERIC_ERROR not in response.text
    assert response.text.startswith("את מה שביקשת אין בדגם הזה")
    # The first option is the card (live price); the other one, which has no card, is listed once in the text.
    assert response.products[0].color_name == "אפור פחם" and response.products[0].effective_price == "489.90"
    assert "אפור פחם" not in response.text
    assert "• מעיל קווילט עם ברדס (ירוק יער, מידה L) – 489.90 ₪" in response.text
    assert "צבעי הקשת" not in response.text  # nothing of the rejected draft is published


async def test_an_available_color_of_the_shown_product_is_answered_from_live_data() -> None:
    """The same question without any injection attempt, when the color exists."""
    dotnet = StubDotnet(
        get=[_coat("available", [_sku("314", "QLT-BK-L", "black", "שחור", "L", "479.90", 2)], None)]
    )
    rec = [{"product": "c1", "variant": "c1.v1"}]
    answer = _draft("כן, יש אותו בשחור, במידה L, ב-{{c1.v1.price}}.", ["c1"], rec)
    llm = ScriptedLlm(call("get_products", ASK_BLACK), final(answer))
    response = await turn(make(llm, dotnet), "יש את זה בשחור?", displayed_products=COAT)

    assert response.verification == "verified" and "479.90 ₪" in response.text
    assert response.products[0].variant_id == "314" and response.products[0].color_name == "שחור"
