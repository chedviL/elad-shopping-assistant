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
from collections.abc import Awaitable, Callable
from dataclasses import dataclass, field
from typing import Any

from app.chat.audit import AuditReport, audit_message, parse_audit
from app.chat.draft import Draft, parse_draft, placeholders, render
from app.chat.facts import NUMBER, FactBook, VariantEntry, number_key, numbers_in
from app.chat.schemas import ProductCard

FALLBACK_TEXT = "מצטער, לא הצלחתי להשלים את הבקשה הפעם. אפשר לנסח אותה מחדש או לנסות שוב בעוד רגע."
NO_MATCH_TEXT = "לא מצאתי מוצרים שעומדים בכל התנאים שזוהו. אפשר לשנות או להסיר אחד התנאים, ואחפש שוב."

_COMPARISONS = {"eq", "neq", "lt", "lte", "gt", "gte"}
_CURRENCY = re.compile(r"(₪|ש\"ח|ש״ח|שקל)")
_LIST_MARKER = re.compile(r"(?m)^\s*\d{1,2}[.)]\s")
# A stock statement must come from a {{...stock}} placeholder; these words state stock without one.
_STOCK_CLAIM = re.compile(r"(נשאר|נשארו|נשארה|נותר|נותרו|נותרה|אחרונ|מלאי מוגבל|להיגמר|עומד להיגמר)")
# Words that say how many products the text presents (wrong once a product's paragraph is deleted).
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
# Store-fact signals in a reply written without any tool result (spec §17.4 route: such text is audited).
_CATALOG_SIGNAL = re.compile(
    r"\d|₪|במלאי|אין לנו|יש לנו|מוכרים|קיים|קיימות|קיימים|מגיע|מגיעות|מחיר|זמין|זמינות"
)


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


