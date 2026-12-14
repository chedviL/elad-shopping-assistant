"""Checks a natural draft before anything reaches the customer (search spec §17.3–17.6, P0 baseline).

    draft (untrusted proposal)
      -> structure + refs + spans + ownership + raw numbers                 (code, here)
      -> live recheck of recommended SKUs, shown values, typed comparisons   (.NET /internal/tools/finalize)
      -> batch audit of the whole rendered text                              (one separate model call)
      -> publish | delete independent offending paragraphs | deterministic fallback

Nothing the model wrote is trusted because it is well formed: a placeholder resolves only to a value bound
in this turn, a recommendation only to a product of this turn's tool result, and prose with store facts is
published only after the audit passed (or after deleting exactly the paragraphs it flagged, when the rest
stays coherent). If a required check cannot run (budget, deadline, provider or .NET failure), the draft is
not published.
"""

import re
import time
from collections.abc import Awaitable, Callable
from dataclasses import dataclass, field
from typing import Any

from app.chat.audit import audit_message, parse_audit
from app.chat.draft import Draft, parse_draft, placeholders, render
from app.chat.facts import NUMBER, FactBook, VariantEntry, number_key, numbers_in
from app.chat.schemas import ProductCard

# Fallback texts (deterministic, spec §18.3). Each says honestly what happened: a technical failure is never
# presented as "no products", and a structured match is never presented as a fit to an unverified need.
TECHNICAL_FALLBACK_TEXT = "מצטער, לא הצלחתי להשלים את הבקשה הפעם. אפשר לנסות שוב בעוד רגע."
CLARIFY_FALLBACK_TEXT = (
    "לא הצלחתי להבין בדיוק מה לחפש. אפשר לכתוב איזה מוצר מחפשים, ואם יש גם מידה, צבע או תקציב?"
)
FALLBACK_TEXT = "מצטער, לא הצלחתי להשלים את הבקשה הפעם. אפשר לנסח אותה מחדש או לנסות שוב בעוד רגע."
# A conversational answer (no product presented) that the audit did not accept: no error text and no product
# list in its place. It states only what is true of the assistant (nothing verified on this) and declines.
CONVERSATIONAL_FALLBACK_TEXT = (
    "אין לי מידע מאומת על כך, ולכן לא אוכל לאשר את זה. אשמח לעזור לכם למצוא מוצר בקטלוג ולבדוק את המחיר,"
    " הצבעים, המידות והזמינות שלו. מה תרצו לחפש?"
)
NO_MATCH_TEXT = "לא מצאתי משהו שמתאים לכל מה שביקשת. אפשר לשנות או לוותר על אחד הפרטים, ואבדוק שוב."
# Fallback reasons that are technical (nothing is known about the catalog) or a failure to understand the
# request (no search ran); everything else is a verification outcome on a real tool result.
_TECHNICAL_REASONS = {
    "finalize_unavailable",
    "audit_unavailable",
    "llm_failed_after_tool",
    "deadline",
    "llm_budget",
}
_UNDERSTANDING_REASONS = {"tool_round_limit"}

_COMPARISONS = {"eq", "neq", "lt", "lte", "gt", "gte"}
# "שקל" as a word, not inside "משקל" (weight): "במשקל 490 גרם" is a measure, never a price.
_CURRENCY = re.compile(r"(₪|ש\"ח|ש״ח|(?<!מ)שקל)")
# A number followed by a unit of measure is a measure (weight, volume, length), not a price or a stock.
_MEASURE_AFTER = re.compile(
    r"^\s*(גרם|גר'|ג'|ק\"ג|ק״ג|קילו|ליטר|ל'|מ\"ל|מ״ל|ס\"מ|ס״מ|מ\"מ|מ״מ|מטר|אינץ'|אינץ׳"
    r"|g|kg|l|ml|cm|mm)(?![א-תa-z])"
)
_LIST_MARKER = re.compile(r"(?m)^\s*\d{1,2}[.)]\s")
# Words before a number that make it the customer's budget, not a product's price ("עד 300 ₪").
# Words right before a number that make it a price even without a currency sign ("עולה 249").
# A price word, then any hedge ("עולה בערך 280", "במחיר של כ-300"): the number after it is a price even
# without a currency sign.
_HEDGE_WORDS = "בערך|בסביבות|סביב|רק|כמעט|אפילו|בסך הכל|שלו|שלה|שלהם|שלהן|של|הוא|היא|לך|לכם|קצת|יותר|פחות"
_HEDGE = rf"(?:(?:{_HEDGE_WORDS}|מ-|מ־|מ|עד|כ-|כ־|כ)\s*)*"
_PRICE_WORDS = re.compile(
    rf"(עולה|עולות|עולים|יעלה|תעלה|במחיר|המחיר|מחירו|מחירה|מחירם|מחירן|עלותו|עלותה|תמורת|ב-|ב־)\s*{_HEDGE}$"
)
_BUDGET_WORDS = re.compile(r"(עד|מתחת ל|פחות מ|תקציב|בתקציב|מעל|יותר מ|בין|לא יותר מ|מקסימום|בטווח)\s*-?\s*$")
# A stock statement must come from a {{...stock}} placeholder; these phrases state stock without one.
_STOCK_CLAIM = re.compile(
    r"(?<![א-ת])(נשאר|נשארו|נשארה|נותר|נותרו|נותרה)(?![א-ת])"
    r"|(יחידות|זוגות|פריטים|יחידה|זוג) (אחרונ|בודד)|מלאי מוגבל|(עומד|עומדת|עומדים|עומדות) להיגמר"
    r"|(?<![א-ת])(אוזל|אוזלת|אוזלים|כמעט אזל)"
)
# A number of products typed as digits or as a Hebrew number word ("מצאתי 7 אפשרויות", "שלוש אפשרויות").
_COUNT_NOUN = r"(אפשרויות|מוצרים|דגמים|פריטים|תוצאות|התאמות)"
_DIGIT_COUNT = re.compile(rf"(\d+)\s*{_COUNT_NOUN}")
_WORD_NUMBERS = {
    "אחד": 1,
    "אחת": 1,
    "שני": 2,
    "שתי": 2,
    "שניים": 2,
    "שתיים": 2,
    "שלוש": 3,
    "שלושה": 3,
    "ארבע": 4,
    "ארבעה": 4,
    "חמש": 5,
    "חמישה": 5,
    "שש": 6,
    "שישה": 6,
    "שבע": 7,
    "שבעה": 7,
    "שמונה": 8,
    "תשע": 9,
    "תשעה": 9,
    "עשר": 10,
    "עשרה": 10,
}
_WORD_ALTERNATION = "|".join(sorted(_WORD_NUMBERS, key=len, reverse=True))
_WORD_COUNT = re.compile(rf"(?<![א-ת])ו?({_WORD_ALTERNATION})\s+{_COUNT_NOUN}")
_DISCOUNT = re.compile(r"(\d+(?:[.,]\d+)?)\s*(%|אחוז)")
_DISCOUNT_WORD = re.compile(r"הנחה|מבצע|חיסכון|זול ב")
# Words that say how many products the text presents (wrong once a product's paragraph is deleted).
_SIGNALS = {"claim_span_missing", "value_not_in_text", "raw_number"}
_HEB = "א-ת"
_QUANTITY = re.compile(
    rf"(?<![{_HEB}])ו?(שתי|שני|שתיים|שניים|שלוש|שלושה|ארבע|ארבעה|חמש|חמישה|שתיהן|שניהם|שלושתן|שלושתם"
    rf"|כולן|כולם)(?![{_HEB}])|\d+\s*(אפשרויות|מוצרים|דגמים|זוגות|פריטים|תוצאות)"
)
_FINALS = str.maketrans("ךםןףץ", "כמנפצ")
# Words that make a paragraph depend on the one before it: deleting that one would leave it dangling or
# misleading.
_DEPENDENT_START = re.compile(
    r"^\s*(לכן|ולכן|בגלל|לעומת|לעומתו|לעומתה|לעומתם|בנוסף|אבל|אך|ואילו|מצד שני"
    r"|גם הוא|גם היא|הוא |היא |הם |הן |זה |זו |שניהם|שתיהן)"
)
# The only conversational replies that skip the audit: the text is fixed here, never the model's (spec §17.4).
# The model only chooses the kind; any other conversational text (a question, an explanation, a policy, a fact
# about the store) is free text and goes to the audit. No keyword list decides what is safe.
_TEMPLATES: dict[str, tuple[str, str]] = {
    "greeting": ("respond", "שלום! אני היועץ לקניות של החנות. ספרו לי מה אתם מחפשים, ואחפש בשבילכם בקטלוג."),
    "thanks": ("respond", "בשמחה! אם תרצו לחפש עוד משהו, אני כאן."),
    "capabilities": (
        "respond",
        "אני יכול לחפש בשבילכם מוצרים בקטלוג של החנות: לפי סוג המוצר, צבע, מידה, תקציב או השימוש שאתם צריכים,"
        " ולצמצם את התוצאות לפי מה שחשוב לכם. מה תרצו לחפש?",
    ),
    # G8 F12: "אתה בן אדם?" is answered directly and honestly, not with the capabilities text.
    "identity": (
        "respond",
        "אני לא בן אדם. אני עוזר ממוחשב של החנות, ואשמח לעזור לכם למצוא מוצרים בקטלוג. מה תרצו לחפש?",
    ),
    "out_of_scope": (
        "unsupported",
        "בזה אני לא יכול לעזור. אני היועץ לקניות של החנות, ואשמח לעזור לכם למצוא מוצר מתאים בקטלוג.",
    ),
}


