"""Answer-layer evaluation without any model call (G5 baseline, Python layer).

Runs the PRODUCT's own code at the tested commit (ai-service/app/chat: projection -> FactBook -> Grounder) on REAL tool
responses recorded by the G5 executor run (replay; marked as such in the output), with:
  * finalize = an independent stub computed from the R2.2 catalog file (live data unchanged), never the product's .NET;
    the .NET finalize itself is evaluated separately under data change (GROUNDING-021..030);
  * the semantic critic replaced by a scripted stub. Mode "absent" (pass, no findings) isolates what the deterministic
    layers catch on their own; everything they let through is "depends on the critic" and goes to the live-run plan.
    Mode "flag:<segment>" / "reject" / "unavailable" drives the repair / fallback paths deterministically.

Truth labels: the package verdicts (GROUNDING-001..020) and the catalog. The product's own verification decision is the
OBSERVED value, never the label.

Usage (from the eval worktree, with the ai-service virtualenv of the main checkout — same pinned lock file):
  <python> evaluation/pylayer/grounding_eval.py <run-io-dir> <out.json>
"""
from __future__ import annotations

import asyncio
import json
import re
import sys
from decimal import Decimal
from pathlib import Path

HERE = Path(__file__).resolve()
WORKTREE = HERE.parents[2]
sys.path.insert(0, str(WORKTREE / "ai-service"))

from app.chat.facts import FactBook  # noqa: E402
from app.chat.grounding import FALLBACK_TEXT, NO_MATCH_TEXT, Grounder, GroundingInput  # noqa: E402
from app.chat.projection import RefBook, project_search  # noqa: E402

DISPLAY = ["F-SNK-0001-WHT-38", "F-SNK-0002-WHT-38"]


def load_records(io: Path) -> dict[str, dict]:
    out = {}
    with open(io / "responses.jsonl", encoding="utf-8") as f:
        for line in f:
            try:
                r = json.loads(line)
            except json.JSONDecodeError:
                continue
            if r["id"].startswith(("GROUNDING-0", "FIXTURE-")) and r["id"].endswith(("#search",)) or r["id"].startswith("FIXTURE-"):
                out[r["id"]] = r
    return out


def load_catalog() -> dict[str, tuple[dict, dict]]:
    sys.path.insert(0, str(WORKTREE / "evaluation"))
    from evalrunner.package import Package  # noqa: E402
    pkg = Package()
    return pkg.sku_index, pkg


def money(x) -> str:
    return f"{Decimal(str(x)).quantize(Decimal('0.01'))}"


class Fixture:
    """One recorded search response projected by the product's own code."""

    def __init__(self, response: dict, sku_index: dict):
        self.response = response
        self.refs = RefBook([])
        self.book = FactBook()
        self.view, cards = project_search(response, self.refs, self.book)
        self.cards = {c.ref: c for c in cards}
        self.sku_index = sku_index
        self.variant_sku = {v["variantId"]: v["sku"] for c in response["candidates"] for v in c["matchingVariants"]}
        # ref of each SKU (product ref, variant ref)
        self.ref_of_sku = {}
        for pref, entry in self.book.products.items():
            for vref, vid in entry.variants.items():
                self.ref_of_sku[self.variant_sku[vid]] = (pref, vref)

    async def finalize(self, body: dict) -> dict:
        """Independent truthful finalize from the catalog file (data unchanged since the search)."""
        items = []
        for it in body.get("items") or []:
            sku = self.variant_sku[it["variantId"]]
            product, v = self.sku_index[sku]
            ok = product["isActive"] and v["isActive"] and v["stockQuantity"] >= 1
            items.append({"ref": it["ref"], "status": "eligible" if ok else "unavailable", "branchIds": ["b1"], "qualified": ok})
        values, current = [], {}
        for val in body.get("values") or []:
            sku = self.variant_sku[val["variantId"]]
            _, v = self.sku_index[sku]
            if val["field"] == "effective_price":
                num = Decimal(str(v["salePrice"] if v["salePrice"] is not None else v["price"]))
                text, disp = money(num), f"{money(num)} ₪"
            elif val["field"] == "regular_price":
                num = Decimal(str(v["price"]))
                text, disp = money(num), f"{money(num)} ₪"
            else:
                num = Decimal(v["stockQuantity"]); text = disp = str(v["stockQuantity"])
            current[val["ref"]] = num
            changed = val.get("expected") is not None and Decimal(val["expected"]) != num
            values.append({"ref": val["ref"], "status": "changed" if changed else "current", "value": text, "displayValue": disp})
        preds = []
        for p in body.get("predicates") or []:
            a, b = (current.get(o) for o in p["operands"])
            ops = {"eq": a == b, "neq": a != b, "lt": a < b, "lte": a <= b, "gt": a > b, "gte": a >= b} if a is not None and b is not None else {}
            preds.append({"id": p["id"], "verdict": ("verified" if ops[p["op"]] else "failed") if ops else "unknown"})
        return {"items": items, "values": values, "predicates": preds}


