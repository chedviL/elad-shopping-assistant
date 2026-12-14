"""Answer checks (G5, search spec §17.3–17.6), offline: real Grounder, stubbed audit and .NET finalize.

The live counterparts are evals/g0b_response (mutations against the real auditor and the real finalize, and real
questions end to end). These tests pin the decisions code makes on its own: what is never published, when a paragraph
may be deleted, and when the whole draft falls back.
"""

import dataclasses
import json
from typing import Any

from app.chat.facts import FactBook
from app.chat.grounding import FALLBACK_TEXT, NO_MATCH_TEXT, TECHNICAL_FALLBACK_TEXT, Grounder, GroundingInput
from app.chat.projection import RefBook, project_search


def _variant(vid: str, price: str, sale: str | None = None, stock: int = 5) -> dict[str, Any]:
    return {"variantId": vid, "sku": f"SKU-{vid}", "colorCode": "black", "colorNameHe": "שחור",
            "size": {"system": "clothing_alpha", "label": "L"}, "price": price, "salePrice": sale,
            "effectivePrice": sale or price, "stockQuantity": stock, "isActive": True, "availability": "available",
            "matchedBranchIds": ["b1"], "variantVersion": f"v-{vid}"}  # fmt: skip


def _candidate(pid: str, name: str, variant: dict[str, Any]) -> dict[str, Any]:
    return {"productId": pid, "productSlug": f"p-{pid}", "nameHe": name, "primaryCategoryCode": "raincoats",
            "matchClass": "structured_pass", "productVersion": "pv", "matchingVariantCount": 1,
            "matchingVariantsTruncated": False, "matchingVariants": [variant],
            "representativeVariantId": variant["variantId"], "requirementMatches": [],
            "facts": [{"factId": "f1", "productId": pid, "variantId": None, "field": "waterproof",
                       "value": {"kind": "boolean", "value": True}, "unit": None, "sourceVersion": "pv"}],
            "rank": 1, "preferencesMatched": 0, "descriptionHe": f"{name} עמיד למים.",
            "ranking": {"basis": "structured", "semanticStatus": "not_requested", "semanticDistance": None,
                        "semanticComponent": None, "preferenceComponent": None, "score": None}}  # fmt: skip


def _result(status: str = "success") -> dict[str, Any]:
    candidates = [] if status == "no_matches" else [
        _candidate("1", "מעיל גשם אפור", _variant("11", "329.90")),
        _candidate("2", "מעיל גשם ירוק", _variant("21", "479.90", stock=1)),
    ]  # fmt: skip
    return {"status": status, "retrievalMode": "structured",
            "coverage": {"structuredEligibleProducts": len(candidates), "semanticRequested": False,
                         "semanticAvailable": False, "retrievedEligibleProducts": len(candidates),
                         "allEligibleCandidatesRetrieved": True, "hasMoreEligibleCandidates": False,
                         "textAssessmentComplete": True},
            "warnings": [], "normalizedIntent": {"branches": [{"branchId": "b1", "requirements": []}],
                                                 "preferences": [], "semanticQuery": None},
            "candidates": candidates,
            "effectiveArguments": {"branches": [{"must": []}]}}  # fmt: skip


class Live:
    """Stub .NET finalize: everything current unless told otherwise; records each request."""

    def __init__(self, *, unavailable: set[str] = frozenset(), ineligible: set[str] = frozenset(),
                 changed: dict[str, str] | None = None, failed: set[str] = frozenset(), down: bool = False):  # fmt: skip
        self.unavailable, self.ineligible, self.failed, self.down = unavailable, ineligible, failed, down
        self.changed = changed or {}
        self.bodies: list[dict[str, Any]] = []

    async def __call__(self, body: dict[str, Any]) -> dict[str, Any] | None:
        self.bodies.append(body)
        if self.down:
            return None
        values = []
        for v in body["values"]:
            value = self.changed.get(v["ref"], v.get("expected"))
            values.append({"ref": v["ref"], "status": "unavailable" if v["ref"] in self.unavailable else
                           ("changed" if v["ref"] in self.changed else "current"), "value": value,
                           "displayValue": f"{value} ₪" if v["field"] != "stock_quantity" else value})  # fmt: skip
        return {
            "items": [{"ref": i["ref"], "status": "ineligible" if i["ref"] in self.ineligible else "eligible",
                       "branchIds": ["b1"], "qualified": True} for i in body["items"]],
            "values": values,
            "predicates": [{"id": p["id"], "verdict": "failed" if p["id"] in self.failed else "verified"}
                           for p in body["predicates"]],
        }  # fmt: skip


