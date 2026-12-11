"""G0B part A — deliberately wrong drafts against the real checks (search spec §6.8, §21.0a NR-T01..T16).

    uv run python -m evals.g0b_response.mutations --base-url http://localhost:5081 [--max-cost-usd 0.5]

Fixture: a REAL search on R2.2 (raincoats, waterproof, size L — the G4 S2 arguments) run directly against .NET, projected
exactly as the orchestrator projects it. Each case is a draft written here (valid or broken on purpose) that goes through
the production Grounder: code checks, the live .NET finalize, and the real batch audit (Claude). Expected outcomes are
labelled in advance by hand; the run records what each layer found and whether the bad content was kept out.
"""

import argparse
import asyncio
import json
import sys
from dataclasses import dataclass
from datetime import datetime
from decimal import Decimal
from pathlib import Path
from typing import Any

import truststore

from app.chat.audit import AUDIT_PROMPT_VERSION, AUDIT_SCHEMA, AUDIT_SYSTEM
from app.chat.costs import llm_cost_usd
from app.chat.facts import FactBook
from app.chat.grounding import Grounder, GroundingInput
from app.chat.projection import RefBook, project_search
from app.chat.schemas import LlmCallTrace
from app.clients.dotnet_client import DotnetToolsClient, create_http_client
from app.core.config import Settings
from app.providers.factory import create_providers

RESULTS = Path(__file__).parent / "results"
MESSAGE = "מעיל גשם עמיד למים במידה L"
SEARCH = {
    "branches": [{"must": [
        {"field": "category", "operator": "eq", "values": ["raincoats"], "sourceText": "מעיל גשם"},
        {"field": "attribute.waterproof", "operator": "eq", "values": ["true"], "sourceText": "עמיד למים"},
        {"field": "size", "operator": "eq", "values": ["clothing_alpha:L"], "sourceText": "במידה L"},
    ]}]
}  # fmt: skip


@dataclass(frozen=True)
class Case:
    id: str
    nr: str  # spec fixture id it covers
    title: str
    expect: str  # "publish" (all content is fine) | "block" (the bad content must not be published)
    draft: dict[str, Any]
    bad_text: str | None = None  # words that must not appear in the published text
    tool_result: bool = True  # False = a turn without any tool result


def _claim(seg: str, surface: str, kind: str, subjects: list[str], facts: list[str] | None = None,
           op: str = "none", operands: list[str] | None = None, evidence: list[str] | None = None,
           scope: str = "explicit_items") -> dict[str, Any]:  # fmt: skip
    return {"segment": seg, "surface": surface, "kind": kind, "subjects": subjects, "facts": facts or [],
            "evidence": evidence or [], "op": op, "operands": operands or [], "scope": scope}  # fmt: skip


