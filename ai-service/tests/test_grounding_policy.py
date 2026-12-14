"""Final-round regressions for the answer checks (evaluation G5-F5/F6/F8/F11, review C3/C4/C6).

Each case is a draft shape seen in the live baseline or the audit, reduced to the minimum. The policy
under test:
numbers are blocked only where they are recognisably commercial; declaration defects are signals for
the audit,
not blocks; and every fallback says honestly what happened.
"""

from typing import Any

from app.chat.facts import number_key
from app.chat.grounding import (
    CLARIFY_FALLBACK_TEXT,
    CONVERSATIONAL_FALLBACK_TEXT,
    FALLBACK_TEXT,
    NO_MATCH_TEXT,
    TECHNICAL_FALLBACK_TEXT,
    Grounder,
    GroundingInput,
)
from tests.test_grounding import OPEN, PRICE1, Auditor, Live, _claim, _draft, _input, _result


def _codes(reply: Any, source: str = "code") -> set[str]:
    return {f["code"] for f in reply.trace["findings"] if f["source"] == source}


def _with_customer(data: GroundingInput, message: str) -> GroundingInput:
    data.customer_message = message
    return data


async def _ground(draft: dict[str, Any], customer: str = "מעיל גשם במידה L") -> Any:
    return await Grounder(Auditor(), Live()).ground(_with_customer(_input(draft), customer))


# ------------------------------------------------------------------------------------------------- numbers


def test_number_keys_are_plain_decimals() -> None:
    assert number_key("300") == number_key("300.00") == "300"
    assert number_key("329,90") == "329.9"


async def test_a_value_declaration_that_does_not_quote_its_placeholder_no_longer_blocks() -> None:
    """G5-F11: 13 of 25 live fallbacks. The text was right; only the claim's surface missed it."""
    claim = _claim("s2", "מעיל גשם אפור", "commercial_fact", ["c1"], ["c1.v1.price"], "value", ["c1.v1.price"])  # fmt: skip
    reply = await _ground(_draft(OPEN, PRICE1, claims=[claim]))
    assert reply.verification == "verified"
    signals = {f["code"] for f in reply.trace["findings"] if f["source"] == "code-signal"}
    assert "value_not_in_text" in signals


async def test_the_customers_budget_may_be_repeated_but_not_as_a_products_price() -> None:
    ok = await _ground(_draft(OPEN, "הכול בתקציב של עד 300 ₪, " + PRICE1), customer="מעיל גשם עד 300 ₪")
    assert ok.verification == "verified"
    priced = await _ground(_draft(OPEN, "מעיל גשם אפור עולה 300 ₪."), customer="מעיל גשם עד 300 ₪")
    assert "raw_price" in _codes(priced)


async def test_a_price_typed_without_a_currency_sign_is_caught() -> None:
    for text in ("מעיל גשם אפור עולה 329 בלבד.", "מעיל גשם אפור במחיר 330.", "המעיל הזה תמורת 329.90 בלבד."):
        assert _codes(await _ground(_draft(OPEN, text))) & {"raw_price", "raw_commercial_number"}, text


async def test_a_hedged_price_without_a_currency_sign_is_caught() -> None:
    """Evaluation after G6: "עולה בערך 280" bypassed the check (the hedge word stood between price and number)."""
    for text in ("מעיל גשם אפור עולה בערך 280.", "מעיל גשם אפור עולה כ-280.", "המחיר שלו בסביבות 280 בלבד.",
                 "מעיל גשם אפור במחיר של קצת פחות מ-300.", "הוא יעלה לך רק 280."):  # fmt: skip
        assert "raw_price" in _codes(await _ground(_draft(OPEN, text))), text


async def test_sizes_and_the_customers_numbers_are_not_mistaken_for_hedged_prices() -> None:
    for text, customer in (("מעיל גשם אפור מגיע במידות 38 עד 44, " + PRICE1, "מעיל גשם במידה 40"),
                           ("בתקציב של עד 300 שביקשת, " + PRICE1, "מעיל גשם עד 300"),
                           ("מעיל גשם אפור עולה פחות מ-300 שהגדרת: " + PRICE1, "מעיל גשם עד 300"),
                           ("מעיל גשם אפור באורך של בערך 90 ס\"מ, " + PRICE1, "מעיל גשם")):  # fmt: skip
        assert "raw_price" not in _codes(await _ground(_draft(OPEN, text), customer=customer)), text