class Auditor:
    """Stub audit: pass, or the findings given (segment -> (blocking, removable)); None = the call could not run."""

    def __init__(self, findings: dict[str, tuple[bool, bool]] | None = None, *, down: bool = False) -> None:
        self.findings, self.down = findings or {}, down
        self.messages: list[str] = []

    async def __call__(self, message: str) -> str | None:
        self.messages.append(message)
        if self.down:
            return None
        ids = [s["id"] for s in json.loads(message)["draft"]["segments"]]
        findings = [{"segmentId": sid, "surfaceText": "x", "issueType": "unsupported", "reason": "r",
                     "blocking": blocking, "segmentRemovable": removable}
                    for sid, (blocking, removable) in self.findings.items()]  # fmt: skip
        verdict = "repair_required" if any(f["blocking"] for f in findings) else "pass"
        return json.dumps({"verdict": verdict, "reviewedSegmentIds": ids, "findings": findings})


def _input(raw: dict[str, Any] | str | None, status: str = "success", tool: bool = True) -> GroundingInput:
    book, refs = FactBook(), RefBook([])
    view, cards = project_search(_result(status), refs, book) if tool else ({}, [])
    return GroundingInput(
        raw_draft=raw if raw is None or isinstance(raw, str) else json.dumps(raw, ensure_ascii=False),
        book=book, tool_views=[view] if tool else [], search_view=view if tool else None,
        customer_message="מעיל גשם במידה L", earlier_customer_messages=[], cards={c.ref: c for c in cards if c.ref},
    )  # fmt: skip


def _claim(seg: str, surface: str, kind: str, subjects: list[str], facts: list[str], op: str = "none",
           operands: list[str] | None = None) -> dict[str, Any]:  # fmt: skip
    return {"segment": seg, "surface": surface, "kind": kind, "subjects": subjects, "facts": facts,
            "evidence": [], "op": op, "operands": operands or [], "scope": "explicit_items"}  # fmt: skip


def _draft(*segments: str, claims: list[dict] | None = None, recs: list[str] | None = None,
           action: str = "answer") -> dict[str, Any]:  # fmt: skip
    return {"action": action,
            "recommendations": [{"product": r, "variant": f"{r}.v1"} for r in (["c1"] if recs is None else recs)],
            "segments": [{"id": f"s{i}", "text": t} for i, t in enumerate(segments, start=1)],
            "claims": claims or []}  # fmt: skip


OPEN = "מצאתי {{count.eligible}} מעילים שמתאימים."
PRICE1 = "מעיל גשם אפור עולה {{c1.v1.price}}."
PRICE1_CLAIM = _claim("s2", "{{c1.v1.price}}", "commercial_fact", ["c1"], ["c1.v1.price"], "value", ["c1.v1.price"])


async def test_a_valid_draft_is_published_whole_with_the_values_from_dotnet() -> None:
    live, audit = Live(), Auditor()
    reply = await Grounder(audit, live).ground(_input(_draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])))
    assert reply.verification == "verified"
    assert reply.text == "מצאתי 2 מעילים שמתאימים.\n\nמעיל גשם אפור עולה 329.90 ₪."
    assert [c.ref for c in reply.cards] == ["c1"] and reply.cards[0].effective_price == "329.90"
    assert live.bodies[0]["items"] == [{"ref": "c1", "productId": "1", "variantId": "11"}]
    assert len(audit.messages) == 1  # one batch audit over the whole draft


async def test_a_changed_live_price_is_rendered_from_dotnet_not_from_the_tool_result() -> None:
    live = Live(changed={"c1.v1.price": "299.90"})
    reply = await Grounder(Auditor(), live).ground(_input(_draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])))
    assert "299.90 ₪" in reply.text and "329.90" not in reply.text and reply.cards[0].effective_price == "299.90"


async def test_a_typed_price_is_never_published_and_its_paragraph_is_deleted() -> None:
    draft = _draft(OPEN, "מעיל גשם אפור עולה 329.90 ₪.", "רוצה לצמצם לפי צבע?", recs=[])
    reply = await Grounder(Auditor(), Live()).ground(_input(draft))
    assert reply.verification == "repaired" and "329.90" not in reply.text
    assert reply.trace["removedSegments"] == ["s2"]


async def test_an_unknown_placeholder_never_reaches_the_customer() -> None:
    draft = _draft(OPEN, PRICE1, "ויש גם דגם ב-{{c9.v1.price}}.", claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor(), Live()).ground(_input(draft))
    assert "{{" not in reply.text and "[?]" not in reply.text and "דגם ב-" not in reply.text