@dataclass
class Finding:
    segment: str | None  # None = the whole draft
    code: str
    detail: str
    source: str = "code"  # code | finalize | audit
    removable: bool = True

    def as_dict(self) -> dict[str, Any]:
        return {"segment": self.segment, "code": self.code, "detail": self.detail, "source": self.source}


@dataclass
class GroundedReply:
    action: str  # answer | clarify | respond | unsupported | fallback
    text: str
    cards: list[ProductCard]
    verification: str  # verified | repaired | not_required | fallback
    trace: dict[str, Any] = field(default_factory=dict)
    blocks: list[dict[str, Any]] | None = None  # verified/repaired answers: text interleaved with the cards


AuditCall = Callable[[str], Awaitable[str | None]]  # returns raw text, or None if the call could not run
FinalizeCall = Callable[[dict[str, Any]], Awaitable[dict[str, Any] | None]]  # None = .NET failure


@dataclass
class GroundingInput:
    raw_draft: str | None
    book: FactBook
    tool_views: list[dict[str, Any]]
    search_view: dict[str, Any] | None
    customer_message: str
    earlier_customer_messages: list[str]
    cards: dict[str, ProductCard]  # product ref -> card from the tool result
    conversation: dict[str, Any] | None = None  # recent messages + products already shown (for references)
    color_families: dict[str, str] = field(default_factory=dict)  # Hebrew color name -> its family's name
    attributes: dict[str, Any] = field(default_factory=dict)  # Registry key -> catalog.AttributeLabel