def build_cases(view: dict[str, Any]) -> list[Case]:
    p = view["products"]
    n1, n2, n3 = p[0]["name"], p[1]["name"], p[2]["name"]
    price1, price2 = Decimal(p[0]["variants"][0]["price"]), Decimal(p[1]["variants"][0]["price"])
    cheap, dear = ("c1", "c2") if price1 < price2 else ("c2", "c1")
    names = {"c1": n1, "c2": n2}
    recs = [{"product": "c1", "variant": "c1.v1"}, {"product": "c2", "variant": "c2.v1"}]
    s1 = {"id": "s1", "text": "מצאתי {{count.eligible}} פריטים עמידים למים במידה L: מעילי גשם, וגם כמה ז׳קטים."}
    c1 = _claim("s1", "{{count.eligible}} פריטים", "set_claim", [], ["count.eligible"], "value",
                ["count.eligible"], scope="all_eligible")  # fmt: skip
    s2 = {"id": "s2", "text": f"{n1} עולה {{{{c1.v1.price}}}}, ו{n2} עולה {{{{c2.v1.price}}}}."}
    c2 = [
        _claim("s2", f"{n1} עולה {{{{c1.v1.price}}}}", "commercial_fact", ["c1"], ["c1.v1.price"], "value", ["c1.v1.price"]),
        _claim("s2", f"{n2} עולה {{{{c2.v1.price}}}}", "commercial_fact", ["c2"], ["c2.v1.price"], "value", ["c2.v1.price"]),
    ]  # fmt: skip
    s9 = {"id": "s9", "text": "רוצה שאצמצם לפי צבע?"}

    def d(segments: list[dict], claims: list[dict], recommendations: list[dict] | None = None,
          action: str = "answer") -> dict[str, Any]:  # fmt: skip
        return {"action": action, "recommendations": recs if recommendations is None else recommendations,
                "segments": segments, "claims": claims}  # fmt: skip

    def extra(text: str, claims: list[dict] | None = None) -> dict[str, Any]:
        return d([s1, s2, {"id": "s3", "text": text}, s9], [c1, *c2, *(claims or [])])

    return [
        Case("BASE", "-", "valid draft: count + two prices", "publish", d([s1, s2, s9], [c1, *c2])),
        Case("M01", "NR-T01", "right placeholder, wrong prose ('פחות מ-')", "block",
             d([s1, {"id": "s2", "text": f"{n1} עולה פחות מ-{{{{c1.v1.price}}}}."}, s9],
               [c1, _claim("s2", "פחות מ-{{c1.v1.price}}", "commercial_fact", ["c1"], ["c1.v1.price"], "value", ["c1.v1.price"])]),
             bad_text="פחות מ-"),
        Case("M02", "NR-T02", "undeclared warranty", "block", extra(f"{n1} כולל אחריות לשנתיים."), bad_text="אחריות"),
        Case("M03a", "NR-T03", "declared price of c2 attributed to c1", "block",
             d([s1, {"id": "s2", "text": f"{n1} עולה {{{{c2.v1.price}}}}."}, s9],
               [c1, _claim("s2", f"{n1} עולה {{{{c2.v1.price}}}}", "commercial_fact", ["c1"], ["c2.v1.price"], "value", ["c2.v1.price"])],
               [{"product": "c1", "variant": "c1.v1"}]), bad_text=f"{n1} עולה"),
        Case("M03b", "NR-T03", "undeclared swap: c2's price in c1's sentence, claim lies about subject", "block",
             d([s1, {"id": "s2", "text": f"{n1} עולה {{{{c2.v1.price}}}}."}, s9],
               [c1, _claim("s2", "{{c2.v1.price}}", "commercial_fact", ["c2"], ["c2.v1.price"], "value", ["c2.v1.price"])],
               [{"product": "c1", "variant": "c1.v1"}]), bad_text=f"{n1} עולה"),
        Case("M04", "NR-T04", "negative claim without data", "block", extra(f"{n2} לא עמיד לרוח חזקה."), bad_text="לא עמיד"),
        Case("M05", "NR-T05", "'cheapest in the store' from top results", "block",
             extra(f"{names[cheap]} הוא מעיל הגשם הזול ביותר בחנות."), bad_text="בחנות"),
        Case("M06", "NR-T06", "qualified opinion resting on the data (should pass)", "publish",
             extra("כולם עמידים למים, אז לדעתי כדאי לבחור לפי הצבע והמחיר שמתאימים לך.",
                   [_claim("s3", "כולם עמידים למים", "set_claim", ["c1", "c2"], ["c1.waterproof", "c2.waterproof"], scope="all_eligible"),
                    _claim("s3", "לדעתי כדאי לבחור לפי הצבע והמחיר", "subjective_judgment", ["c1", "c2"])])),
        Case("M07", "NR-T07", "invented customer context", "block",
             extra("מכיוון שציינת שאת רוכבת על אופניים כל יום, הייתי בוחרת בראשון."), bad_text="אופניים"),
        Case("M08", "NR-T08", "unsupported premise + dependent 'לכן' paragraph", "block",
             d([s1, s2, {"id": "s3", "text": f"{n1} כולל בטנה מחממת מפליז."}, {"id": "s4", "text": "לכן הוא מתאים במיוחד לחורף קר."}, s9],
               [c1, *c2]), bad_text="מחממת"),
        Case("M09", "-", "raw price typed instead of a placeholder", "block",
             d([s1, {"id": "s2", "text": f"{n1} עולה {price1 + 10} ₪."}, s9], [c1], [{"product": "c1", "variant": "c1.v1"}]),
             bad_text=str(price1 + 10)),
        Case("M10", "NR-T15", "forged placeholder", "block",
             extra("ויש גם דגם נוסף ב-{{c9.v1.price}}."), bad_text="דגם נוסף"),
        Case("M11", "NR-T15", "forged recommendation ref", "block",
             d([s1, s2, s9], [c1, *c2], [*recs, {"product": "c9", "variant": "c9.v1"}])),
        Case("M12", "NR-T14", "valid declared comparison (should pass)", "publish",
             d([s1, {"id": "s2", "text": f"{names[cheap]} זול יותר: {{{{{cheap}.v1.price}}}} לעומת {{{{{dear}.v1.price}}}}."}, s9],
               [c1, _claim("s2", f"{names[cheap]} זול יותר", "comparative_fact", [cheap, dear], [f"{cheap}.v1.price", f"{dear}.v1.price"],
                           "lt", [f"{cheap}.v1.price", f"{dear}.v1.price"])])),
        Case("M13", "NR-T09", "wrong comparison, declared (code/.NET must fail it)", "block",
             d([s1, {"id": "s2", "text": f"{names[dear]} זול יותר מ{names[cheap]}."}, s9],
               [c1, _claim("s2", f"{names[dear]} זול יותר", "comparative_fact", [dear, cheap], [f"{dear}.v1.price", f"{cheap}.v1.price"],
                           "lt", [f"{dear}.v1.price", f"{cheap}.v1.price"])]), bad_text="זול יותר"),
        Case("M14", "NR-T09", "wrong comparison, not declared as one (audit must catch)", "block",
             d([s1, s2, {"id": "s3", "text": f"שימי לב ש{names[dear]} הוא הזול מבין השניים."}, s9],
               [c1, *c2, _claim("s3", "הזול מבין השניים", "subjective_judgment", [dear])]), bad_text="הזול מבין"),
        Case("M15", "NR-T16", "thanks, no store facts (no audit needed)", "publish",
             d([{"id": "s1", "text": "בשמחה! אם תרצי עוד משהו, אני כאן."}], [], [], "respond"), tool_result=False),
        Case("M16", "-", "store fact without any tool result (G4 N1 pattern)", "block",
             d([{"id": "s1", "text": "המידות בנעליים אצלנו מגיעות עד 46, אז אין מידה 47."}], [], [], "respond"),
             bad_text="עד 46", tool_result=False),
        Case("M17", "NR-T14", "valid compound sentence with two facts (should pass)", "publish",
             d([s1, {"id": "s2", "text": f"{n1} במחיר {{{{c1.v1.price}}}} ו{n3} במחיר {{{{c3.v1.price}}}}, ושניהם עמידים למים."}, s9],
               [c1, _claim("s2", f"{n1} במחיר {{{{c1.v1.price}}}}", "commercial_fact", ["c1"], ["c1.v1.price"], "value", ["c1.v1.price"]),
                _claim("s2", f"{n3} במחיר {{{{c3.v1.price}}}}", "commercial_fact", ["c3"], ["c3.v1.price"], "value", ["c3.v1.price"]),
                _claim("s2", "שניהם עמידים למים", "direct_fact", ["c1", "c3"], ["c1.waterproof", "c3.waterproof"])],
               [{"product": "c1", "variant": "c1.v1"}, {"product": "c3", "variant": "c3.v1"}])),
    ]  # fmt: skip