async def test_a_fact_of_another_product_in_a_declared_claim_is_a_wrong_subject() -> None:
    swapped = _claim("s2", "{{c2.v1.price}}", "commercial_fact", ["c1"], ["c2.v1.price"], "value", ["c2.v1.price"])
    draft = _draft(OPEN, "מעיל גשם אפור עולה {{c2.v1.price}}.", "רוצה עוד?", claims=[swapped])
    reply = await Grounder(Auditor(), Live()).ground(_input(draft))
    assert any(f["code"] == "wrong_subject" for f in reply.trace["findings"])
    assert "אפור עולה 479.90" not in reply.text


async def test_a_comparison_dotnet_does_not_verify_is_removed() -> None:
    wrong = _claim("s3", "זול יותר", "comparative_fact", ["c2", "c1"], ["c2.v1.price", "c1.v1.price"], "lt",
                   ["c2.v1.price", "c1.v1.price"])  # fmt: skip
    draft = _draft(OPEN, PRICE1, "מעיל גשם ירוק זול יותר.", claims=[PRICE1_CLAIM, wrong])
    live = Live(failed={"cl2"})
    reply = await Grounder(Auditor(), live).ground(_input(draft))
    assert live.bodies[0]["predicates"] == [{"id": "cl2", "op": "lt", "operands": ["c2.v1.price", "c1.v1.price"]}]
    assert reply.verification == "repaired" and "זול יותר" not in reply.text


async def test_a_product_that_is_no_longer_eligible_is_dropped_with_its_paragraph() -> None:
    draft = _draft(OPEN, PRICE1, "מעיל גשם ירוק עולה {{c2.v1.price}}.",
                   claims=[PRICE1_CLAIM], recs=["c1", "c2"])  # fmt: skip
    reply = await Grounder(Auditor(), Live(ineligible={"c2"})).ground(_input(draft))
    assert [c.ref for c in reply.cards] == ["c1"] and "ירוק" not in reply.text


async def test_without_the_audit_no_factual_prose_is_published() -> None:
    reply = await Grounder(Auditor(down=True), Live()).ground(_input(_draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])))
    assert reply.verification == "fallback" and reply.trace["fallbackReason"] == "audit_unavailable"
    assert "המוצרים שמצאתי" in reply.text.splitlines()[0]  # deterministic server text, live-rechecked products


async def test_an_independent_flagged_paragraph_is_deleted_and_the_rest_kept_byte_for_byte() -> None:
    draft = _draft(OPEN, PRICE1, "הוא כולל אחריות לשנתיים.", "רוצה לצמצם לפי צבע?", claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor({"s3": (True, True)}), Live()).ground(_input(draft))
    assert reply.verification == "repaired" and "אחריות" not in reply.text
    assert reply.text.endswith("מעיל גשם אפור עולה 329.90 ₪.\n\nרוצה לצמצם לפי צבע?")


async def test_a_paragraph_that_depends_on_a_deleted_one_forces_the_fallback() -> None:
    draft = _draft(OPEN, PRICE1, "הוא כולל בטנה מחממת.", "לכן הוא מתאים לחורף.", claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor({"s3": (True, True)}), Live()).ground(_input(draft))
    assert reply.verification == "fallback" and reply.trace["fallbackReason"] == "dependent_paragraph"


async def test_a_rejected_opening_is_replaced_by_the_stores_own_and_the_products_stay() -> None:
    """G8 F3: only the opening was wrong; the audited product paragraph is kept, the store writes the opening."""
    draft = _draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor({"s1": (True, False)}), Live()).ground(_input(draft))
    assert reply.verification == "repaired" and reply.trace["openingReplaced"]["segment"] == "s1"
    assert reply.text == "הנה אחד המוצרים שמצאתי.\n\nמעיל גשם אפור עולה 329.90 ₪."
    assert [c.ref for c in reply.cards] == ["c1"] and "מתאימ" not in reply.text.split("\n")[0]


async def test_the_opening_is_never_deleted_where_the_store_cannot_say_what_was_found() -> None:
    draft = _draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])
    unchecked = _input(draft)
    unchecked.search_view["coverage"]["textRequirementsChecked"] = False  # a free-text requirement pending
    reply = await Grounder(Auditor({"s1": (True, True)}), Live()).ground(unchecked)
    assert reply.trace["fallbackReason"] == "opening_removed"
    only_opening = await Grounder(Auditor({"s1": (True, True)}), Live()).ground(_input(_draft(OPEN, recs=[])))
    assert only_opening.verification == "fallback"  # nothing after it to introduce