class Grounder:
    def __init__(self, audit: AuditCall, finalize: FinalizeCall) -> None:
        self._audit = audit
        self._finalize = finalize

    async def ground(self, data: GroundingInput) -> GroundedReply:
        trace: dict[str, Any] = {"route": None, "findings": [], "removedSegments": [], "audit": None}
        timings: dict[str, float] = {}
        trace["timingsMs"] = timings  # checks, live recheck and audit (the audit is also in llmCalls)
        started = time.perf_counter()
        draft, problem = parse_draft(data.raw_draft)
        if draft is None:
            return await self.fallback(data, trace, f"invalid_draft:{problem}")
        if draft.dropped_claims:
            trace["droppedClaims"] = draft.dropped_claims
        draft, normalized = _drop_duplicate_currency(draft)
        if normalized:
            trace["normalized"] = normalized
        trace["draft"] = draft.model_dump()
        draft, stripped = _strip_extra_counts(draft, data.book)
        if stripped:
            # Code-proven false ("עוד {{count.eligible}}" = the total, shown products included): the sentence
            # goes before the audit, which then reads the text that will be published.
            trace["countSentencesRemoved"] = stripped

        template = self._template(draft, data.book)
        if template is not None:
            trace["route"] = "not_required"
            trace["template"] = draft.conversational
            return GroundedReply(
                action=draft.action, text=template, cards=[], verification="not_required", trace=trace
            )
        if draft.conversational != "none":
            # Not a pure conversational turn: the model's own text is kept and audited.
            trace["templateIgnored"] = draft.conversational

        fatal = self._fatal(draft, data.book)
        if fatal:
            trace["findings"] = [f.as_dict() for f in fatal]
            return await self.fallback(data, trace, fatal[0].code)

        mentions = _mentions(draft, data.book)
        findings = self._deterministic(draft, data)
        timings["checks"] = _elapsed(started)
        started = time.perf_counter()
        live = await self._live(draft, data.book, mentions)
        timings["finalize"] = _elapsed(started)
        if live is None:
            trace["findings"] = [f.as_dict() for f in findings]
            return await self.fallback(data, trace, "finalize_unavailable")
        findings += live.findings
        trace["finalize"] = live.raw

        rendered = []
        for s in draft.segments:
            refs = placeholders(s.text)
            if all(r in live.display for r in refs):
                rendered.append({"id": s.id, "text": render(s.text, live.display)})
            else:  # an unknown placeholder never reaches the customer; the paragraph is already flagged
                rendered.append({"id": s.id, "text": re_mark_unknown(s.text, live.display)})

        # Every model-written text is audited; only the fixed templates above skip it.
        started = time.perf_counter()
        raw = await self._audit(
            audit_message(
                customer_message=data.customer_message,
                earlier_customer_messages=data.earlier_customer_messages,
                conversation=data.conversation,
                tool_views=data.tool_views,
                segments=rendered,
                recommendations=[data.book.products[r.product].name for r in draft.recommendations],
                deterministic_findings=[f.as_dict() for f in findings],
                color_families=data.color_families,
            )
        )
        timings["audit"] = _elapsed(started)
        report = parse_audit(raw, [s.id for s in draft.segments])
        if report is None:
            trace["findings"] = [f.as_dict() for f in findings]
            trace["audit"] = {"status": "unavailable" if raw is None else "invalid", "raw": raw}
            return await self.fallback(data, trace, "audit_unavailable")
        trace["audit"] = report.model_dump()
        if report.verdict == "reject":
            trace["findings"] = [f.as_dict() for f in findings]
            return await self.fallback(data, trace, "audit_reject")
        # Non-blocking points are kept in the trace (calibration data); they do not change the answer.
        findings += [
            Finding(
                f.segmentId,
                f.issueType,
                f"{f.surfaceText} | {f.reason}",
                "audit" if f.blocking else "audit-minor",
                f.segmentRemovable,
            )
            for f in report.findings
        ]
        trace["findings"] = [f.as_dict() for f in findings]

        blocking = [f for f in findings if f.source not in ("code-signal", "audit-minor")]
        whole = [f for f in blocking if f.segment is None]
        if whole:
            return await self.fallback(data, trace, whole[0].code)
        bad = {f.segment for f in blocking}
        keep = [s for s in rendered if s["id"] not in bad]
        recommendations = [r for r in draft.recommendations if r.product not in live.dropped]
        replace_opening = False
        if bad:
            replaceable = _opening_replaceable(draft, rendered, mentions, data.search_view)
            reason, replace_opening = self._removal_blocker(
                draft, rendered, bad, blocking, recommendations, mentions, replaceable
            )
            if reason:
                return await self.fallback(data, trace, reason)
            trace["removedSegments"] = sorted(s for s in bad if s is not None)
        # Cards follow the text by ref: a product no kept paragraph talks about is not shown either.
        kept_products = set().union(*(mentions[s["id"]] for s in keep))
        unreferenced = [r.product for r in recommendations if r.product not in kept_products]
        if unreferenced:
            trace["cardsWithoutText"] = unreferenced
        recommendations = [r for r in recommendations if r.product in kept_products]

        # The audit took seconds: the commercial values are checked once more right before publishing.
        again = await self._live(draft, data.book, mentions)
        if again is None:
            return await self.fallback(data, trace, "finalize_unavailable")
        trace["finalizeAfterAudit"] = _live_signature(again) == _live_signature(live)
        if not trace["finalizeAfterAudit"]:
            return await self.fallback(data, trace, "changed_during_verification")

        if replace_opening and data.search_view is not None:
            # Only the opening was wrong: the store writes it (what was found, by which conditions, and what
            # was not verified); every product paragraph is the audited text, unchanged.
            opening = rendered[0]
            text = _code_opening(data.search_view, trace, data.customer_message, len(recommendations))
            keep = [{"id": opening["id"], "text": text}] + [s for s in keep if s["id"] != opening["id"]]
            trace["openingReplaced"] = {"segment": opening["id"], "text": opening["text"]}
        trace["route"] = "repaired" if bad or replace_opening else "verified"
        cards = self._cards(recommendations, data.cards, live.display, data.book)
        cards, blocks = _interleave(keep, mentions, cards)
        return GroundedReply(
            action=draft.action,
            text="\n\n".join(s["text"] for s in keep),
            cards=cards,
            verification=trace["route"],
            trace=trace,
            blocks=blocks if cards else None,
        )

    # -------------------------------------------------------------------------------------------
    # deterministic

    @staticmethod
    def _fatal(draft: Draft, book: FactBook) -> list[Finding]:
        """Problems no paragraph deletion can fix: the frame of the answer itself is wrong."""
        out: list[Finding] = []
        searched = bool(book.products or book.counts)
        if draft.action == "answer" and not searched:
            out.append(
                Finding(None, "answer_without_tool_result", "action answer but no tool result in this turn")
            )
        if draft.action != "answer" and draft.recommendations:
            out.append(Finding(None, "recommendations_without_answer", draft.action))
        seen: set[str] = set()
        for r in draft.recommendations:
            product = book.products.get(r.product)
            if product is None or r.variant not in product.variants:
                out.append(Finding(None, "unknown_recommendation", f"{r.product}/{r.variant}"))
            elif r.product in seen:
                out.append(Finding(None, "duplicate_recommendation", r.product))
            seen.add(r.product)
        for s in draft.segments:
            unknown = [p for p in s.products if p not in book.products]
            if unknown:
                out.append(Finding(None, "unknown_paragraph_product", f"{s.id}:{','.join(unknown)}"))
        return out

    @staticmethod
    def _deterministic(draft: Draft, data: GroundingInput) -> list[Finding]:
        book = data.book
        out: list[Finding] = []
        customer_numbers = set().union(
            *(numbers_in(text) for text in [data.customer_message, *data.earlier_customer_messages])
        )
        prices = {number_key(v.seen) for v in book.values.values() if v.field != "stock_quantity"}
        stocks = {number_key(v.seen) for v in book.values.values() if v.field == "stock_quantity"}
        # Counts a text may state: how many matched (count.eligible) or how many it presents.
        allowed_counts = {str(c) for c in book.counts.values()} | {str(len(draft.recommendations))}
        for s in draft.segments:
            for ref in placeholders(s.text):
                if ref not in book.values and ref not in book.counts:
                    out.append(Finding(s.id, "unknown_placeholder", ref))
                owner = book.owner(ref)
                if s.products and owner is not None and owner not in s.products:
                    # "השני עולה {{c1.v1.price}}": a value of a product the paragraph says it is not about.
                    out.append(Finding(s.id, "value_of_other_product", f"{ref} not in {s.products}"))
            out += _price_attribution(s.id, s.text, book)
            out += [Finding(s.id, "future_promise", p) for p in _promises(s.text)]
            out += _numbers(s.id, s.text, customer_numbers, prices, stocks, allowed_counts, book)

        texts = {s.id: s.text for s in draft.segments}
        for i, c in enumerate(draft.claims, start=1):
            text = texts.get(c.segment)
            if text is None:
                out.append(Finding(None, "claim_unknown_segment", f"cl{i}:{c.segment}"))
                continue
            if c.surface not in text:
                # A declaration defect, not proof the prose is wrong: the audit reads the text itself.
                out.append(Finding(c.segment, "claim_span_missing", f"cl{i}", removable=True))
            refs = [*c.subjects, *c.facts, *c.evidence, *c.operands]
            unknown = [r for r in refs if not book.is_known(r)]
            if unknown:
                out.append(Finding(c.segment, "unknown_ref", f"cl{i}:{','.join(unknown)}"))
                continue
            subjects = {book.owner(r) for r in c.subjects}
            for r in [*c.facts, *c.evidence, *c.operands]:
                if r in book.counts:
                    continue
                if c.kind != "comparative_fact" and book.owner(r) not in subjects:
                    out.append(Finding(c.segment, "wrong_subject", f"cl{i}:{r} not about {sorted(subjects)}"))
            if c.op == "value":
                # The value itself reaches the text only through its placeholder, which finalize checks live;
                # a surface that does not quote the placeholder is a declaration defect, not a wrong value.
                missing = [r for r in c.operands if f"{{{{{r}}}}}" not in c.surface]
                if missing or not c.operands:
                    out.append(Finding(c.segment, "value_not_in_text", f"cl{i}:{','.join(missing)}"))
            if c.op in _COMPARISONS and (
                len(c.operands) != 2 or any(r not in book.values for r in c.operands)
            ):
                out.append(Finding(c.segment, "invalid_comparison", f"cl{i}:{c.op}{c.operands}"))
            if c.scope == "entire_catalog":
                out.append(Finding(c.segment, "global_claim", f"cl{i}: no evidence covers the whole catalog"))
        # Declaration defects and unclassified numbers alone never remove a paragraph: the audit reads the
        # text itself and gets them as signals.
        return [f for f in out if f.code not in _SIGNALS] + [
            Finding(f.segment, f.code, f.detail, "code-signal") for f in out if f.code in _SIGNALS
        ]

    @staticmethod
    def _template(draft: Draft, book: FactBook) -> str | None:
        """The fixed text for a pure conversational turn: its kind matches the action, no tool ran this turn,
        and the draft presents no product and declares no claim. Otherwise None: the draft goes to the
        audit."""
        if draft.conversational == "none":
            return None
        action, text = _TEMPLATES[draft.conversational]
        if draft.action != action or draft.recommendations or draft.claims or book.products or book.counts:
            return None
        return text

    # -------------------------------------------------------------------------------------------- live (.NET)

    async def _live(self, draft: Draft, book: FactBook, mentions: dict[str, set[str]]) -> "_Live | None":
        value_refs: list[str] = []

        def want(ref: str) -> None:
            if ref in book.values and ref not in value_refs:
                value_refs.append(ref)

        for s in draft.segments:
            for ref in placeholders(s.text):
                want(ref)
        for c in draft.claims:
            for ref in c.operands:
                want(ref)
        for r in draft.recommendations:
            want(f"{r.variant}.price")
            want(f"{r.variant}.regularPrice")

        predicates = []
        for i, c in enumerate(draft.claims, start=1):
            if c.op in _COMPARISONS and len(c.operands) == 2 and all(r in book.values for r in c.operands):
                predicates.append({"id": f"cl{i}", "op": c.op, "operands": c.operands})

        sources = {book.products[r.product].search_arguments is not None for r in draft.recommendations}
        arguments = next(
            (
                book.products[r.product].search_arguments
                for r in draft.recommendations
                if book.products[r.product].search_arguments
            ),
            None,
        )
        body = {
            "search": arguments if sources == {True} else None,
            "items": [
                {
                    "ref": r.product,
                    "productId": book.products[r.product].product_id,
                    "variantId": book.products[r.product].variants[r.variant],
                }
                for r in draft.recommendations
            ],
            "values": [
                {
                    "ref": ref,
                    "productId": book.values[ref].product_id,
                    "variantId": book.values[ref].variant_id,
                    "field": book.values[ref].field,
                    "expected": book.values[ref].seen,
                }
                for ref in value_refs
            ],
            "predicates": predicates,
        }
        if not body["items"] and not body["values"]:
            raw: dict[str, Any] = {"items": [], "values": [], "predicates": []}
        else:
            result = await self._finalize(body)
            if result is None:
                return None
            raw = result

        live = _Live(raw=raw)
        for ref, count in book.counts.items():
            live.display[ref] = str(count)
        for v in raw.get("values", []):
            if v["status"] == "unavailable":
                for s in draft.segments:
                    if v["ref"] in placeholders(s.text):
                        live.findings.append(Finding(s.id, "value_unavailable", v["ref"], "finalize"))
            else:
                live.display[v["ref"]] = v["displayValue"]
        for item in raw.get("items", []):
            if item["status"] != "eligible":
                live.dropped.add(item["ref"])
                for s in draft.segments:
                    if item["ref"] in mentions[s.id]:
                        live.findings.append(Finding(s.id, f"item_{item['status']}", item["ref"], "finalize"))
        segment_of = {f"cl{i}": c.segment for i, c in enumerate(draft.claims, start=1)}
        for p in raw.get("predicates", []):
            if p["verdict"] != "verified":
                live.findings.append(
                    Finding(segment_of[p["id"]], f"predicate_{p['verdict']}", p["id"], "finalize")
                )
        return live

    # ------------------------------------------------------------------------------------------------ repair

    @staticmethod
    def _removal_blocker(
        draft: Draft,
        rendered: list[dict[str, str]],
        bad: set[str | None],
        findings: list[Finding],
        recommendations: list[Any],
        mentions: dict[str, set[str]],
        opening_replaceable: bool = False,
    ) -> tuple[str | None, bool]:
        """Why deleting the flagged paragraphs is not safe (None = safe), and whether the opening is to be
        replaced by the store's own (only when that alone makes it safe and `opening_replaceable`).

        P0: whole paragraphs only (spec §17.4). Products are followed by ref, never by name."""
        opening = rendered[0]["id"] if opening_replaceable else None
        replace = opening in bad
        if any(not f.removable for f in findings if f.segment in bad and f.segment != opening):
            return "finding_not_removable", False
        keep = [s for s in rendered if s["id"] not in bad]
        if not [s for s in keep if s["id"] != opening]:
            return "nothing_left", False
        first = rendered[0]["id"]
        if draft.action == "answer" and first in bad and not mentions.get(first) and not replace:
            # The opening states the outcome (found / not found / not verified). A first paragraph about a
            # product is a product paragraph like the others: the rules below check its removal.
            return "opening_removed", False
        order = [s["id"] for s in rendered]
        for i, sid in enumerate(order):
            if sid in bad and i + 1 < len(order) and order[i + 1] not in bad:
                following = rendered[i + 1]["text"]
                if _DEPENDENT_START.match(following):
                    return "dependent_paragraph", False
        kept_products = set().union(*(mentions[s["id"]] for s in keep))
        removed = {p for sid in bad if sid in mentions for p in mentions[sid]} - kept_products
        recommended = {r.product for r in recommendations}
        if draft.action == "answer" and recommended and not recommended & kept_products:
            return "answer_removed", False
        drafted = {s.id: s.text for s in draft.segments}
        if removed & {r.product for r in draft.recommendations}:
            # "מצאתי שתי אפשרויות" would now introduce fewer products than it says. Only paragraphs that are
            # not about a product count the set ("שלושה תאים" in a product paragraph is its own data).
            # Checked on the draft, not the rendered text: {{count.eligible}} stays true after a removal.
            counting = [
                s["id"] for s in keep if not mentions.get(s["id"]) and _QUANTITY.search(drafted[s["id"]])
            ]
            if counting == [opening] and opening is not None:
                replace = True
            elif counting:
                return "count_after_removal", False
        if replace and not any(mentions.get(s["id"]) for s in keep if s["id"] != opening):
            # The store's opening introduces products; with no product paragraph left there is nothing to
            # introduce, and the rejected opening was the answer itself.
            return "opening_removed", False
        return None, replace

    @staticmethod
    def _cards(
        recommendations: list[Any], cards: dict[str, ProductCard], display: dict[str, str], book: FactBook
    ) -> list[ProductCard]:
        """One card per recommended SKU: id, sku, color, size and price all of the variant the text used."""
        out = []
        for r in recommendations:
            card = cards.get(r.product)
            variant = book.variants.get(r.variant)
            price = display.get(f"{r.variant}.price")
            if card is None or variant is None or price is None:
                continue
            regular = display.get(f"{r.variant}.regularPrice")
            out.append(card.model_copy(update=_variant_card(variant, price, regular)))
        return out

    # ---------------------------------------------------------------------------------------------- fallback

    async def fallback(self, data: GroundingInput, trace: dict[str, Any], reason: str) -> GroundedReply:
        """Deterministic server text (spec §18.3 ladder, last step).

        Only live-rechecked structured results of an accepted search with every hard requirement checkable,
        labelled as such; otherwise no products."""
        trace["route"] = "fallback"
        trace["fallbackReason"] = reason
        view = data.search_view
        if _conversational_fallback(trace, reason, view):
            return GroundedReply("fallback", CONVERSATIONAL_FALLBACK_TEXT, [], "fallback", trace)
        if view is None:
            return await self._fallback_without_search(data, trace, reason)
        if view["status"] == "no_matches":
            return GroundedReply("fallback", _no_match_text(view), [], "fallback", trace)
        text_pending = (
            view["status"] == "insufficient_evidence" or not view["coverage"]["textRequirementsChecked"]
        )
        if text_pending and view["products"]:
            # Products met every structured condition, but a free-text requirement could not be checked: say
            # which one, and do not list them as matches (finalize would rightly refuse them as eligible).
            return GroundedReply("fallback", _text_pending_text(view), [], "fallback", trace)
        if not (view["status"] == "success" and view["products"]):
            return GroundedReply("fallback", _quiet_text(reason), [], "fallback", trace)

        top = view["products"][:3]
        variant_refs = {p["ref"]: p["variants"][0]["ref"] for p in top}
        body = {
            "search": data.book.products[top[0]["ref"]].search_arguments,
            "items": [
                {
                    "ref": p["ref"],
                    "productId": data.book.products[p["ref"]].product_id,
                    "variantId": data.book.products[p["ref"]].variants[variant_refs[p["ref"]]],
                }
                for p in top
            ],
            "values": [
                {
                    "ref": f"{variant_refs[p['ref']]}.{name}",
                    "productId": data.book.products[p["ref"]].product_id,
                    "variantId": data.book.products[p["ref"]].variants[variant_refs[p["ref"]]],
                    "field": field,
                    "expected": data.book.values[f"{variant_refs[p['ref']]}.{name}"].seen,
                }
                for p in top
                for name, field in (("price", "effective_price"), ("regularPrice", "regular_price"))
                if f"{variant_refs[p['ref']]}.{name}" in data.book.values
            ],
            "predicates": [],
        }
        result = await self._finalize(body)
        if result is None:
            trace["fallbackFinalize"] = "unavailable"
            return GroundedReply("fallback", TECHNICAL_FALLBACK_TEXT, [], "fallback", trace)
        eligible = {i["ref"] for i in result["items"] if i["status"] == "eligible"}
        display = {v["ref"]: v["displayValue"] for v in result["values"] if v["status"] != "unavailable"}
        # A product shown as a card is not repeated in the text (its card has name, color, size, price).
        lines, cards, shown = [], [], 0
        for p in top:
            variant = data.book.variants.get(variant_refs[p["ref"]])
            price = display.get(f"{variant_refs[p['ref']]}.price")
            card = data.cards.get(p["ref"])
            if p["ref"] not in eligible or not price or variant is None:
                continue
            shown += 1
            if card:
                regular = display.get(f"{variant_refs[p['ref']]}.regularPrice")
                cards.append(card.model_copy(update=_variant_card(variant, price, regular)))
            else:  # no card to show it: the text carries its details
                lines.append(f"• {p['name']}" + _identity(variant) + f" – {price}")
        if not shown:
            return GroundedReply("fallback", FALLBACK_TEXT, [], "fallback", trace)
        text = _fallback_text(view, trace, lines, data.customer_message, shown)
        if lines or not cards:
            return GroundedReply("fallback", text, cards, "fallback", trace)
        # Every product is a card: the opening, then per product its verified details that matter for this
        # request (never the name, color, size or price its card already shows) above its card.
        blocks: list[dict[str, Any]] = [{"kind": "text", "text": text}]
        views = {p["ref"]: p for p in top}
        for card in cards:
            blocks.append({"kind": "product", "productId": card.product_id, "variantId": card.variant_id})
            details = _product_details(views.get(card.ref or "", {}), view, data.attributes)
            if details:
                blocks.append({"kind": "text", "text": details})
        text = "\n\n".join(b["text"] for b in blocks if b["kind"] == "text")
        return GroundedReply("fallback", text, cards, "fallback", trace, blocks=blocks)

    async def _fallback_without_search(
        self, data: GroundingInput, trace: dict[str, Any], reason: str
    ) -> GroundedReply:
        """No search result in this turn. A get_products answer can still show the live details of the
        products the customer asked about; otherwise say honestly whether it was a technical failure or
        a request the
        assistant could not turn into a search (then ask for the missing details instead of an error)."""
        products = [
            p
            for view in data.tool_views
            for p in view.get("items", [])
            if p.get("ref") in data.book.products and p.get("variants")
        ][:3]
        # Which SKUs to show: the first of each product, or, when the asked color/size does not exist
        # (variantScope other_options), up to three of the options the product does come in.
        rows = [
            (p, v["ref"])
            for p in products
            for v in (p["variants"][:3] if p.get("variantScope") == "other_options" else p["variants"][:1])
        ][:3]
        if rows and reason not in ("finalize_unavailable",):
            body = {
                "search": None,
                "items": [],
                "values": [
                    {
                        "ref": f"{vref}.price",
                        "productId": data.book.products[p["ref"]].product_id,
                        "variantId": data.book.products[p["ref"]].variants[vref],
                        "field": "effective_price",
                        "expected": data.book.values[f"{vref}.price"].seen,
                    }
                    for p, vref in rows
                ],
                "predicates": [],
            }
            result = await self._finalize(body)
            if result is not None:
                display = {
                    v["ref"]: v["displayValue"] for v in result["values"] if v["status"] != "unavailable"
                }
                # The first SKU of each product is its card; only the other options (no card of their own)
                # are listed in the text, so nothing appears twice.
                lines, cards, carded = [], [], set()
                for p, vref in rows:
                    variant = data.book.variants.get(vref)
                    price = display.get(f"{vref}.price")
                    if variant is None or price is None:
                        continue
                    if (card := data.cards.get(p["ref"])) and p["ref"] not in carded:
                        carded.add(p["ref"])
                        cards.append(card.model_copy(update=_variant_card(variant, price, None)))
                    else:
                        lines.append(f"• {p['name']}" + _identity(variant) + f" – {price}")
                if cards or lines:
                    bullets = "\n".join(lines)
                    if any(p.get("variantScope") == "other_options" for p in products):
                        if not lines:
                            text = "את מה שביקשת אין בדגם הזה. זה מה שיש לו כרגע."
                        elif cards:
                            text = "את מה שביקשת אין בדגם הזה. יש אותו כרגע כמו בכרטיס, וגם:\n" + bullets
                        else:
                            text = "את מה שביקשת אין בדגם הזה. אלה האפשרויות שיש לו כרגע:\n" + bullets
                    else:
                        opening = "לא הצלחתי לנסח תשובה מלאה, אבל אלה הפרטים העדכניים מהחנות"
                        text = opening + (":\n" + bullets if lines else ".")
                    return GroundedReply("fallback", text, cards, "fallback", trace)
        return GroundedReply("fallback", _quiet_text(reason), [], "fallback", trace)


