"""G8 F8 and F11–F13: what one turn answers is said honestly; fixed identity text; a product with no sizes.

Offline: real Grounder / projection, stubbed audit and .NET finalize (helpers from test_grounding)."""

import pytest

from app.chat.facts import FactBook
from app.chat.grounding import Grounder
from app.chat.projection import RefBook, project_products
from tests.test_grounding import OPEN, PRICE1, PRICE1_CLAIM, Auditor, Live, _draft, _input


@pytest.mark.parametrize(
    "promise", ["כדי להתאים להם כפפות, אחפש עכשיו גם אותן.", "ואבדוק גם כפפות שמתאימות."]
)
async def test_a_promise_of_a_search_the_reply_does_not_make_is_never_published(promise: str) -> None:
    """G7 NAT-10: "מצאתי כמה צעיפים... אחפש עכשיו גם אותן" was verified with no card and no second search."""
    reply = await Grounder(Auditor(), Live()).ground(
        _input(_draft(OPEN, PRICE1, promise, claims=[PRICE1_CLAIM]))
    )
    assert reply.verification == "repaired" and reply.trace["removedSegments"] == ["s3"]
    assert promise not in reply.text and [f["code"] for f in reply.trace["findings"]] == ["future_promise"]


async def test_the_only_paragraph_being_a_promise_is_never_published() -> None:
    """Nothing recommended: the existing conversational fallback (no product claimed without cards)."""
    reply = await Grounder(Auditor(), Live()).ground(
        _input(_draft("מצאתי כמה מעילים. אחפש עכשיו גם כובעים.", recs=[]))
    )
    assert reply.verification == "fallback" and "כובעים" not in reply.text and "מצאתי כמה" not in reply.text


@pytest.mark.parametrize(
    "offer", ["לחפש עכשיו גם כפפות?", "אם תרצו, אחפש גם כפפות.", "רוצה שאבדוק גם כפפות באפור?"]
)
async def test_an_offer_is_not_a_promise(offer: str) -> None:
    reply = await Grounder(Auditor(), Live()).ground(
        _input(_draft(OPEN, PRICE1, offer, claims=[PRICE1_CLAIM]))
    )
    assert reply.verification == "verified" and reply.text.endswith(offer)


async def test_who_are_you_gets_the_fixed_honest_identity_text() -> None:
    draft = _draft("אני העוזר של החנות.", recs=[], action="respond") | {"conversational": "identity"}
    reply = await Grounder(Auditor(), Live()).ground(_input(draft, tool=False))
    assert reply.verification == "not_required" and reply.text.startswith("אני לא בן אדם. אני עוזר ממוחשב")


def _get_result(*variants: dict, count: int | None = None) -> dict:
    return {"status": "success", "warnings": [], "items": [{
        "productId": "9", "productSlug": "scarf", "nameHe": "צעיף צמר", "primaryCategoryCode": "scarves",
        "availability": "not_carried", "variantCount": count or len(variants), "variantsTruncated": False,
        "variants": list(variants), "facts": [], "descriptionHe": "",
        "variantScope": "other_options"}]}  # fmt: skip


def _sku(vid: str, size: str | None) -> dict:
    return {"variantId": vid, "sku": f"S-{vid}", "colorCode": "sand", "colorNameHe": "חול", "price": "99.90",
            "salePrice": None, "effectivePrice": "99.90", "stockQuantity": 3, "availability": "available",
            "size": {"system": "clothing_alpha", "label": size} if size else None}  # fmt: skip


def test_a_product_with_no_size_at_all_says_so_instead_of_missing_in_the_asked_size() -> None:
    """G7 NAT-01 t3: "הצעיף לא קיים במידה M" for a scarf that has no sizes."""
    view, _ = project_products(_get_result(_sku("1", None), _sku("2", None)), RefBook([]), FactBook())
    assert view["items"][0]["sizes"] == "none"


def test_sizes_are_not_called_none_when_a_sku_has_one_or_not_every_sku_is_listed() -> None:
    sized, _ = project_products(_get_result(_sku("1", "M"), _sku("2", None)), RefBook([]), FactBook())
    partial, _ = project_products(_get_result(_sku("1", None), count=5), RefBook([]), FactBook())
    assert "sizes" not in sized["items"][0] and "sizes" not in partial["items"][0]