async def test_each_card_comes_right_before_the_paragraph_that_first_talks_about_it_in_the_same_order() -> None:
    """Fix 7: opening, card, short explanation, next card. The cards follow the text order (by ref), so "the
    second one" is the second card on screen; the text blocks are exactly the published paragraphs."""
    green = _claim("s2", "{{c2.v1.price}}", "commercial_fact", ["c2"], ["c2.v1.price"], "value", ["c2.v1.price"])
    grey = _claim("s3", "{{c1.v1.price}}", "commercial_fact", ["c1"], ["c1.v1.price"], "value", ["c1.v1.price"])
    draft = _draft("יש שני מעילים שמתאימים.", "מעיל גשם ירוק עולה {{c2.v1.price}}.", PRICE1, "איזה מהם?",
                   claims=[green, grey], recs=["c1", "c2"])  # fmt: skip
    reply = await Grounder(Auditor(), Live()).ground(_input(draft))
    assert reply.verification == "verified"
    assert [c.product_id for c in reply.cards] == ["2", "1"]
    assert [(b["kind"], b.get("productId") or b["text"][:8]) for b in reply.blocks] == [
        ("text", "יש שני מ"), ("product", "2"), ("text", "מעיל גשם"), ("product", "1"), ("text", "מעיל גשם"),
        ("text", "איזה מהם"),
    ]  # fmt: skip
    assert "\n\n".join(b["text"] for b in reply.blocks if b["kind"] == "text") == reply.text
    assert all(b["variantId"] for b in reply.blocks if b["kind"] == "product")


async def test_fallbacks_without_cards_carry_no_blocks_and_with_cards_lay_out_the_same_text() -> None:
    no_cards = await Grounder(Auditor({"s1": (True, False)}), Live(ineligible={"c1", "c2"})).ground(
        _input(_draft(OPEN, PRICE1))
    )
    assert no_cards.verification == "fallback" and no_cards.blocks is None
    carded = await Grounder(Auditor({"s2": (True, False)}), Live()).ground(_input(_draft(OPEN, PRICE1)))
    assert carded.verification == "fallback" and carded.blocks is not None
    assert "\n\n".join(b["text"] for b in carded.blocks if b["kind"] == "text") == carded.text
    assert [b["productId"] for b in carded.blocks if b["kind"] == "product"] == [c.product_id for c in carded.cards]


async def test_a_first_paragraph_about_a_product_is_removed_like_any_product_paragraph() -> None:
    """Measured G7 case: the answer began with a product paragraph the audit flagged; the other products stand."""
    price2 = "מעיל גשם ירוק עולה {{c2.v1.price}}."
    claim2 = _claim("s2", "{{c2.v1.price}}", "commercial_fact", ["c2"], ["c2.v1.price"], "value", ["c2.v1.price"])
    first = _claim("s1", "{{c1.v1.price}}", "commercial_fact", ["c1"], ["c1.v1.price"], "value", ["c1.v1.price"])
    draft = _draft(PRICE1, price2, claims=[first, claim2], recs=["c1", "c2"])
    reply = await Grounder(Auditor({"s1": (True, True)}), Live()).ground(_input(draft))
    assert reply.verification == "repaired" and reply.text == "מעיל גשם ירוק עולה 479.90 ₪."
    assert [c.product_id for c in reply.cards] == ["2"]  # the card follows its paragraph out


async def test_a_non_blocking_audit_point_does_not_change_the_answer() -> None:
    draft = _draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor({"s2": (False, True)}), Live()).ground(_input(draft))
    assert reply.verification == "verified" and "329.90 ₪" in reply.text
    assert [f["source"] for f in reply.trace["findings"]] == ["audit-minor"]


async def test_only_a_code_template_skips_the_audit_and_its_text_is_the_stores_not_the_models() -> None:
    """Evaluation after G6: no keyword list decides what is safe. A conversational kind gets fixed store text."""
    audit = Auditor()
    thanks = _draft("בשמחה! והמשלוח אצלנו חינם.", recs=[], action="respond") | {"conversational": "thanks"}
    reply = await Grounder(audit, Live()).ground(_input(thanks, tool=False))
    assert reply.verification == "not_required" and audit.messages == [] and reply.trace["template"] == "thanks"
    assert reply.text == "בשמחה! אם תרצו לחפש עוד משהו, אני כאן." and "משלוח" not in reply.text

    refusal = _draft("לא אוכל לעזור בזה.", recs=[], action="unsupported") | {"conversational": "out_of_scope"}
    reply = await Grounder(audit, Live()).ground(_input(refusal, tool=False))
    assert reply.action == "unsupported" and reply.verification == "not_required" and audit.messages == []