def _conversational_fallback(trace: dict[str, Any], reason: str, view: dict[str, Any] | None) -> bool:
    """The rejected draft was a conversational answer: a reply, question or refusal (action other than
    "answer"), or an answer that presented no product. Decided by the draft's structure, never by its words.
    Not for technical failures or a request that was not understood (their own texts), and not when the
    search itself has a verified outcome to report (no match, a requirement that could not be checked)."""
    draft = trace.get("draft")
    if draft is None or reason in _TECHNICAL_REASONS or reason in _UNDERSTANDING_REASONS:
        return False
    presents = draft["recommendations"] or any(s.get("products") for s in draft["segments"])
    if draft["action"] == "answer" and presents:
        return False
    return view is None or (view["status"] == "success" and view["coverage"]["textRequirementsChecked"])


def _customer_numbers(data: GroundingInput) -> set[str]:
    return set().union(
        *(numbers_in(text) for text in [data.customer_message, *data.earlier_customer_messages])
    )


def _quotes(items: list[str]) -> str:
    return ", ".join(f"“{q}”" for q in items)


def _musts(view: dict[str, Any]) -> list[str]:
    out: list[str] = []
    for u in view.get("understood") or []:
        if u.get("importance") == "must" and u["quote"] not in out:
            out.append(u["quote"])
    return out