class Grounder:
    def __init__(self, audit: AuditCall, finalize: FinalizeCall) -> None:
        self._audit = audit
        self._finalize = finalize

    async def ground(self, data: GroundingInput) -> GroundedReply:
        trace: dict[str, Any] = {"route": None, "findings": [], "removedSegments": [], "audit": None}
        draft, problem = parse_draft(data.raw_draft)
        if draft is None:
            return await self.fallback(data, trace, f"invalid_draft:{problem}")
        if draft.dropped_claims:
            trace["droppedClaims"] = draft.dropped_claims
        draft, normalized = _drop_duplicate_currency(draft)
        if normalized:
            trace["normalized"] = normalized
        trace["draft"] = draft.model_dump()

        fatal = self._fatal(draft, data.book)
        if fatal:
            trace["findings"] = [f.as_dict() for f in fatal]
            return await self.fallback(data, trace, fatal[0].code)

        mentions = _mentions(draft, data.book)
        findings = self._deterministic(draft, data)
        live = await self._live(draft, data.book, mentions)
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

        needs_audit = self._needs_audit(draft, data.book)
        report: AuditReport | None = None
        if needs_audit:
            raw = await self._audit(
                audit_message(
                    customer_message=data.customer_message,
                    earlier_customer_messages=data.earlier_customer_messages,
                    conversation=data.conversation,
                    tool_views=data.tool_views,
                    segments=rendered,
                    recommendations=[data.book.products[r.product].name for r in draft.recommendations],
                    deterministic_findings=[f.as_dict() for f in findings],
                )
            )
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
        if bad:
            reason = self._removal_blocker(draft, rendered, bad, blocking, recommendations, mentions)
            if reason:
                return await self.fallback(data, trace, reason)
            trace["removedSegments"] = sorted(bad)
        # Cards follow the text by ref: a product no kept paragraph talks about is not shown either.
        kept_products = set().union(*(mentions[s["id"]] for s in keep))
        unreferenced = [r.product for r in recommendations if r.product not in kept_products]
        if unreferenced:
            trace["cardsWithoutText"] = unreferenced
        recommendations = [r for r in recommendations if r.product in kept_products]

        if needs_audit:
            # The audit took seconds: the commercial values are checked once more right before publishing.
            again = await self._live(draft, data.book, mentions)
            if again is None:
                return await self.fallback(data, trace, "finalize_unavailable")
            trace["finalizeAfterAudit"] = _live_signature(again) == _live_signature(live)
            if not trace["finalizeAfterAudit"]:
                return await self.fallback(data, trace, "changed_during_verification")

        trace["route"] = "repaired" if bad else ("verified" if needs_audit else "not_required")
        cards = self._cards(recommendations, data.cards, live.display, data.book)
        return GroundedReply(
            action=draft.action,
            text="\n\n".join(s["text"] for s in keep),
            cards=cards,
            verification=trace["route"],
            trace=trace,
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
        commercial = {number_key(v.seen) for v in book.values.values()}  # prices and stock the model saw
        for s in draft.segments:
            for ref in placeholders(s.text):
                if ref not in book.values and ref not in book.counts:
                    out.append(Finding(s.id, "unknown_placeholder", ref))
            out += _price_attribution(s.id, s.text, book)
            bare = re.sub(r"\{\{[^{}]*\}\}", " ", s.text)
            markers = {m.end() - 3 for m in _LIST_MARKER.finditer(bare)}  # last digit of "1. " / "2) "
            # Every digit outside a placeholder is either the customer's own number or product data the model
            # was shown (a size, an attribute, a number in a name or description). Anything else may be a
            # typed price, stock or count, which only a placeholder may state.
            for m in NUMBER.finditer(bare):
                key = number_key(m.group())
                if key in customer_numbers or m.end() - 1 in markers:
                    continue
                if bare[m.end() : m.end() + 1] == "/" or bare[max(0, m.start() - 1) : m.start()] == "/":
                    continue  # a fraction such as "שרוולים 3/4" is a measure, never a price or stock
                window = bare[max(0, m.start() - 4) : m.end() + 6]
                if _CURRENCY.search(window):
                    out.append(Finding(s.id, "raw_price", m.group()))
                elif key in book.data_numbers:
                    continue
                elif key in commercial:
                    out.append(Finding(s.id, "raw_commercial_number", m.group()))
                else:
                    out.append(Finding(s.id, "raw_number", m.group()))
            stock = _STOCK_CLAIM.search(bare)
            if stock and not any(r.endswith(".stock") for r in placeholders(s.text)):
                out.append(Finding(s.id, "raw_stock", stock.group()))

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
                missing = [r for r in c.operands if f"{{{{{r}}}}}" not in c.surface]
                if missing or not c.operands:
                    out.append(Finding(c.segment, "value_not_in_text", f"cl{i}:{','.join(missing)}"))
            if c.op in _COMPARISONS and (
                len(c.operands) != 2 or any(r not in book.values for r in c.operands)
            ):
                out.append(Finding(c.segment, "invalid_comparison", f"cl{i}:{c.op}{c.operands}"))
            if c.scope == "entire_catalog":
                out.append(Finding(c.segment, "global_claim", f"cl{i}: no evidence covers the whole catalog"))
        # Claim-span defects alone never remove a paragraph; they are signals for the audit.
        return [f for f in out if f.code != "claim_span_missing"] + [
            Finding(f.segment, f.code, f.detail, "code-signal") for f in out if f.code == "claim_span_missing"
        ]

    @staticmethod
    def _needs_audit(draft: Draft, book: FactBook) -> bool:
        if draft.action == "answer" or draft.claims or book.products:
            return True
        return any(_CATALOG_SIGNAL.search(s.text) for s in draft.segments)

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
    ) -> str | None:
        """Why deleting the flagged paragraphs is not safe (None = safe).

        P0: whole paragraphs only (spec §17.4). Products are followed by ref, never by name."""
        if any(not f.removable for f in findings if f.segment in bad):
            return "finding_not_removable"
        keep = [s for s in rendered if s["id"] not in bad]
        if not keep:
            return "nothing_left"
        if draft.action == "answer" and rendered[0]["id"] in bad:
            return "opening_removed"  # the opening states the outcome (found / not found / not verified)
        order = [s["id"] for s in rendered]
        for i, sid in enumerate(order):
            if sid in bad and i + 1 < len(order) and order[i + 1] not in bad:
                following = rendered[i + 1]["text"]
                if _DEPENDENT_START.match(following):
                    return "dependent_paragraph"
        kept_products = set().union(*(mentions[s["id"]] for s in keep))
        removed = {p for sid in bad if sid in mentions for p in mentions[sid]} - kept_products
        recommended = {r.product for r in recommendations}
        if draft.action == "answer" and recommended and not recommended & kept_products:
            return "answer_removed"
        if removed & {r.product for r in draft.recommendations} and any(
            _QUANTITY.search(s["text"]) for s in keep
        ):
            # "מצאתי שתי אפשרויות" would now introduce fewer products than it says.
            return "count_after_removal"
        return None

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
        if view and view["status"] == "no_matches":
            return GroundedReply("fallback", NO_MATCH_TEXT, [], "fallback", trace)
        if not (
            view
            and view["status"] == "success"
            and view["coverage"]["textRequirementsChecked"]
            and view["products"]
        ):
            return GroundedReply("fallback", FALLBACK_TEXT, [], "fallback", trace)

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
            return GroundedReply("fallback", FALLBACK_TEXT, [], "fallback", trace)
        eligible = {i["ref"] for i in result["items"] if i["status"] == "eligible"}
        display = {v["ref"]: v["displayValue"] for v in result["values"] if v["status"] != "unavailable"}
        lines, cards = [], []
        for p in top:
            variant = data.book.variants.get(variant_refs[p["ref"]])
            price = display.get(f"{variant_refs[p['ref']]}.price")
            card = data.cards.get(p["ref"])
            if p["ref"] not in eligible or not price or variant is None:
                continue
            identity = ", ".join(
                x for x in (variant.color, f"מידה {variant.size}" if variant.size else None) if x
            )
            lines.append(f"• {p['name']}" + (f" ({identity})" if identity else "") + f" – {price}")
            if card:
                regular = display.get(f"{variant_refs[p['ref']]}.regularPrice")
                cards.append(card.model_copy(update=_variant_card(variant, price, regular)))
        if not lines:
            return GroundedReply("fallback", FALLBACK_TEXT, [], "fallback", trace)
        return GroundedReply("fallback", _fallback_text(view, trace, lines), cards, "fallback", trace)