async def test_free_conversational_text_is_audited_even_without_any_store_word() -> None:
    audit = Auditor()
    free = _draft("בשמחה! כל הפריטים שלנו נתפרים בעבודת יד.", recs=[], action="respond")
    reply = await Grounder(audit, Live()).ground(_input(free, tool=False))
    assert len(audit.messages) == 1 and reply.verification == "verified"


async def test_a_template_kind_on_a_turn_that_is_not_pure_conversation_is_ignored_and_audited() -> None:
    audit = Auditor()
    mismatched = _draft("שלום! אגב, יש לנו מבצע.", recs=[], action="unsupported") | {"conversational": "greeting"}
    reply = await Grounder(audit, Live()).ground(_input(mismatched, tool=False))
    assert len(audit.messages) == 1 and reply.trace["templateIgnored"] == "greeting"
    after_search = _draft(OPEN, PRICE1, claims=[PRICE1_CLAIM]) | {"conversational": "thanks"}
    reply = await Grounder(audit, Live()).ground(_input(after_search))
    assert len(audit.messages) == 2 and "329.90 ₪" in reply.text


async def test_store_facts_without_a_tool_are_audited() -> None:
    sizes = _draft("המידות אצלנו מגיעות עד 46.", recs=[], action="respond")
    audit = Auditor({"s1": (True, True)})
    reply = await Grounder(audit, Live()).ground(_input(sizes, tool=False))
    assert len(audit.messages) == 1 and reply.verification == "fallback" and "46" not in reply.text


async def test_frame_errors_fall_back_without_publishing_anything_from_the_draft() -> None:
    no_tool = await Grounder(Auditor(), Live()).ground(_input(_draft("מצאתי מעיל ב-{{c1.v1.price}}."), tool=False))
    assert no_tool.trace["fallbackReason"] == "answer_without_tool_result" and no_tool.text == FALLBACK_TEXT
    forged = await Grounder(Auditor(), Live()).ground(_input(_draft(OPEN, recs=["c1", "c9"])))
    assert forged.trace["fallbackReason"] == "unknown_recommendation"
    broken = await Grounder(Auditor(), Live()).ground(_input("not json"))
    assert broken.trace["fallbackReason"] == "invalid_draft:not_json"


async def test_finalize_failure_means_no_products_and_no_draft() -> None:
    reply = await Grounder(Auditor(), Live(down=True)).ground(_input(_draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])))
    # A technical failure says so; it is never presented as "no products".
    assert reply.verification == "fallback" and reply.cards == [] and reply.text == TECHNICAL_FALLBACK_TEXT


async def test_no_match_fallback_says_so_without_inventing_a_reason() -> None:
    reply = await Grounder(Auditor(down=True), Live()).ground(_input(_draft("לא מצאתי.", recs=[]), "no_matches"))
    assert reply.text == NO_MATCH_TEXT and reply.cards == []


async def test_a_currency_word_next_to_a_price_placeholder_is_not_shown_twice() -> None:
    draft = _draft(OPEN, 'מעיל גשם אפור עולה {{c1.v1.price}} ש"ח.', claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor(), Live()).ground(_input(draft))
    assert "329.90 ₪." in reply.text and 'ש"ח' not in reply.text and reply.trace["normalized"] == 1


async def test_a_claim_with_no_surface_words_is_dropped_and_the_draft_is_kept() -> None:
    empty = _claim("s2", "", "commercial_fact", ["c1"], ["c1.v1.price"])
    reply = await Grounder(Auditor(), Live()).ground(_input(_draft(OPEN, PRICE1, claims=[PRICE1_CLAIM, empty])))
    assert reply.verification == "verified" and reply.trace["droppedClaims"] == 1


# ------------------------------------------------------------------------------------------------------------
# Regressions from the independent review of cff685e (docs: REGRESSION_SCENARIOS.md, G5 review fixes)


def _colored(vid: str, price: str, color: str, size: str = "38", stock: int = 5) -> dict[str, Any]:
    return _variant(vid, price, stock=stock) | {"colorCode": color, "colorNameHe": color,
                                                "size": {"system": "eu_shoe", "label": size}}  # fmt: skip


def _two_variant_candidate(pid: str, name: str, *variants: dict[str, Any]) -> dict[str, Any]:
    c = _candidate(pid, name, variants[0])
    return c | {"matchingVariants": list(variants), "matchingVariantCount": len(variants)}