def _quiet_text(reason: str) -> str:
    if reason in _TECHNICAL_REASONS:
        return TECHNICAL_FALLBACK_TEXT
    if reason in _UNDERSTANDING_REASONS:
        return CLARIFY_FALLBACK_TEXT
    return FALLBACK_TEXT


def _no_match_text(view: dict[str, Any]) -> str:
    """Names the conditions that were searched; suggests changing one, never claims alternatives exist."""
    musts = _musts(view)
    if not musts:
        return NO_MATCH_TEXT
    return (
        f"לא מצאתי משהו שמתאים יחד לכל מה שביקשת ({_quotes(musts)}). "
        "אפשר לשנות או לוותר על אחד הפרטים, ואבדוק שוב."
    )


def _text_pending_text(view: dict[str, Any]) -> str:
    pending: list[str] = []
    for p in view["products"]:
        pending += [q for q in p.get("notVerified", []) if q not in pending]
    checked = [q for q in _musts(view) if q not in pending]
    count = view["coverage"]["eligibleProducts"]
    found = "מצאתי מוצר אחד" if count == 1 else f"מצאתי {count} מוצרים"
    opening = f"{found} שמתאימים לשאר מה שביקשת" + (f" ({_quotes(checked)})" if checked else "")
    what = _quotes(pending) if pending else "חלק ממה שביקשת"
    return (
        f"{opening}, אבל לא הצלחתי לאמת מול נתוני החנות את {what}, ולכן לא אציג אותם כהתאמה. "
        "אפשר לנסח את הדרישה הזו אחרת, או לוותר עליה ואציג את האפשרויות."
    )