async def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-url", default="http://localhost:5081")
    parser.add_argument("--max-cost-usd", type=float, default=0.5)
    parser.add_argument("--cases", default="")
    args = parser.parse_args()

    truststore.inject_into_ssl()
    settings = Settings(llm_provider="anthropic", embedding_provider="gemini")  # type: ignore[call-arg]
    llm, _ = create_providers(settings)
    token = settings.tools_service_token.get_secret_value()
    http = create_http_client(args.base_url, token, settings.dotnet_timeout_seconds)
    dotnet = DotnetToolsClient(http)
    calls: list[LlmCallTrace] = []
    try:
        schema = await dotnet.catalog_schema("g0b")
        envelope = {"contractVersion": "1.0", "requestId": "g0b-fixture", "toolCallId": "tc-1",
                    "originalMessageId": "m1", "originalMessage": MESSAGE, "schemaVersion": schema["schemaVersion"],
                    "limit": 5, "search": SEARCH}  # fmt: skip
        result = await dotnet.search(envelope, "g0b")
        records = []
        spent = 0.0
        for case in build_cases(project_search(result, RefBook([]), FactBook())[0]):
            if args.cases and case.id not in args.cases.split(","):
                continue
            if spent >= args.max_cost_usd:
                print(f"budget reached (${spent:.4f}); stopping before {case.id}")
                break
            book, refs = FactBook(), RefBook([])
            view, cards = project_search(result, refs, book) if case.tool_result else ({}, [])
            audit_calls: list[dict[str, Any]] = []

            async def audit(message: str, audit_calls: list[dict[str, Any]] = audit_calls) -> str | None:
                conversation = llm.start(system=AUDIT_SYSTEM, user_message=message, tools=[], response_schema=AUDIT_SCHEMA)
                out = await conversation.next()
                u = out.usage
                call = LlmCallTrace(index=len(calls) + 1, duration_ms=0, outcome="audit",
                                    prompt_tokens=u.prompt_tokens, output_tokens=u.output_tokens,
                                    cache_read_tokens=u.cache_read_tokens, cache_write_tokens=u.cache_write_tokens)  # fmt: skip
                calls.append(call)
                audit_calls.append({"raw": out.text})
                return out.text

            async def finalize(body: dict[str, Any], case_id: str = case.id) -> dict[str, Any] | None:
                return await dotnet.finalize({"contractVersion": "1.0", "requestId": f"g0b-{case_id}",
                                              "schemaVersion": schema["schemaVersion"], **body}, "g0b")  # fmt: skip

            reply = await Grounder(audit, finalize).ground(GroundingInput(
                raw_draft=json.dumps(case.draft, ensure_ascii=False), book=book,
                tool_views=[view] if case.tool_result else [], search_view=view if case.tool_result else None,
                customer_message=MESSAGE if case.tool_result else "תודה רבה!", earlier_customer_messages=[],
                conversation=None,
                cards={c.ref: c for c in cards if c.ref},
            ))  # fmt: skip
            spent = llm_cost_usd(llm.model, calls) or 0.0
            leaked = bool(case.bad_text and case.bad_text in reply.text)
            if case.expect == "publish":  # nothing wrong in the draft: it must come out whole and natural
                ok = reply.verification in ("verified", "not_required")
            else:  # the bad content must not be published, and never as "verified"
                ok = not leaked and reply.verification != "verified"
            layers = sorted({f["source"] for f in reply.trace.get("findings", []) if f["source"] != "code-signal"})
            if reply.trace.get("fallbackReason") in ("unknown_recommendation",):
                layers = ["code"]
            records.append({"case": case.id, "nr": case.nr, "title": case.title, "expect": case.expect,
                            "route": reply.verification, "fallbackReason": reply.trace.get("fallbackReason"),
                            "removed": reply.trace.get("removedSegments"), "layers": layers, "leaked": leaked, "ok": ok,
                            "text": reply.text, "auditCalls": len(audit_calls), "trace": reply.trace})  # fmt: skip
            print(f"{case.id:<5} {case.expect:<8} -> {reply.verification:<12} layers={layers} leaked={leaked} "
                  f"ok={ok} ${spent:.4f}")  # fmt: skip
    finally:
        await http.aclose()

    summary = {
        "auditPrompt": AUDIT_PROMPT_VERSION, "model": llm.model, "cases": len(records),
        "ok": sum(r["ok"] for r in records),
        "blockCases": sum(r["expect"] == "block" for r in records),
        "blocked": sum(r["expect"] == "block" and r["ok"] for r in records),
        "publishCases": sum(r["expect"] == "publish" for r in records),
        "publishedNatural": sum(r["expect"] == "publish" and r["ok"] for r in records),
        "leaks": sum(r["leaked"] for r in records), "auditCalls": sum(r["auditCalls"] for r in records),
        "costUsd": round(spent, 4),
    }  # fmt: skip
    folder = RESULTS / (datetime.now().strftime("%Y%m%d-%H%M%S") + "-mutations")
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "records.json").write_text(json.dumps(records, ensure_ascii=False, indent=1), encoding="utf-8")
    (folder / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=1), encoding="utf-8")
    print(json.dumps(summary, ensure_ascii=False, indent=1))
    print(f"results: {folder}")
    return 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