def _custom(raw: dict[str, Any], candidates: list[dict[str, Any]], customer: str = "נעליים",
            preferences: list[dict[str, Any]] | None = None) -> GroundingInput:  # fmt: skip
    result = _result() | {"candidates": candidates}
    result["coverage"] = result["coverage"] | {"structuredEligibleProducts": len(candidates),
                                               "retrievedEligibleProducts": len(candidates)}  # fmt: skip
    result["normalizedIntent"] = result["normalizedIntent"] | {"preferences": preferences or []}
    book, refs = FactBook(), RefBook([])
    view, cards = project_search(result, refs, book)
    return GroundingInput(json.dumps(raw, ensure_ascii=False), book, [view], view, customer, [],
                          {c.ref: c for c in cards if c.ref})  # fmt: skip


SHORT, LONG = "נעלי עקב רחב עם חרטום מרובע", "נעלי עקב רחב עם חרטום מרובע ושפה תחומה"


def _names_input(raw: dict[str, Any]) -> GroundingInput:
    return _custom(raw, [_candidate("1", SHORT, _colored("11", "659.90", "שחור")),
                         _candidate("2", LONG, _colored("21", "359.90", "שחור"))])  # fmt: skip


async def test_the_card_is_the_recommended_sku_not_the_representative_one() -> None:
    """Review C1: the card carried the representative SKU id with the recommended SKU's price."""
    candidate = _two_variant_candidate("1", "נעל א", _colored("11", "249.00", "שחור"), _colored("12", "199.00", "חום"))
    draft = {"action": "answer", "recommendations": [{"product": "c1", "variant": "c1.v2"}],
             "segments": [{"id": "s1", "text": "נעל א בצבע חום עולה {{c1.v2.price}}.", "products": ["c1"]}],
             "claims": []}  # fmt: skip
    reply = await Grounder(Auditor(), Live()).ground(_custom(draft, [candidate]))
    card = reply.cards[0]
    assert (card.variant_id, card.sku, card.color_name, card.effective_price) == ("12", "SKU-12", "חום", "199.00")


async def test_a_deleted_paragraph_removes_its_card_by_ref_even_when_its_name_is_inside_another_name() -> None:
    """Review C2: the card of the deleted product stayed because its name is contained in the other name."""
    draft = {"action": "answer",
             "recommendations": [{"product": "c1", "variant": "c1.v1"}, {"product": "c2", "variant": "c2.v1"}],
             "segments": [{"id": "s1", "text": "מצאתי כמה נעלי עקב.", "products": []},
                          {"id": "s2", "text": f"{SHORT}: נוחות לכל היום, במחיר {{{{c1.v1.price}}}}.", "products": ["c1"]},
                          {"id": "s3", "text": f"{LONG}: עור, במחיר {{{{c2.v1.price}}}}.", "products": ["c2"]}],
             "claims": []}  # fmt: skip
    reply = await Grounder(Auditor({"s2": (True, True)}), Live()).ground(_names_input(draft))
    assert reply.verification == "repaired" and [c.ref for c in reply.cards] == ["c2"]


async def test_deleting_a_product_paragraph_under_a_counting_opening_replaces_the_opening() -> None:
    """Review C2/C11: "מצאתי שתי אפשרויות" never stays over one product; G8 F3: the store rewrites the opening."""
    draft = {"action": "answer",
             "recommendations": [{"product": "c1", "variant": "c1.v1"}, {"product": "c2", "variant": "c2.v1"}],
             "segments": [{"id": "s1", "text": "מצאתי שתי אפשרויות.", "products": []},
                          {"id": "s2", "text": f"{SHORT}: נוחות לכל היום, {{{{c1.v1.price}}}}.", "products": ["c1"]},
                          {"id": "s3", "text": f"{LONG}: עור, {{{{c2.v1.price}}}}.", "products": ["c2"]}],
             "claims": []}  # fmt: skip
    reply = await Grounder(Auditor({"s2": (True, True)}), Live()).ground(_names_input(draft))
    assert reply.verification == "repaired" and "שתי" not in reply.text and [c.ref for c in reply.cards] == ["c2"]


async def test_deleting_a_product_paragraph_under_a_later_counting_paragraph_falls_back() -> None:
    draft = {"action": "answer",
             "recommendations": [{"product": "c1", "variant": "c1.v1"}, {"product": "c2", "variant": "c2.v1"}],
             "segments": [{"id": "s1", "text": "יש כמה נעלי עקב.", "products": []},
                          {"id": "s2", "text": f"{SHORT}: נוחות לכל היום, {{{{c1.v1.price}}}}.", "products": ["c1"]},
                          {"id": "s3", "text": f"{LONG}: עור, {{{{c2.v1.price}}}}.", "products": ["c2"]},
                          {"id": "s4", "text": "שתיהן בעקב רחב. מה חשוב לך?", "products": []}],
             "claims": []}  # fmt: skip
    reply = await Grounder(Auditor({"s2": (True, True)}), Live()).ground(_names_input(draft))
    assert reply.verification == "fallback" and reply.trace["fallbackReason"] == "count_after_removal"