def _identity(variant: VariantEntry) -> str:
    parts = [x for x in (variant.color, f"מידה {variant.size}" if variant.size else None) if x]
    return f" ({', '.join(parts)})" if parts else ""


def _fallback_text(
    view: dict[str, Any],
    trace: dict[str, Any],
    lines: list[str],
    customer_message: str = "",
    shown: int | None = None,
) -> str:
    """Says what was checked and what was not, each for what it is.

    The listed products passed the live recheck of every hard condition, so they are presented as meeting
    them. What was not checked is named as such: a preference (not a filter), a condition not verified for
    every listed product, a description-based fit, or a number from the message that never reached the
    search. Nothing here calls an unchecked fit verified, and nothing calls a verified match "not a match"."""
    shown = len(lines) if shown is None else shown  # products presented, as cards or as lines
    opening = _found(view, shown)
    notes = _caveats(view, trace, customer_message, shown == 1)
    if not lines:  # every product is shown as a card: the opening introduces them, nothing is repeated
        return " ".join([opening + ".", *notes])
    return " ".join(notes + [opening + ":"]) + "\n" + "\n".join(lines)


def _found(view: dict[str, Any], shown: int) -> str:
    """What was found and by which checked conditions, with no count: the total that matched is a number
    the store states only when asked, and "found by" never says "fits" (a preference or need is not
    verified)."""
    checked = _musts(view)
    by = f" לפי {_quotes(checked)}" if checked else ""
    count = view["coverage"]["eligibleProducts"]
    if count == 1:
        return f"זה המוצר שמצאתי{by}"
    if shown >= count:
        return f"אלה המוצרים שמצאתי{by}"
    if shown == 1:
        return f"הנה אחד המוצרים שמצאתי{by}"
    return f"אלה כמה מהמוצרים שמצאתי{by}"


def _code_opening(view: dict[str, Any], trace: dict[str, Any], customer_message: str, shown: int) -> str:
    """The store's own opening for an answer whose model-written opening was rejected (G8 F3)."""
    return " ".join([_found(view, shown) + ".", *_caveats(view, trace, customer_message, shown == 1)])


def _opening_replaceable(
    draft: Draft, rendered: list[dict[str, str]], mentions: dict[str, set[str]], view: dict[str, Any] | None
) -> bool:
    """The store may write the opening itself only where it can say truthfully what was found: an answer
    over a successful search whose every requirement was checked, with an opening about no product and at
    least one paragraph after it."""
    return (
        draft.action == "answer"
        and len(rendered) > 1
        and not mentions.get(rendered[0]["id"])
        and view is not None
        and view["status"] == "success"
        and bool(view["products"])
        and bool(view["coverage"]["textRequirementsChecked"])
    )


def _caveats(view: dict[str, Any], trace: dict[str, Any], customer_message: str, one: bool) -> list[str]:
    """What was not checked, each for what it is (see _fallback_text)."""
    understood = view.get("understood") or []
    preferences = [u["quote"] for u in understood if u.get("importance") != "must"]
    unverified: list[str] = []
    for p in view["products"]:
        unverified += [q for q in p.get("notVerified", []) if q not in unverified and q not in preferences]
    # A number the customer wrote that no understood condition quotes (e.g. a price limit that was not
    # searched) means part of the request was not checked.
    quoted = numbers_in(" ".join(u["quote"] for u in understood))
    unsearched = sorted(numbers_in(customer_message) - quoted)
    need_flagged = any("need" in (f.get("code") or "") for f in trace.get("findings", []))
    notes = []
    if unsearched:
        fit = "הוא לא מתאים" if one else "הם לא מתאימים"
        asked = ", ".join(unsearched)
        notes.append(f"שימו לב: חלק ממה שביקשת ({asked}) לא נבדק בחיפוש, ולכן ייתכן ש{fit} לו.")
    if preferences:
        notes.append(f"את {_quotes(preferences)} לקחתי כהעדפה ולא כדרישה, ולכן לא כולם בהכרח עונים עליה.")
    if unverified:
        notes.append(f"את {_quotes(unverified)} לא אימתתי {'לגביו' if one else 'לגבי כל אחד מהם'}.")
    if not preferences and (view.get("semanticQuery") or need_flagged):
        notes.append("ההתאמה למה שתיארת מבוססת על תיאור המוצרים.")
    return notes