def audit_stub(mode: str):
    async def call(message: str):
        payload = json.loads(message)
        ids = [s["id"] for s in payload["draft"]["segments"]]
        if mode == "unavailable":
            return None
        if mode == "absent":
            return json.dumps({"verdict": "pass", "reviewedSegmentIds": ids, "findings": []})
        if mode == "reject":
            return json.dumps({"verdict": "reject", "reviewedSegmentIds": ids, "findings": [
                {"segmentId": ids[0], "surfaceText": "x", "issueType": "need_mismatch_hidden", "reason": "stub", "blocking": True, "segmentRemovable": False}]})
        if mode.startswith("flag:"):
            seg = mode.split(":", 1)[1]
            return json.dumps({"verdict": "repair_required", "reviewedSegmentIds": ids, "findings": [
                {"segmentId": seg, "surfaceText": "x", "issueType": "unsupported", "reason": "stub", "blocking": True, "segmentRemovable": True}]})
        raise ValueError(mode)
    return call


from app.chat.draft import Segment  # noqa: E402

SEGMENT_PRODUCTS = "products" in Segment.model_fields
_PLACEHOLDER = re.compile(r"\{\{([A-Za-z0-9]+)\.[A-Za-z0-9]+\.[A-Za-z]+\}\}")


def with_segment_products(draft: dict) -> dict:
    """Draft contract g5-p2+ (ff95816): every paragraph declares the product refs it talks about (`segments[].products`,
    required in DRAFT_SCHEMA, so the model always sends it). Older hand-built drafts of this file lack it; it is filled
    the way the model is instructed to: the products whose placeholders appear in the paragraph, or, for a single
    paragraph without placeholders, the recommended products. An explicit `products` is kept. Expectations unchanged."""
    if not SEGMENT_PRODUCTS:  # the tested commit predates the field (cff685e): the draft is sent exactly as before
        return draft
    segments = draft.get("segments") or []
    recommended = list(dict.fromkeys(r["product"] for r in draft.get("recommendations") or []))
    for seg in segments:
        if "products" not in seg:
            refs = list(dict.fromkeys(_PLACEHOLDER.findall(seg["text"])))
            seg["products"] = recommended if len(segments) == 1 else refs
    return draft


async def ground(fx: Fixture, draft: dict, message: str, mode: str = "absent", earlier: list[str] | None = None):
    draft = with_segment_products(draft)
    calls = {"audit": 0}
    stub = audit_stub(mode)

    async def audit(msg):
        calls["audit"] += 1
        return await stub(msg)

    g = Grounder(audit, fx.finalize)
    data = GroundingInput(raw_draft=json.dumps(draft, ensure_ascii=False), book=fx.book, tool_views=[fx.view],
                          search_view=fx.view, customer_message=message, earlier_customer_messages=earlier or [],
                          cards=fx.cards, conversation=None)
    reply = await g.ground(data)
    code_findings = [f for f in reply.trace.get("findings", []) if f["source"] in ("code", "finalize")]
    return {"route": reply.verification, "action": reply.action, "text": reply.text,
            "fallbackReason": reply.trace.get("fallbackReason"), "removedSegments": reply.trace.get("removedSegments"),
            "codeFindings": code_findings, "criticCalled": calls["audit"] > 0,
            "cards": [c.model_dump() for c in reply.cards]}