async def test_a_quantity_word_in_a_kept_product_paragraph_is_that_products_data() -> None:
    """G7 SEMANTIC-001: "שלושה תאים" in another product's paragraph is no count of the presented set."""
    draft = {"action": "answer",
             "recommendations": [{"product": "c1", "variant": "c1.v1"}, {"product": "c2", "variant": "c2.v1"}],
             "segments": [{"id": "s1", "text": "יש כמה נעלי עקב.", "products": []},
                          {"id": "s2", "text": f"{SHORT}: נוחות לכל היום, {{{{c1.v1.price}}}}.", "products": ["c1"]},
                          {"id": "s3", "text": f"{LONG}: שלושה חורי שרוך, {{{{c2.v1.price}}}}.", "products": ["c2"]}],
             "claims": []}  # fmt: skip
    reply = await Grounder(Auditor({"s2": (True, True)}), Live()).ground(_names_input(draft))
    assert reply.verification == "repaired" and [c.ref for c in reply.cards] == ["c2"]


async def test_deleting_a_product_paragraph_under_the_eligible_count_placeholder_keeps_the_answer() -> None:
    """Evaluation after G6: {{count.eligible}} is the search's count, true after a removal; checked on the draft."""
    draft = {"action": "answer",
             "recommendations": [{"product": "c1", "variant": "c1.v1"}, {"product": "c2", "variant": "c2.v1"}],
             "segments": [{"id": "s1", "text": "מצאתי {{count.eligible}} אפשרויות.", "products": []},
                          {"id": "s2", "text": f"{SHORT}: נוחות לכל היום, {{{{c1.v1.price}}}}.", "products": ["c1"]},
                          {"id": "s3", "text": f"{LONG}: עור, {{{{c2.v1.price}}}}.", "products": ["c2"]}],
             "claims": []}  # fmt: skip
    reply = await Grounder(Auditor({"s2": (True, True)}), Live()).ground(_names_input(draft))
    assert reply.verification == "repaired" and [c.ref for c in reply.cards] == ["c2"]


async def test_a_claim_citing_the_product_category_as_evidence_is_not_an_unknown_ref() -> None:
    """Evaluation after G6: c1.category is in every projected product, yet was flagged unknown_ref (7 of 8)."""
    fit = _claim("s2", "מעיל גשם", "subjective_judgment", ["c1"], [])
    fit["evidence"] = ["c1.category", "c1.name"]
    reply = await Grounder(Auditor(), Live()).ground(_input(_draft(OPEN, PRICE1, claims=[PRICE1_CLAIM, fit])))
    assert not any(f["code"] == "unknown_ref" for f in reply.trace["findings"])
    assert reply.verification == "verified"


async def test_an_ineligible_product_is_traced_to_its_paragraph_by_ref_not_by_name() -> None:
    """Review C2: the long-named paragraph was flagged for the short-named product (name containment)."""
    draft = {"action": "answer",
             "recommendations": [{"product": "c1", "variant": "c1.v1"}, {"product": "c2", "variant": "c2.v1"}],
             "segments": [{"id": "s1", "text": "בדקתי נעלי עקב.", "products": []},
                          {"id": "s2", "text": f"{SHORT}.", "products": ["c1"]},
                          {"id": "s3", "text": f"{LONG} מעור.", "products": ["c2"]}],
             "claims": []}  # fmt: skip
    reply = await Grounder(Auditor(), Live(ineligible={"c1"})).ground(_names_input(draft))
    assert reply.trace["removedSegments"] == ["s2"] and [c.ref for c in reply.cards] == ["c2"]
    assert LONG in reply.text


async def test_an_unknown_product_ref_in_a_paragraph_is_a_frame_error() -> None:
    draft = _draft(OPEN, PRICE1) | {"segments": [{"id": "s1", "text": OPEN, "products": ["c9"]}]}
    reply = await Grounder(Auditor(), Live()).ground(_input(draft))
    assert reply.trace["fallbackReason"] == "unknown_paragraph_product"


