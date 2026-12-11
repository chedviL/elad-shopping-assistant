"""Answer checks (G5, search spec §17.3–17.6), offline: real Grounder, stubbed audit and .NET finalize.

The live counterparts are evals/g0b_response (mutations against the real auditor and the real finalize, and real
questions end to end). These tests pin the decisions code makes on its own: what is never published, when a paragraph
may be deleted, and when the whole draft falls back.
"""

import json
from typing import Any

from app.chat.facts import FactBook
from app.chat.grounding import FALLBACK_TEXT, NO_MATCH_TEXT, Grounder, GroundingInput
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
    assert reply.text.startswith("לפי התנאים שזוהו")  # deterministic server text with live-rechecked products


async def test_an_independent_flagged_paragraph_is_deleted_and_the_rest_kept_byte_for_byte() -> None:
    draft = _draft(OPEN, PRICE1, "הוא כולל אחריות לשנתיים.", "רוצה לצמצם לפי צבע?", claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor({"s3": (True, True)}), Live()).ground(_input(draft))
    assert reply.verification == "repaired" and "אחריות" not in reply.text
    assert reply.text.endswith("מעיל גשם אפור עולה 329.90 ₪.\n\nרוצה לצמצם לפי צבע?")


async def test_a_paragraph_that_depends_on_a_deleted_one_forces_the_fallback() -> None:
    draft = _draft(OPEN, PRICE1, "הוא כולל בטנה מחממת.", "לכן הוא מתאים לחורף.", claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor({"s3": (True, True)}), Live()).ground(_input(draft))
    assert reply.verification == "fallback" and reply.trace["fallbackReason"] == "dependent_paragraph"


async def test_the_opening_paragraph_is_never_deleted() -> None:
    draft = _draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor({"s1": (True, True)}), Live()).ground(_input(draft))
    assert reply.trace["fallbackReason"] == "opening_removed"


async def test_a_non_blocking_audit_point_does_not_change_the_answer() -> None:
    draft = _draft(OPEN, PRICE1, claims=[PRICE1_CLAIM])
    reply = await Grounder(Auditor({"s2": (False, True)}), Live()).ground(_input(draft))
    assert reply.verification == "verified" and "329.90 ₪" in reply.text
    assert [f["source"] for f in reply.trace["findings"]] == ["audit-minor"]


async def test_conversation_without_store_facts_needs_no_audit_but_store_facts_without_a_tool_do() -> None:
    audit = Auditor()
    thanks = _draft("בשמחה! אם תרצי עוד משהו, אני כאן.", recs=[], action="respond")
    reply = await Grounder(audit, Live()).ground(_input(thanks, tool=False))
    assert reply.verification == "not_required" and audit.messages == []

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
    assert reply.verification == "fallback" and reply.cards == [] and reply.text == FALLBACK_TEXT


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