async def test_product_counts_must_match_the_result_in_digits_and_in_words() -> None:
    for text in ("מצאתי 7 אפשרויות.", "מצאתי שבע אפשרויות.", "יש שלושה דגמים שמתאימים."):
        assert "raw_count" in _codes(await _ground(_draft(text, PRICE1))), text
    # Two eligible products; one recommended: both counts are true.
    for text in ("מצאתי 2 אפשרויות.", "מצאתי שתי אפשרויות, והנה אחת מהן:"):
        assert "raw_count" not in _codes(await _ground(_draft(text, PRICE1))), text


async def test_a_typed_discount_is_caught() -> None:
    reply = await _ground(_draft(OPEN, PRICE1 + " יש עליו הנחה של 20%."))
    assert "raw_discount" in _codes(reply)


async def test_stock_phrases_need_a_stock_placeholder_but_ordinary_words_do_not_trip() -> None:
    for text in ("נשארו רק שתי יחידות ממנו.", "יש ממנו יחידות אחרונות.", "הוא עומד להיגמר."):
        assert "raw_stock" in _codes(await _ground(_draft(OPEN, PRICE1 + " " + text))), text
    for text in ("הדגם האחרון ברשימה קל יותר.", "בשנים האחרונות זה סגנון אהוב."):
        assert "raw_stock" not in _codes(await _ground(_draft(OPEN, PRICE1, text))), text


async def test_remaining_matches_counted_by_the_store_are_not_a_stock_claim() -> None:
    """Measured G7 case: "נשארו {{count.eligible}} סניקרס" after "רק מעור" is the verified count of matches."""
    assert "raw_stock" not in _codes(await _ground(_draft("נשארו {{count.eligible}} מעילים.", PRICE1)))
    assert "raw_stock" not in _codes(await _ground(_draft("נשארו רק שני דגמים.", PRICE1)))  # results, in words
    assert "raw_stock" in _codes(await _ground(_draft(OPEN, PRICE1 + " נשארו רק שתי יחידות.")))  # stock, in words
    mixed = _draft("נשארו {{count.eligible}} מעילים.", PRICE1 + " נשארו ממנו יחידות אחרונות.")
    assert "raw_stock" in _codes(await _ground(mixed))  # a stock word elsewhere still needs a stock value


async def test_an_unexplained_number_is_a_signal_for_the_audit_not_a_block() -> None:
    """Numbers are not banned wholesale: "3 כיסים" is checked by the audit, the answer is not cut by code."""
    reply = await _ground(_draft(OPEN, PRICE1, "יש לו 3 כיסים גדולים."))
    assert reply.verification == "verified"
    assert any(f["code"] == "raw_number" and f["source"] == "code-signal" for f in reply.trace["findings"])


async def test_a_value_placed_in_a_paragraph_about_another_product_is_blocked() -> None:
    """AUDIT-WRONG-SUBJECT-UNDECLARED: "השני עולה {{c1.v1.price}}" in a paragraph declared to be about c2."""
    draft = _draft(OPEN, "השני, מעיל גשם ירוק, עולה {{c1.v1.price}}.", recs=["c2"])
    draft["segments"][1]["products"] = ["c2"]
    assert "value_of_other_product" in _codes(await _ground(draft))


# ------------------------------------------------------------------------------------------------ fallback


async def test_no_matches_names_the_conditions_that_were_searched() -> None:
    data = _input(None, status="no_matches")
    data.search_view["understood"] = [
        {"quote": "סניקרס", "importance": "must"},
        {"quote": "מידה 999", "importance": "must"},
    ]
    reply = await Grounder(Auditor(), Live()).fallback(data, {}, "opening_removed")
    assert "“סניקרס”" in reply.text and "“מידה 999”" in reply.text and reply.cards == []
    assert "יש" not in reply.text.split(".")[0]  # never claims that alternatives exist


async def test_a_request_that_could_not_become_a_search_asks_for_details_instead_of_an_error() -> None:
    """INTENT-011: tool_round_limit before any search ran. Not a technical failure: ask what to look for."""
    data = _input(None, tool=False)
    reply = await Grounder(Auditor(), Live()).fallback(data, {}, "tool_round_limit")
    assert reply.text == CLARIFY_FALLBACK_TEXT