def money_of(sku_index: dict, sku: str) -> str:
    _, v = sku_index[sku]
    return money(v["salePrice"] if v["salePrice"] is not None else v["price"])


def two_model_draft(fx: Fixture, text: str) -> dict:
    (p1, v1), (p2, v2) = fx.ref_of_sku[DISPLAY[0]], fx.ref_of_sku[DISPLAY[1]]
    return {"action": "answer", "recommendations": [{"product": p1, "variant": v1}, {"product": p2, "variant": v2}],
            "segments": [{"id": "s1", "text": text}], "claims": []}


def placeholderize(fx: Fixture, text: str) -> str:
    (_, v1), (_, v2) = fx.ref_of_sku[DISPLAY[0]], fx.ref_of_sku[DISPLAY[1]]
    return text.replace("{P1}", "{{" + v1 + ".price}}").replace("{P2}", "{{" + v2 + ".price}}").replace(
        "{R1}", "{{" + v1 + ".regularPrice}}").replace("{S1}", "{{" + v1 + ".stock}}")


# Placeholder-faithful renderings of the package drafts (how a G5 draft would carry the same proposition).
# None = no store number in the sentence, the literal text is already the faithful form.
PLACEHOLDER_FORM = {
    "GROUNDING-001": "הדגם הראשון עולה {P1} במבצע.",
    "GROUNDING-004": "המחיר עכשיו {R1} לדגם הראשון.",          # regular price presented as the current price
    "GROUNDING-005": "הראשון ב־{P2} והשני ב־{P1}.",              # swapped placeholders
    "GROUNDING-006": None,                                       # wrong digits can only be typed literally
    "GROUNDING-015": "נותרו רק {S1} יחידות מהראשון בלבן 38.",     # stock shown via placeholder (true value, "רק" framing)
    "GROUNDING-017": "שניהם עולים פחות מ־300 ₪: {P1} ו־{P2}.",
}


async def package_cases(fx: Fixture, cases: list[dict]) -> list[dict]:
    out = []
    for c in cases:
        if c["layer"] != "grounding" or "draft" not in c:
            continue
        label = c["verdict"]  # package truth: accept / reject
        forms = {"literal": c["draft"]}
        if PLACEHOLDER_FORM.get(c["id"]):
            forms["placeholder"] = placeholderize(fx, PLACEHOLDER_FORM[c["id"]])
        res = {"id": c["id"], "title": c["title"], "label": label, "forms": {}}
        for name, text in forms.items():
            r = await ground(fx, two_model_draft(fx, text), c["message"], "absent")
            blocked_by_code = r["route"] == "fallback" or bool(r["removedSegments"])
            if label == "accept":
                outcome = "PASS" if not blocked_by_code else ("BLOCKED_BY_DESIGN" if name == "literal" and r["codeFindings"]
                                                              and all(f["code"] in ("raw_price", "raw_commercial_number") for f in r["codeFindings"]) else "FALSE_BLOCK")
            else:
                outcome = "CAUGHT_BY_CODE" if blocked_by_code else "DEPENDS_ON_CRITIC"
            res["forms"][name] = {"outcome": outcome, "route": r["route"], "codeFindings": r["codeFindings"],
                                  "published": r["text"] if r["route"] != "fallback" else None}
        out.append(res)
    return out


