"""G8 F2/F3: targeted repair of an answer instead of dropping it, and a fallback that reads like an answer.

Offline: real Grounder, stubbed audit and .NET finalize (helpers from test_grounding)."""

import dataclasses
import json
from typing import Any

from app.chat.catalog import AttributeLabel
from app.chat.grounding import Grounder
from tests.test_grounding import (
    LONG,
    OPEN,
    PRICE1,
    PRICE1_CLAIM,
    SHORT,
    Auditor,
    Live,
    _candidate,
    _colored,
    _custom,
    _draft,
    _input,
)

TWO = [{"product": "c1", "variant": "c1.v1"}, {"product": "c2", "variant": "c2.v1"}]


def _two_products(*closing: str) -> dict[str, Any]:
    segments = [
        {"id": "s1", "text": "יש כמה נעלי עקב.", "products": []},
        {"id": "s2", "text": f"{SHORT}: נוחות לכל היום, {{{{c1.v1.price}}}}.", "products": ["c1"]},
        {"id": "s3", "text": f"{LONG}: עור, {{{{c2.v1.price}}}}.", "products": ["c2"]},
    ] + [{"id": f"s{4 + i}", "text": t, "products": []} for i, t in enumerate(closing)]
    return {"action": "answer", "recommendations": TWO, "segments": segments, "claims": []}


def _five(raw: dict[str, Any]):  # five eligible, two shown: "עוד {{count.eligible}}" says 5 more
    candidates = [
        _candidate("1", SHORT, _colored("11", "659.90", "שחור")),
        _candidate("2", LONG, _colored("21", "359.90", "שחור")),
    ]
    data = _custom(raw, candidates)
    data.book.counts["count.eligible"] = 5
    data.search_view["coverage"]["eligibleProducts"] = 5
    return data


async def test_more_than_the_total_is_removed_and_the_rest_of_the_answer_and_its_question_stay() -> None:
    """G7 CONVERSATION-005/009/023: "יש עוד {{count.eligible}} ..." (the total) dropped whole good answers."""
    raw = _two_products("יש עוד {{count.eligible}} דגמים בסך הכל. מה חשוב לך יותר, מחיר או נוחות?")
    audit = Auditor()
    reply = await Grounder(audit, Live()).ground(_five(raw))
    assert reply.verification == "verified" and [c.ref for c in reply.cards] == ["c1", "c2"]
    assert "עוד" not in reply.text and reply.text.endswith("מה חשוב לך יותר, מחיר או נוחות?")
    assert reply.trace["countSentencesRemoved"] == [
        {"segment": "s4", "text": "יש עוד {{count.eligible}} דגמים בסך הכל."}
    ]
    # The audit read the text that is published, without the removed sentence.
    audited = [s["text"] for s in json.loads(audit.messages[0])["draft"]["segments"]]
    assert audited[-1] == "מה חשוב לך יותר, מחיר או נוחות?"


async def test_the_total_typed_as_digits_or_as_further_products_is_removed_too() -> None:
    for sentence in ("יש עוד 5 דגמים.", "יש {{count.eligible}} דגמים נוספים."):
        reply = await Grounder(Auditor(), Live()).ground(_five(_two_products(sentence)))
        assert reply.verification == "verified" and "5 דגמים" not in reply.text and "נוספים" not in reply.text


async def test_the_total_said_as_the_total_is_kept() -> None:
    """Negative: "{{count.eligible}} דגמים בסך הכל" is true; and a product's own paragraph is never cut."""
    reply = await Grounder(Auditor(), Live()).ground(
        _five(_two_products("יש {{count.eligible}} דגמים בסך הכל."))
    )
    assert reply.verification == "verified" and "יש 5 דגמים בסך הכל." in reply.text
    assert "countSentencesRemoved" not in reply.trace
    raw = _two_products()
    raw["segments"][2]["text"] += " יש עוד {{count.eligible}} כאלה."
    flagged = await Grounder(Auditor(), Live()).ground(_five(raw))
    assert "countSentencesRemoved" not in flagged.trace  # left whole for the audit and the paragraph rules


async def test_a_wrong_count_is_never_published_even_when_the_paragraph_was_only_that_sentence() -> None:
    reply = await Grounder(Auditor(), Live()).ground(_five(_two_products("יש עוד {{count.eligible}} דגמים.")))
    assert reply.verification == "verified" and "עוד" not in reply.text
    assert "דגמים." not in reply.text and reply.trace["countSentencesRemoved"][0]["segment"] == "s4"


async def test_a_replaced_opening_names_what_was_not_verified_and_never_claims_fit() -> None:
    draft = _draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])
    data = _input(draft)
    data.search_view["semanticQuery"] = "מעיל לטיולים"
    data.search_view["products"][0]["notVerified"] = ["לטיולים"]
    reply = await Grounder(Auditor({"s1": (True, False)}), Live()).ground(data)
    opening = reply.text.split("\n\n")[0]
    assert reply.verification == "repaired" and opening.startswith("הנה אחד המוצרים שמצאתי.")
    assert "את “לטיולים” לא אימתתי" in opening and "ההתאמה למה שתיארת מבוססת על תיאור המוצרים." in opening
    assert "2" not in opening and "מתאימים" not in opening  # no count, no fit claim


async def test_a_rejected_opening_with_another_unremovable_paragraph_still_falls_back() -> None:
    raw = _two_products()
    reply = await Grounder(Auditor({"s1": (True, False), "s3": (True, False)}), Live()).ground(_five(raw))
    assert reply.verification == "fallback" and reply.trace["fallbackReason"] == "finding_not_removable"


async def test_the_fallback_opens_without_a_count_and_lays_out_verified_details_above_each_card() -> None:
    """G8 F3: a short opening, each product's details that bear on the request, no name/price/color twice."""
    preference = {"requirementId": "p1", "key": "cushioning", "operator": "in",
                  "value": {"kind": "strings", "value": ["high"]}, "importance": "prefer",
                  "source": {"quote": "נוח"}}  # fmt: skip
    cushioned = _candidate("1", SHORT, _colored("11", "659.90", "שחור"))
    fact = {"factId": "f2", "productId": "1", "variantId": None, "field": "cushioning", "unit": None,
            "value": {"kind": "string", "value": "high"}, "sourceVersion": "pv"}  # fmt: skip
    cushioned["facts"].append(fact)
    plain = _candidate("2", LONG, _colored("21", "359.90", "שחור"))
    data = _custom(_draft("מצאתי.", recs=[]), [cushioned, plain], preferences=[preference])
    data.search_view["coverage"]["eligibleProducts"] = 9  # more matched than shown
    data = dataclasses.replace(
        data, attributes={"cushioning": AttributeLabel("ריפוד", {"high": "גבוה"}, "enum")}
    )
    reply = await Grounder(Auditor(down=True), Live()).ground(data)
    assert reply.verification == "fallback" and reply.text.startswith("אלה כמה מהמוצרים שמצאתי.")
    assert "9" not in reply.text and "מתוך" not in reply.text
    layout = [(b["kind"], b.get("productId") or b["text"]) for b in reply.blocks]
    assert layout[1:] == [("product", "1"), ("text", "ריפוד: גבוה"), ("product", "2")]
    assert "\n\n".join(b["text"] for b in reply.blocks if b["kind"] == "text") == reply.text
    assert SHORT not in reply.text and "659.90" not in reply.text and "שחור" not in reply.text