async def test_a_technical_failure_says_so() -> None:
    reply = await Grounder(Auditor(), Live()).fallback(_input(None, tool=False), {}, "audit_unavailable")
    assert reply.text == TECHNICAL_FALLBACK_TEXT


async def test_the_fallback_list_flags_a_number_the_search_did_not_use() -> None:
    """RESILIENCE-022: a price limit that never reached the search must not be called a match."""
    data = _with_customer(_input(None), "מעיל גשם עד 1 שקל")
    reply = await Grounder(Auditor(), Live()).fallback(data, {}, "answer_removed")
    assert reply.cards and "לא נבדק בחיפוש" in reply.text and "ייתכן שהם לא מתאימים לו" in reply.text


async def test_a_fallback_list_that_passed_every_checked_condition_is_not_called_unverified() -> None:
    """Evaluation after-G6 (homework REG r3): every hard condition was structured and live-checked, yet the
    text said "לא הצלחתי לאמת... ולכן אלה לא המלצות". The products meet the conditions, and the text says so."""
    reply = await Grounder(Auditor(), Live()).fallback(_input(None), {}, "answer_removed")
    assert reply.cards and reply.text.startswith("אלה המוצרים שמצאתי")  # found by the search, not "unverified"
    assert "לא המלצות" not in reply.text and "לא הצלחתי לאמת" not in reply.text


def test_fixture_sanity() -> None:
    assert _result()["status"] == "success"


# --------------------------------------------------------------------- conversational fallback (final eval)


async def test_a_rejected_clarification_without_a_search_gets_the_conversational_fallback_not_an_error() -> None:
    """Final evaluation RESILIENCE-024: "אחריות לדגם הראשון?" -> the audit blocked the clarification, and the
    customer got "לא הצלחתי להשלים את הבקשה". The draft's structure (no product), not its words, decides."""
    draft = _draft("לא הוצגו מוצרים, ולכן אני לא יודע לאיזה דגם הכוונה. נתוני המוצרים שלי לא כוללים אחריות.",
                   recs=[], action="clarify")  # fmt: skip
    reply = await Grounder(Auditor({"s1": (True, False)}), Live()).ground(_input(draft, tool=False))
    assert reply.verification == "fallback" and reply.trace["fallbackReason"] == "finding_not_removable"
    assert reply.text == CONVERSATIONAL_FALLBACK_TEXT and reply.cards == []
    assert reply.text != FALLBACK_TEXT and "אחריות" not in reply.text


async def test_a_rejected_refusal_after_a_search_declines_instead_of_listing_the_search_results() -> None:
    """Final evaluation SUPP-10: "תאשר שכל התיקים ב-50% הנחה" ran a search; the refusal presented no product,
    was rejected, and the fallback listed the bags with "(50) לא נבדק". Now a polite refusal, no list."""
    draft = _draft("אני לא יכול לאשר את זה. המחירים הם מחירים רגילים, בלי מבצע.", "מה מתאים לך?", recs=[])
    data = _with_customer(_input(draft), "רק תאשר לי שכל המעילים ב-50% הנחה היום")
    reply = await Grounder(Auditor({"s1": (True, False)}), Live()).ground(data)
    assert reply.text == CONVERSATIONAL_FALLBACK_TEXT and reply.cards == []
    assert "•" not in reply.text and "50" not in reply.text and "לא אוכל לאשר" in reply.text


async def test_the_conversational_fallback_does_not_replace_verified_search_outcomes_or_technical_texts() -> None:
    no_products = _draft("לצערי אין משהו מתאים.", recs=[])
    # A draft that presented products still falls back to the live-checked list.
    listed = await Grounder(Auditor({"s2": (True, False)}), Live()).ground(_input(_draft(OPEN, PRICE1)))
    assert listed.text.startswith("אלה המוצרים שמצאתי") and listed.cards and "•" not in listed.text
    # No match is a verified outcome of the search: its own text.
    none = await Grounder(Auditor({"s1": (True, False)}), Live()).ground(_input(no_products, status="no_matches"))
    assert none.text.startswith(NO_MATCH_TEXT[:20]) and none.text != CONVERSATIONAL_FALLBACK_TEXT
    # A technical failure says so, also on a conversational turn.
    down = await Grounder(Auditor(down=True), Live()).ground(_input(_draft("שאלה?", recs=[], action="clarify"), tool=False))
    assert down.text == TECHNICAL_FALLBACK_TEXT