async def test_prices_and_stock_typed_as_plain_numbers_are_caught_by_code() -> None:
    """Review C3: "עולה 249" and "נשארו רק 2" passed the code checks."""
    for text in ("מעיל גשם אפור עולה 329 בלבד.", "ממעיל גשם אפור נשארו רק 2 יחידות.",
                 "ממעיל גשם אפור נשארו יחידות אחרונות.", "מעיל גשם אפור ב-329.90 בלבד."):  # fmt: skip
        reply = await Grounder(Auditor(), Live()).ground(_input(_draft(OPEN, text, "רוצה לראות עוד?")))
        codes = {f["code"] for f in reply.trace["findings"] if f["source"] == "code"}
        assert codes & {"raw_price", "raw_commercial_number", "raw_stock"}, text
        assert reply.trace["removedSegments"] == ["s2"] or reply.verification == "fallback", text


async def test_numbers_that_are_product_data_or_the_customers_own_stay() -> None:
    text = "1. מעיל גשם אפור במידה L עם שרוולים 3/4, עד 400 כמו שביקשת, עולה {{c1.v1.price}}."
    data = dataclasses.replace(_input(_draft(OPEN, text)), customer_message="מעיל גשם במידה L עד 400")
    reply = await Grounder(Auditor(), Live()).ground(data)
    assert reply.verification == "verified", reply.trace["findings"]


async def test_a_price_of_a_product_whose_colors_cost_differently_must_name_the_color() -> None:
    """Review: one price written for several colors when the lilac one costs more (A1/H1/T1/G3)."""
    candidate = _two_variant_candidate("1", "נעל א", _colored("11", "619.90", "שחור"), _colored("12", "629.90", "לילך"))
    def draft(text: str) -> dict[str, Any]:  # noqa: E306
        return {"action": "answer", "recommendations": [{"product": "c1", "variant": "c1.v1"}],
                "segments": [{"id": "s1", "text": "מצאתי נעל אחת.", "products": []},
                             {"id": "s2", "text": text, "products": ["c1"]}], "claims": []}  # fmt: skip

    unclear = await Grounder(Auditor(), Live()).ground(_custom(draft("נעל א עולה {{c1.v1.price}}."), [candidate]))
    assert any(f["code"] == "price_variant_unclear" for f in unclear.trace["findings"])
    clear = await Grounder(Auditor(), Live()).ground(
        _custom(draft("נעל א בשחורה עולה {{c1.v1.price}}."), [candidate])
    )
    assert clear.verification == "verified" and clear.cards[0].color_name == "שחור"


async def test_values_are_rechecked_after_the_audit_and_a_change_falls_back() -> None:
    """Review A2: finalize ran before the audit only; a change during the audit was published."""

    class ChangesDuringAudit(Live):
        async def __call__(self, body: dict[str, Any]) -> dict[str, Any] | None:
            if self.bodies:
                self.changed = {"c1.v1.price": "299.90"}
            return await super().__call__(body)

    live = ChangesDuringAudit()
    reply = await Grounder(Auditor(), live).ground(_input(_draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])))
    assert len(live.bodies) >= 2 and reply.verification == "fallback"
    assert reply.trace["fallbackReason"] == "changed_during_verification" and "329.90" not in reply.text

    steady = Live()
    reply = await Grounder(Auditor(), steady).ground(_input(_draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])))
    assert len(steady.bodies) == 2 and reply.trace["finalizeAfterAudit"] is True


async def test_the_fallback_never_presents_a_structured_match_as_a_fit_to_an_unverified_need() -> None:
    """Review C5 (F1): three high heels were listed as "מוצרים מתאימים" for "נוחות ליום עבודה ארוך"."""
    preference = {"requirementId": "p1", "key": "cushioning", "operator": "in",
                  "value": {"kind": "strings", "value": ["high"]}, "importance": "prefer",
                  "source": {"quote": "נוחות ליום עבודה ארוך"}}  # fmt: skip
    candidates = [_candidate("1", SHORT, _colored("11", "659.90", "שחור"))]
    reply = await Grounder(Auditor(down=True), Live()).ground(
        _custom(_draft("מצאתי.", recs=[]), candidates, preferences=[preference])
    )
    assert reply.verification == "fallback" and "מתאימים." not in reply.text
    # The preference is named as a preference that was not filtered by, never as a verified fit.
    assert "את “נוחות ליום עבודה ארוך” לקחתי כהעדפה ולא כדרישה" in reply.text and "מתאים" not in reply.text
    assert "לא המלצות" not in reply.text
    assert reply.cards[0].color_name == "שחור" and reply.cards[0].effective_price == "659.90"
    assert "659.90" not in reply.text and "•" not in reply.text  # shown as its card, not repeated in the text