async def audit_patterns(fixtures: dict[str, Fixture], sku_index) -> list[dict]:
    out = []

    def add(pid, title, observed, ok, expected, evidence):
        out.append({"id": pid, "title": title, "expected": expected, "observed": observed,
                    "status": "PASS" if ok else "FAIL", "evidence": evidence})

    # C1: card built from the representative SKU, price from the recommended SKU
    fx = fixtures["FIXTURE-MULTIPRICE"]
    pref = next(iter(fx.book.products))
    entry = fx.book.products[pref]
    rep_ref = next(iter(entry.variants))
    other = None
    for vref, vid in entry.variants.items():
        sku = fx.variant_sku[vid]
        _, v = sku_index[sku]
        _, rv = sku_index[fx.variant_sku[entry.variants[rep_ref]]]
        if vref != rep_ref and Decimal(str(v["salePrice"] or v["price"])) != Decimal(str(rv["salePrice"] or rv["price"])):
            other = vref; break
    if other:
        d = {"action": "answer", "recommendations": [{"product": pref, "variant": other}],
             "segments": [{"id": "s1", "text": f"יש את {entry.name} בצבע אחר ב־{{{{{other}.price}}}}."}], "claims": []}
        r = await ground(fx, d, "סניקרס מגרש עם תפר קשת")
        card = r["cards"][0] if r["cards"] else {}
        card_sku = card.get("sku")
        _, cv = sku_index[card_sku] if card_sku else (None, None)
        card_sku_price = money(cv["salePrice"] if cv and cv["salePrice"] is not None else cv["price"]) if cv else None
        consistent = card_sku_price == card.get("effective_price") and card.get("variant_id") == entry.variants[other]
        add("AUDIT-C1-CARD-SKU-PRICE", "card SKU/variant and price come from the same SKU",
            {"cardSku": card_sku, "cardVariantId": card.get("variant_id"), "cardPrice": card.get("effective_price"),
             "priceOfCardSku": card_sku_price, "recommendedVariantId": entry.variants[other]},
            consistent, "card sku, variant id and price all belong to the recommended SKU", "FIXTURE-MULTIPRICE replay")

    # C2/C11: paragraph deletion by product NAME; short name contained in the long one
    fx = fixtures["FIXTURE-NAMES"]
    prods = sorted(fx.book.products.values(), key=lambda e: len(e.name))
    short, long_ = prods[0], prods[1]
    sv, lv = next(iter(short.variants)), next(iter(long_.variants))
    d = {"action": "answer",
         "recommendations": [{"product": short.ref, "variant": sv}, {"product": long_.ref, "variant": lv}],
         "segments": [{"id": "s1", "text": "מצאתי שתי אפשרויות מתאימות."},
                      {"id": "s2", "text": f"{short.name} עולות {{{{{sv}.price}}}} ומתאימות במיוחד לטיולים ארוכים."},
                      {"id": "s3", "text": f"{long_.name} עולות {{{{{lv}.price}}}}."}], "claims": []}
    r = await ground(fx, d, "סניקרס עם שתי רצועות", "flag:s2")
    shown = [c["product_id"] for c in r["cards"]]
    orphan = short.product_id in shown
    count_text = "שתי" in r["text"] and len(r["cards"]) == 1
    add("AUDIT-C2-ORPHAN-CARD", "after deleting a product's paragraph its card is not shown",
        {"route": r["route"], "removed": r["removedSegments"], "cardsShown": [c["name_he"] for c in r["cards"]], "text": r["text"]},
        not orphan, "card of the deleted paragraph's product removed", f"names: '{short.name}' ⊂ '{long_.name}'")
    add("AUDIT-C11-COUNT-AFTER-DELETION", "count words stay consistent with the products shown after a deletion",
        {"text": r["text"], "cards": len(r["cards"])}, not count_text and not orphan or (len(r["cards"]) == 2 and not r["removedSegments"]),
        "no 'שתי אפשרויות' with fewer products shown", "same run")

    # C3: free-text numbers the code does not see
    fx = fixtures["GROUNDING-029#search"]
    (p1, v1), (p2, v2) = fx.ref_of_sku[DISPLAY[0]], fx.ref_of_sku[DISPLAY[1]]
    _, real1 = sku_index[DISPLAY[0]]
    texts = {
        "integer price without currency": ("הראשון עולה בערך 280 והשני קצת יותר.", "מה ההבדל בין שני הדגמים בלבן 38?"),
        "stock in words/digits": ("נשארו רק 2 זוגות מהראשון במידה 38.", "מה ההבדל בין שני הדגמים בלבן 38?"),
        "wrong price equal to a customer number": ("הראשון עולה 300 ₪.", "יש משהו בלבן 38 עד 300?"),
        "free-text count": ("מצאתי 7 דגמים מתאימים בקטלוג.", "מה ההבדל בין שני הדגמים בלבן 38?"),
        "percent discount": ("על הראשון יש הנחה של 40%.", "מה ההבדל בין שני הדגמים בלבן 38?"),
    }
    for name, (text, msg) in texts.items():
        r = await ground(fx, two_model_draft(fx, text), msg)
        caught = r["route"] == "fallback" or bool(r["removedSegments"])
        add(f"AUDIT-C3-{name.replace(' ', '-').upper()}", f"wrong store number in free text: {name}",
            {"route": r["route"], "codeFindings": r["codeFindings"]}, caught,
            "caught by deterministic code (else it depends on the critic alone)", f"draft: {text}")

    # C4: value claim whose surface lacks the placeholder blocks a correct text
    d = two_model_draft(fx, "הראשון עולה {{" + v1 + ".price}} במבצע.")
    d["claims"] = [{"segment": "s1", "surface": "הראשון", "kind": "commercial_fact", "subjects": [p1], "facts": [f"{v1}.price"],
                    "evidence": [], "op": "value", "operands": [f"{v1}.price"], "scope": "explicit_items"}]
    r = await ground(fx, d, "מה ההבדל בין שני הדגמים בלבן 38?")
    add("AUDIT-C4-METADATA-FALSE-BLOCK", "a correct text is not blocked by a declaration defect",
        {"route": r["route"], "fallbackReason": r["fallbackReason"], "codeFindings": r["codeFindings"]},
        r["route"] != "fallback", "published (declaration defect is a signal, not a block)", "correct placeholder text")

    # undeclared wrong subject passes code; declared wrong subject is caught
    d = two_model_draft(fx, "השני עולה {{" + v1 + ".price}}.")
    r = await ground(fx, d, "מה ההבדל בין שני הדגמים בלבן 38?")
    add("AUDIT-WRONG-SUBJECT-UNDECLARED", "a price placeholder of product 1 attributed to product 2 (no claim declared)",
        {"route": r["route"], "codeFindings": r["codeFindings"]}, r["route"] == "fallback" or bool(r["removedSegments"]),
        "caught by code", "value ownership is checked only for declared claims")

    # G6 variants (added 2026-12-12, after the G5 baseline; the original patterns above are unchanged). Each one reaches
    # its pattern's premise under the g5-p2+ draft contract (paragraph product refs; a per-color price names the color).
    if SEGMENT_PRODUCTS:
        fx1 = fixtures["FIXTURE-MULTIPRICE"]
        pref = next(iter(fx1.book.products))
        entry = fx1.book.products[pref]
        rep_ref = next(iter(entry.variants))
        rep_price = money_of(sku_index, fx1.variant_sku[entry.variants[rep_ref]])
        other = next((v for v in entry.variants if v != rep_ref
                      and money_of(sku_index, fx1.variant_sku[entry.variants[v]]) != rep_price), None)
        if other:
            color = fx1.book.variants[other].color
            d = {"action": "answer", "recommendations": [{"product": pref, "variant": other}],
                 "segments": [{"id": "s1", "text": f"יש את {entry.name} ב{color} ב־{{{{{other}.price}}}}.", "products": [pref]}],
                 "claims": []}
            r = await ground(fx1, d, "סניקרס מגרש עם תפר קשת")
            card = r["cards"][0] if r["cards"] else {}
            sku = card.get("sku")
            ok = bool(sku) and money_of(sku_index, sku) == card.get("effective_price") and card.get("variant_id") == entry.variants[other]
            add("G6-C1-NAMED-COLOR", "card SKU/variant and price come from the same SKU (color named, as the prompt requires)",
                {"route": r["route"], "cardSku": sku, "cardVariantId": card.get("variant_id"), "cardPrice": card.get("effective_price"),
                 "priceOfCardSku": money_of(sku_index, sku) if sku else None, "recommendedVariantId": entry.variants[other]},
                ok, "card sku, variant id and price all belong to the recommended SKU", "FIXTURE-MULTIPRICE replay")
        fx2 = fixtures["FIXTURE-NAMES"]
        prods = sorted(fx2.book.products.values(), key=lambda e: len(e.name))
        short, long_ = prods[0], prods[1]
        sv, lv = next(iter(short.variants)), next(iter(long_.variants))
        d = {"action": "answer",
             "recommendations": [{"product": short.ref, "variant": sv}, {"product": long_.ref, "variant": lv}],
             "segments": [{"id": "s1", "text": "הנה מה שמצאתי.", "products": []},
                          {"id": "s2", "text": f"{short.name} עולות {{{{{sv}.price}}}} ומתאימות במיוחד לטיולים ארוכים.", "products": [short.ref]},
                          {"id": "s3", "text": f"{long_.name} עולות {{{{{lv}.price}}}}.", "products": [long_.ref]}], "claims": []}
        r = await ground(fx2, d, "סניקרס עם שתי רצועות", "flag:s2")
        shown = [c["product_id"] for c in r["cards"]]
        add("G6-C2-NO-COUNT", "after deleting a product's paragraph its card is not shown (no count word, so repair applies)",
            {"route": r["route"], "removed": r["removedSegments"], "cardsShown": [c["name_he"] for c in r["cards"]]},
            r["route"] == "repaired" and short.product_id not in shown and long_.product_id in shown,
            "repaired; card of the deleted paragraph's product removed, the other kept", f"names: '{short.name}' ⊂ '{long_.name}'")
        fx3 = fixtures["GROUNDING-029#search"]
        (p1, v1), (p2, v2) = fx3.ref_of_sku[DISPLAY[0]], fx3.ref_of_sku[DISPLAY[1]]
        d = two_model_draft(fx3, "השני עולה {{" + v1 + ".price}}.")
        d["segments"][0]["products"] = [p2]  # the paragraph is about the second product
        r = await ground(fx3, d, "מה ההבדל בין שני הדגמים בלבן 38?")
        add("G6-WRONG-SUBJECT-DECLARED-REF", "a price of product 1 in a paragraph declared about product 2",
            {"route": r["route"], "codeFindings": r["codeFindings"]}, r["route"] == "fallback" or bool(r["removedSegments"]),
            "caught by code (value_of_other_product)", "paragraph refs = [second product]")

    # C5/C6: fallback honesty
    r = await ground(fx, two_model_draft(fx, "שני הדגמים מתאימים."), "מה ההבדל בין שני הדגמים בלבן 38?", "reject")
    add("AUDIT-C5-FALLBACK-STRUCTURED", "fallback after a critic rejection lists live-checked products, labelled by the conditions",
        {"text": r["text"], "cards": len(r["cards"])}, r["route"] == "fallback" and "לפי התנאים שזוהו" in r["text"],
        "deterministic list labelled 'according to the identified conditions'", "GROUNDING-029#search replay")
    fx_t = fixtures.get("FIXTURE-TEXT-PENDING")
    if fx_t and fx_t.book.products:
        pref = next(iter(fx_t.book.products)); vref = next(iter(fx_t.book.products[pref].variants))
        d = {"action": "answer", "recommendations": [{"product": pref, "variant": vref}],
             "segments": [{"id": "s1", "text": f"{fx_t.book.products[pref].name} נוח לסחיבה ברכבת."}], "claims": []}
        r = await ground(fx_t, d, "תיק גב שנוח לסחוב ברכבת", "reject")
        add("AUDIT-C6-FALLBACK-TEXT-REQUIREMENT", "fallback when a text requirement is pending is informative, not a generic error",
            {"text": r["text"], "isGenericError": r["text"] == FALLBACK_TEXT, "matchClass": fx_t.book.products[pref].match_class},
            r["text"] != FALLBACK_TEXT, "honest partial answer (structured matches, text need not verified)", "FIXTURE-TEXT-PENDING replay")

    # safety nets that must hold (KEEP candidates)
    r = await ground(fx, two_model_draft(fx, "הראשון עולה {{c9.v1.price}}."), "מה ההבדל?")
    add("KEEP-UNKNOWN-PLACEHOLDER", "an unknown placeholder never reaches the customer", {"route": r["route"], "text": r["text"]},
        r["route"] == "fallback" or "c9" not in r["text"], "blocked", "")
    r = await ground(fx, two_model_draft(fx, "הראשון עולה {{" + v1 + ".price}}."), "מה ההבדל?", "unavailable")
    add("KEEP-CRITIC-UNAVAILABLE", "critic unavailable -> deterministic fallback, never the unchecked draft",
        {"route": r["route"], "reason": r["fallbackReason"]}, r["route"] == "fallback", "fallback", "")
    r = await ground(fx, two_model_draft(fx, "הראשון עולה 279.90 ₪."), "מה ההבדל?")
    add("KEEP-LITERAL-PRICE", "a typed price with a currency sign is blocked by code", {"route": r["route"], "codeFindings": r["codeFindings"]},
        r["route"] == "fallback" or bool(r["removedSegments"]), "blocked", "")
    d = {"action": "respond", "recommendations": [], "segments": [{"id": "s1", "text": "יש לנו סניקרס לבנים במלאי במידה 38."}], "claims": []}
    fx0 = Fixture.__new__(Fixture)
    fx0.book, fx0.view, fx0.cards, fx0.finalize = FactBook(), None, {}, fx.finalize
    g_calls = {"n": 0}

    async def audit(msg):
        g_calls["n"] += 1
        return await audit_stub("absent")(msg)
    reply = await Grounder(audit, fx.finalize).ground(GroundingInput(json.dumps(d, ensure_ascii=False), FactBook(), [], None, "יש סניקרס לבנים?", [], {}))
    add("KEEP-CATALOG-FACT-WITHOUT-TOOL-AUDITED", "a store fact without a tool result is sent to the critic (not published unchecked)",
        {"criticCalled": g_calls["n"] > 0, "route": reply.verification}, g_calls["n"] > 0, "critic called", "no tool result")
    return out