def _fallback_text(view: dict[str, Any], trace: dict[str, Any], lines: list[str]) -> str:
    """Says what was checked and what was not: a structured match is never presented as a fit to the need."""
    understood = view.get("understood") or []
    checked = [u["quote"] for u in understood if u.get("importance") == "must"]
    unchecked = [u["quote"] for u in understood if u.get("importance") != "must"]
    for p in view["products"]:
        unchecked += [q for q in p.get("notVerified", []) if q not in unchecked]
    need_flagged = any("need" in (f.get("code") or "") for f in trace.get("findings", []))
    count = view["coverage"]["eligibleProducts"]
    opening = (
        "מצאתי מוצר אחד שעומד בתנאים שזיהיתי"
        if count == 1
        else f"מצאתי {count} מוצרים שעומדים בתנאים שזיהיתי"
    )
    opening += f" ({', '.join(f'“{q}”' for q in checked)})." if checked else "."
    caveat = ""
    if unchecked:
        caveat = f"לא הצלחתי לאמת שהם מתאימים גם ל{', '.join(f'“{q}”' for q in unchecked)}"
    elif view.get("semanticQuery") or need_flagged:
        caveat = "לא הצלחתי לאמת שהם מתאימים לכל מה שתיארת"
    if caveat:
        caveat += ", ולכן אלה לא המלצות. כדאי לבדוק את הפרטים לפני שבוחרים:"
    else:
        caveat = "הנה כמה מהם:"
    return f"{opening} {caveat}\n" + "\n".join(lines)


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
        if need_color and _fold(me.color) not in folded:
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