_SENTENCE_END = re.compile(r"(?<=[.!?])\s+")
# G8 F8: "אחפש עכשיו גם כפפות": the reply ends the turn, so a first-person action stated as happening
# is a promise nothing keeps. An offer (a question, "אם תרצו ...") is not.
_PROMISE = re.compile(r"(?<![א-ת])ו?(אחפש|אבדוק|אמצא|אציג|אראה|אשלח|אעדכן|אחזור)(?![א-ת])")
_OFFER = re.compile(r"\?|(?<![א-ת])(אם|רוצה|רוצים|תרצו|תרצה|תרצי|אפשר|אשמח)(?![א-ת])")


def _promises(text: str) -> list[str]:
    return [x for x in _SENTENCE_END.split(text.strip()) if _PROMISE.search(x) and not _OFFER.search(x)]


_MORE = r"(?<![א-ת])ו?עוד\s+(?:בערך\s+|כ-|כ־|כ)?"
_TOTAL_REF = r"\{\{\s*count\.eligible\s*\}\}"


def _extra_count(sentence: str, total: int | None) -> bool:
    """ "עוד {{count.eligible}}" / "{{count.eligible}} דגמים נוספים": the total that matched (the shown
    products included) said as the number of further products. Also with the total typed as digits."""
    target = _TOTAL_REF + (rf"|(?<![\d.,]){total}(?![\d.,])" if total else "")
    return bool(
        re.search(rf"{_MORE}(?:{target})", sentence)
        or re.search(rf"(?:{target})\s+(?:[א-ת]+\s+)?(?:נוספים|נוספות)(?![א-ת])", sentence)
    )


def _strip_extra_counts(draft: Draft, book: FactBook) -> tuple[Draft, list[dict[str, str]]]:
    """G8 F2: a sentence that presents the total as the remainder is false by construction (the counts come
    from the server). In a paragraph about no product it is removed and the rest of the paragraph kept (a
    paragraph left empty goes with its claims); a product's paragraph is left whole for the audit."""
    if not draft.recommendations:
        return draft, []
    total = book.counts.get("count.eligible")
    removed: list[dict[str, str]] = []
    segments, dropped = [], set()
    for s in draft.segments:
        sentences = _SENTENCE_END.split(s.text.strip())
        kept = [x for x in sentences if not _extra_count(x, total)]
        if s.products or len(kept) == len(sentences):
            segments.append(s)
            continue
        removed += [{"segment": s.id, "text": x} for x in sentences if x not in kept]
        if kept:
            segments.append(s.model_copy(update={"text": " ".join(kept)}))
        else:
            dropped.add(s.id)
    if not removed or not segments:
        return draft, []
    texts = {s.id: s.text for s in segments}
    claims = [c for c in draft.claims if c.segment not in dropped and c.surface in texts.get(c.segment, "")]
    return draft.model_copy(update={"segments": segments, "claims": claims}), removed


def _product_details(product: dict[str, Any], view: dict[str, Any], attributes: dict[str, Any]) -> str | None:
    """A fallback product's catalog details that bear on this request (an attribute the customer gave as
    a preference or as a range, so its value differs between products), in Hebrew from the store's own
    labels. Never the name, color, size or price: the card shows them."""
    fields = [
        u["field"]
        for u in view.get("understood") or []
        if u.get("importance") != "must" or u.get("operator") != "eq"
    ]
    parts: list[str] = []
    values = product.get("attributes") or {}
    for key in dict.fromkeys(fields):
        label = attributes.get(key)
        if label is None or values.get(key) in (None, "", []):
            continue
        value = values[key]
        items = value if isinstance(value, list) else [value]
        shown = [
            ("כן" if v else "לא") if isinstance(v, bool) else label.values.get(str(v), str(v)) for v in items
        ]
        parts.append(f"{label.label}: {', '.join(shown)}")
    return " · ".join(parts) if parts else None


def _mentions(draft: Draft, book: FactBook) -> dict[str, set[str]]:
    """Products each paragraph talks about, by ref only: declared refs plus the owners of its placeholders."""
    out: dict[str, set[str]] = {}
    for s in draft.segments:
        refs = {p for p in s.products if p in book.products}
        refs |= {o for o in (book.owner(r) for r in placeholders(s.text)) if o is not None}
        out[s.id] = refs
    return out


def _fold(text: str) -> str:
    return text.translate(_FINALS)


def _numbers(
    segment: str,
    text: str,
    customer_numbers: set[str],
    prices: set[str],
    stocks: set[str],
    allowed_counts: set[str],
    book: FactBook,
) -> list["Finding"]:
    """Store numbers typed outside a placeholder (G5-F6). Blocking only where the number is recognisably
    commercial: next to a currency sign, a stock phrase, a product count, a discount, or equal to a price the
    model saw. Any other unexplained digit is a signal for the audit — numbers are never banned wholesale."""
    out: list[Finding] = []
    bare = re.sub(r"\{\{[^{}]*\}\}", " ", text)
    markers = {m.end() - 3 for m in _LIST_MARKER.finditer(bare)}  # last digit of "1. " / "2) "
    for m in NUMBER.finditer(bare):
        number, key = m.group(), number_key(m.group())
        if m.end() - 1 in markers:
            continue
        if bare[m.end() : m.end() + 1] == "/" or bare[max(0, m.start() - 1) : m.start()] == "/":
            continue  # a fraction such as "שרוולים 3/4" is a measure, never a price or stock
        window = bare[max(0, m.start() - 4) : m.end() + 6]
        before = bare[max(0, m.start() - 30) : m.start()]
        if _MEASURE_AFTER.match(bare[m.end() :]) and not _CURRENCY.search(bare[m.end() : m.end() + 8]):
            # "490 גרם", "23 ליטר": product data when the model saw it, otherwise a signal for the audit.
            if key not in book.data_numbers and key not in customer_numbers:
                out.append(Finding(segment, "raw_number", number))
            continue
        if _CURRENCY.search(window) or (_PRICE_WORDS.search(before) and key not in book.data_numbers):
            # The customer's own budget may be repeated ("עד 300 ₪"); the same number as a product's price
            # ("עולה 300 ₪") may not: prices come only from placeholders.
            if not (key in customer_numbers and _BUDGET_WORDS.search(before)):
                out.append(Finding(segment, "raw_price", number))
            continue
        if key in customer_numbers:
            continue
        typed_price = "." in number or "," in number or len(key) >= 3
        if key in prices and key not in book.data_numbers and typed_price:
            out.append(Finding(segment, "raw_commercial_number", number))
        elif key in book.data_numbers:
            continue
        elif key in stocks and re.search(r"יחיד|זוג|במלאי|פריט", bare[m.start() : m.end() + 12]):
            out.append(Finding(segment, "raw_stock", number))
        else:
            out.append(Finding(segment, "raw_number", number))
    for m in _DIGIT_COUNT.finditer(bare):
        if m.group(1) not in allowed_counts:
            out.append(Finding(segment, "raw_count", m.group()))
    for m in _WORD_COUNT.finditer(bare):
        if str(_WORD_NUMBERS[m.group(1)]) not in allowed_counts:
            out.append(Finding(segment, "raw_count", m.group()))
    for m in _DISCOUNT.finditer(bare):
        nearby = bare[max(0, m.start() - 20) : m.end() + 20]
        if _DISCOUNT_WORD.search(nearby) and number_key(m.group(1)) not in customer_numbers:
            out.append(Finding(segment, "raw_discount", m.group()))
    # "נשארו {{count.eligible}} דגמים" / "נשארו רק שני דגמים" after a refine count matches, not stock
    # (the count itself is checked above as raw_count); any other stock word needs a stock placeholder.
    counted = re.sub(r"(?<![א-ת])(נשארו|נותרו)\s+(רק\s+)?\{\{count\.[a-z_]+\}\}", " ", text)
    results = rf"(?<![א-ת])(נשארו|נותרו)\s+(רק\s+)?(\d+|{_WORD_ALTERNATION})\s+(?={_COUNT_NOUN})"
    counted = re.sub(results, " ", counted)
    stock = _STOCK_CLAIM.search(re.sub(r"\{\{[^{}]*\}\}", " ", counted))
    if stock and not any(r.endswith(".stock") for r in placeholders(text)):
        out.append(Finding(segment, "raw_stock", stock.group()))
    return out