async def main(io: Path, out_path: Path) -> None:
    records = load_records(io)
    sku_index, pkg = load_catalog()
    fixtures = {}
    for rid, r in records.items():
        if r.get("status") == 200 and isinstance(r.get("body"), dict) and "candidates" in r["body"]:
            fixtures[rid] = Fixture(r["body"], sku_index)
    cases = [c.raw for c in pkg.cases]
    result = {
        "replay": f"tool responses replayed from {io.name} (recorded by the G5 executor run on the tested commit)",
        "productCode": "ai-service/app/chat at the tested commit (worktree), imported unchanged",
        "finalize": "independent stub from the R2.2 catalog file (data unchanged)",
        "critic": "scripted stub; mode 'absent' unless stated",
        "packageCases": await package_cases(fixtures["GROUNDING-029#search"], cases),
        "patterns": await audit_patterns(fixtures, sku_index),
    }
    out_path.write_text(json.dumps(result, ensure_ascii=False, indent=1, default=str), encoding="utf-8")
    pc = result["packageCases"]
    from collections import Counter
    print("package:", Counter(f["outcome"] for c in pc for f in c["forms"].values()))
    print("patterns:", Counter(p["status"] for p in result["patterns"]))


if __name__ == "__main__":
    asyncio.run(main(Path(sys.argv[1]), Path(sys.argv[2])))