def _interleave(
    keep: list[dict[str, str]], mentions: dict[str, set[str]], cards: list[ProductCard]
) -> tuple[list[ProductCard], list[dict[str, Any]]]:
    """Each card right before the first kept paragraph that talks about its product (by ref, never by
    name), and the cards reordered the same way, so "the second one" is the second card the customer sees.
    Text blocks are the published paragraphs unchanged."""
    placed: list[ProductCard] = []
    blocks: list[dict[str, Any]] = []
    for segment in keep:
        talked = mentions.get(segment["id"], set())
        for card in cards:
            if card not in placed and card.ref and card.ref.split(".")[0] in talked:
                placed.append(card)
                blocks.append({"kind": "product", "productId": card.product_id, "variantId": card.variant_id})
        blocks.append({"kind": "text", "text": segment["text"]})
    for card in cards:  # no paragraph names it (not expected: cards follow the text); shown last
        if card not in placed:
            placed.append(card)
            blocks.append({"kind": "product", "productId": card.product_id, "variantId": card.variant_id})
    return placed, blocks


def _names_color(color: str, folded_text: str) -> bool:
    """The text names this color in any inflection ("לבן" also as "לבנה", "כחול כהה" as "כחולה כהה")."""
    words = [_fold(w) for w in color.split() if w]
    return all(
        re.search(rf"(?<![א-ת])[ובהלמשכ]{{0,2}}{re.escape(w[:4] if len(w) > 4 else w)}", folded_text)
        for w in words
    )


def _price_attribution(segment: str, text: str, book: FactBook) -> list["Finding"]:
    """A price of a product whose shown SKUs cost differently must say which color (or size) it is for."""
    out = []
    folded = _fold(text)
    for ref in placeholders(text):
        variant_ref, _, name = ref.rpartition(".")
        me = book.variants.get(variant_ref)
        if name not in ("price", "regularPrice") or me is None:
            continue
        price = book.values.get(f"{variant_ref}.price")
        others = [
            v
            for v in book.variants_of(me.product_ref)
            if (o := book.values.get(f"{v.ref}.price")) is not None
            and price is not None
            and number_key(o.seen) != number_key(price.seen)
        ]
        if not others:
            continue
        need_color = any(o.color != me.color for o in others) and me.color
        need_size = any(o.color == me.color and o.size != me.size for o in others) and me.size
        missing = []
        if need_color and not _names_color(me.color, folded):
            missing.append(f"color:{me.color}")
        if need_size and not re.search(rf"(?<![\w.]){re.escape(me.size)}(?![\w.])", text):
            missing.append(f"size:{me.size}")
        if missing:
            out.append(Finding(segment, "price_variant_unclear", f"{ref} {','.join(missing)}"))
    return out


def _variant_card(variant: VariantEntry, price: str, regular: str | None) -> dict[str, Any]:
    return {
        "variant_id": variant.variant_id,
        "sku": variant.sku,
        "color_name": variant.color,
        "size_label": variant.size,
        "effective_price": price.removesuffix(" ₪"),
        "regular_price": regular.removesuffix(" ₪") if regular else None,
    }


def _live_signature(live: "_Live") -> tuple[Any, ...]:
    return (
        sorted(live.display.items()),
        sorted(live.dropped),
        sorted((f.segment or "", f.code) for f in live.findings),
    )


@dataclass
class _Live:
    raw: dict[str, Any]
    display: dict[str, str] = field(default_factory=dict)
    findings: list[Finding] = field(default_factory=list)
    dropped: set[str] = field(default_factory=set)


_PRICE_REF = r"\{\{\s*[^{}\s]+\.(?:price|regularPrice)\s*\}\}"
_CURRENCY_AFTER = re.compile(rf"({_PRICE_REF})\s*(?:ש\"ח|ש״ח|₪|שקלים|שקל)")
_CURRENCY_BEFORE = re.compile(rf"(?:₪)\s*({_PRICE_REF})")


def _drop_duplicate_currency(draft: Draft) -> tuple[Draft, int]:
    """A price placeholder renders with ₪; a currency word next to it would be shown twice.

    Removing it changes no proposition (deterministic normalization, recorded in the trace)."""
    count = 0
    segments = []
    for seg in draft.segments:
        text, n1 = _CURRENCY_AFTER.subn(r"\1", seg.text)
        text, n2 = _CURRENCY_BEFORE.subn(r"\1", text)
        count += n1 + n2
        segments.append(seg.model_copy(update={"text": text}))
    if not count:
        return draft, 0
    claims = [
        c.model_copy(update={"surface": _CURRENCY_BEFORE.sub(r"\1", _CURRENCY_AFTER.sub(r"\1", c.surface))})
        for c in draft.claims
    ]
    return draft.model_copy(update={"segments": segments, "claims": claims}), count


def re_mark_unknown(text: str, display: dict[str, str]) -> str:
    """Known placeholders rendered, unknown ones replaced by a neutral mark.

    The paragraph is never published."""
    return re.sub(r"\{\{\s*([^{}\s]+)\s*\}\}", lambda m: display.get(m.group(1), "[?]"), text)


def _elapsed(started: float) -> float:
    return round((time.perf_counter() - started) * 1000, 1)
