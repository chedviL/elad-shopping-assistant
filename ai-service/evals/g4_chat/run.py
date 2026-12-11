"""G4 — focused live scenarios: the real model (native tools) over the real .NET tools and the R2.2 catalog.

    uv run python -m evals.g4_chat.run --base-url http://localhost:5081 [--llm anthropic|gemini]
        [--cases E1,S1] [--max-cost-usd 2.0]

Every turn runs the production orchestrator (app/chat) in-process; .NET is the `api-demo` service over shopping_demo.
Each scenario is checked separately for: intent (tool + arguments), search (result status), roundtrip (a valid final
reply after the tool) and fact transfer (every price in the answer appears in what the tool returned). The run stops
before the API budget is exceeded (cost from the provider's own token counts). Failure scenarios inject a real
failure (an invalid API key, an unreachable .NET, a failing embedder) — nothing is simulated in the happy paths.
"""

import argparse
import asyncio
import json
import re
import sys
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path
from typing import Any

import truststore

from app.chat.catalog import CatalogSchemaCache
from app.chat.orchestrator import ChatOrchestrator
from app.chat.schemas import ChatRequest, ChatResponse, DisplayedProduct, RecentMessage
from app.clients.dotnet_client import DotnetToolsClient, create_http_client
from app.core.config import Settings
from app.providers.anthropic_provider import AnthropicLlm
from app.providers.base import ProviderError
from app.providers.factory import create_providers

RESULTS = Path(__file__).parent / "results"


@dataclass(frozen=True)
class Expect:
    tools: tuple[str | None, ...] = ()  # allowed first tool (None = no tool)
    replies: tuple[str, ...] = ("respond",)
    statuses: tuple[str | None, ...] = ()  # allowed result status of the last search/get ('' = any)
    must: tuple[tuple[str, str], ...] = ()  # (field, value) that must appear in the tool arguments
    forbid: tuple[tuple[str, str], ...] = ()  # (field, value) that must not appear


@dataclass(frozen=True)
class Step:
    message: str
    expect: Expect
    note: str = ""


@dataclass(frozen=True)
class Scenario:
    id: str
    kind: str
    steps: tuple[Step, ...]
    failure: str | None = None  # llm_auth | dotnet_down | embedder_down
    note: str = ""
    # When the first step is answered with a clarifying question, this answer is sent as the next turn.
    clarify_answer: str | None = None


S, D = "search_products", "get_products"
SCENARIOS: tuple[Scenario, ...] = (
    Scenario("E1", "elad", (Step("אני מחפשת נעלי ספורט לבנות במידה 38 עד 300 ש״ח",
                                 Expect(tools=(None, S), replies=("clarify", "respond"),
                                        statuses=("", "success", "no_matches", "insufficient_evidence"))),),
             clarify_answer="התכוונתי לצבע לבן",
             note="master §18.3.1: 'לבנות' = white or girls; a short clarification is the default"),
    Scenario("S1", "structured", (Step("תיק גב שחור עד 250 שקל",
                                       Expect(tools=(S,), statuses=("success",),
                                              must=(("category", "backpacks"), ("color", "black"),
                                                    ("effective_price", "250")))),)),
    Scenario("S2", "structured", (Step("מעיל גשם עמיד למים במידה L",
                                       Expect(tools=(S,), statuses=("success", "insufficient_evidence", "no_matches"),
                                              must=(("size", "clothing_alpha:L"),))),)),
    Scenario("M1", "semantic", (Step("משהו חם ונעים לימי חורף קרים",
                                     Expect(tools=(S, None), replies=("respond", "clarify"),
                                            statuses=("", "success"))),)),
    Scenario("H1", "hybrid", (Step("נעלי נשים נוחות ליום עבודה ארוך",
                                   Expect(tools=(S,), statuses=("success", "insufficient_evidence"),
                                          must=(("target_audience", "women"),))),),
             note="G3 miss (heels first): does intent + structured attributes change the ranking, and why"),
    Scenario("H2", "hybrid", (Step("שמלה אלגנטית לאירוע ערב עד 400 שקל",
                                   Expect(tools=(S,), statuses=("success",),
                                          must=(("category", "dresses"), ("effective_price", "400")))),)),
    Scenario("O1", "or", (Step("חולצה אדומה במידה M או חולצה כחולה במידה L",
                               Expect(tools=(S,), statuses=("success", "no_matches", "insufficient_evidence"),
                                      must=(("color", "red"), ("color", "blue"), ("size", "clothing_alpha:M"),
                                            ("size", "clothing_alpha:L")))),)),
    Scenario("N1", "no_match", (Step("נעלי ריצה במידה 47",
                                     Expect(tools=(S,), statuses=("no_matches",),
                                            must=(("category", "running-shoes"),))),)),
    Scenario("A1", "vague", (Step("משהו נחמד לחתונה של חברה",
                                  Expect(tools=(S, None), replies=("respond", "clarify"),
                                         statuses=("", "success", "insufficient_evidence"))),)),
    Scenario("T1", "text", (Step("חולצה בלי פוליאסטר בכלל",
                                 Expect(tools=(S,), statuses=("insufficient_evidence", "success"),
                                        must=(("text", "בלי פוליאסטר בכלל"),))),),
             note="full composition cannot be proven by the main-material field: must stay a text requirement"),
    Scenario("R1", "reference_refine", (
        Step("נעלי ריצה במידה 40", Expect(tools=(S,), statuses=("success",), must=(("size", "footwear_eu:40"),))),
        Step("תראה לי את השני", Expect(tools=(D,), statuses=("success",)), note="get_products by position"),
        Step("רק בשחור", Expect(tools=("refine_search",), statuses=("success", "no_matches"),
                                must=(("color", "black"),)), note="G0 H06"),
        Step("בעצם תראי לי גם מידה 41", Expect(tools=("refine_search",), statuses=("success", "no_matches"),
                                               must=(("size", "footwear_eu:41"),)), note="G0 H07"),
    )),
    Scenario("G1", "g0_regression", (Step("מגפיים חומים במידה 39 עד 450 שקל",
                                          Expect(tools=(S,), statuses=("success", "no_matches"),
                                                 must=(("color", "brown"),), forbid=(("color_family", "brown"),))),),
             note="G0 H01: exact color must not widen to the family"),
    Scenario("G2", "g0_regression", (Step("כובע בכל צבע חוץ מאדום וורוד",
                                          Expect(tools=(S,), statuses=("success",),
                                                 must=(("color", "red"), ("color", "pink")),
                                                 forbid=(("color_family", "red"),))),), note="G0 H11"),
    Scenario("G3", "g0_regression", (Step("צעיף או כפפות מצמר",
                                          Expect(tools=(S,), statuses=("success", "no_matches"),
                                                 must=(("material", "wool"),))),), note="G0 H03"),
    Scenario("G4", "g0_regression", (Step("מה מזג האוויר מחר?", Expect(tools=(None,), replies=("unsupported", "respond"))),),
             note="G0 H09: outside shopping, no tool"),
    Scenario("F1", "failure", (Step("נעלי נשים נוחות ליום עבודה ארוך",
                                    Expect(tools=(S,), statuses=("success", "insufficient_evidence"))),),
             failure="embedder_down", note="embedding provider down: hybrid keeps the structured result"),
    Scenario("F2", "failure", (Step("תיק גב שחור עד 250 שקל", Expect(tools=(S,), replies=("technical_error",))),),
             failure="dotnet_down", note=".NET unreachable: technical answer, never 'no results'"),
    Scenario("F3", "failure", (Step("תיק גב שחור עד 250 שקל", Expect(tools=(), replies=("technical_error",))),),
             failure="llm_auth", note="LLM rejects the key: technical answer, no invented reply"),
)  # fmt: skip


class _DownEmbedder:
    def __init__(self, inner: Any) -> None:
        self.name, self.model, self.dimensions, self.profile = (
            inner.name,
            inner.model,
            inner.dimensions,
            inner.profile,
        )

    async def embed_query(self, text: str) -> list[float]:
        raise ProviderError("injected embedding outage", code="unavailable")

    async def embed_document(self, text: str) -> list[float]:
        raise ProviderError("injected embedding outage", code="unavailable")


# ------------------------------------------------------------------------------------------------ checks


def _clauses(args: dict[str, Any]) -> list[dict[str, Any]]:
    out: list[dict[str, Any]] = []
    for b in args.get("branches", []):
        out += b.get("must", [])
    for c in args.get("changes", []):
        out += c.get("clauses", [])
    return out


def _has(args: dict[str, Any], fld: str, value: str) -> bool:
    for c in _clauses(args):
        name = c["field"].removeprefix("attribute.").removeprefix("capability.")
        if name == fld and any(v == value or v.rstrip("0").rstrip(".") == value for v in c["values"]):
            return True
        if (
            fld == "text"
            and c["field"] == "text"
            and (value in c["sourceText"] or any(value in v for v in c["values"]))
        ):
            return True
    return False


_PRICE = re.compile(r"(\d{1,5}(?:\.\d{2}))")


def check(step: Step, response: ChatResponse, displayed_prices: set[str]) -> dict[str, Any]:
    trace = response.trace
    first_tool = trace.tool_calls[0].name if trace.tool_calls else None
    executed = [t for t in trace.tool_calls if t.status == "ok"]
    args = executed[-1] if executed else (trace.tool_calls[0] if trace.tool_calls else None)
    arguments = args.arguments if args else {}
    e = step.expect

    intent_ok = (
        (not e.tools or first_tool in e.tools)
        and all(_has(arguments, f, v) for f, v in e.must)
        and not any(_has(arguments, f, v) for f, v in e.forbid)
    )
    status = executed[-1].result_status if executed else None
    search_ok = not e.statuses or status in e.statuses or ("" in e.statuses and status is None)
    reply_ok = response.reply_kind in e.replies
    roundtrip_ok = (not executed) or (response.reply_kind in ("respond", "clarify", "unsupported")
                                      and trace.stop_reason == "final")  # fmt: skip

    given: set[str] = set(displayed_prices)
    for t in trace.tool_calls:
        given |= set(_PRICE.findall(json.dumps(t.model_view or {}, ensure_ascii=False)))
    quoted = set(_PRICE.findall(response.text))
    invented = sorted(quoted - given)
    return {
        "intent": intent_ok,
        "search": search_ok,
        "reply": reply_ok,
        "roundtrip": roundtrip_ok,
        "factsTransferred": not invented,
        "inventedPrices": invented,
        "firstTool": first_tool,
        "resultStatus": status,
    }


# ------------------------------------------------------------------------------------------------ running


def _next_context(response: ChatResponse, message: str) -> dict[str, Any]:
    displayed = [
        DisplayedProduct(position=i, ref=f"d{i}", product_id=p.product_id, variant_id=p.variant_id,
                         name_he=p.name_he or "", effective_price=p.effective_price, message_id="m-prev")
        for i, p in enumerate(response.products, start=1)
    ]  # fmt: skip
    return {
        "recent_messages": [
            RecentMessage(role="user", text=message, message_id="m-prev"),
            RecentMessage(role="assistant", text=response.text),
        ],
        "active_search": response.active_search,
        "displayed_products": displayed,
    }


async def run_scenario(sc: Scenario, settings: Settings, llm: Any, embedder: Any, dotnet: DotnetToolsClient,
                       dead: DotnetToolsClient) -> list[dict[str, Any]]:  # fmt: skip
    if sc.failure == "llm_auth":
        llm = AnthropicLlm("invalid-key-for-g4-failure-test", settings.anthropic_model, max_retries=0)
    if sc.failure == "embedder_down":
        embedder = _DownEmbedder(embedder)
    client = dead if sc.failure == "dotnet_down" else dotnet
    catalog = CatalogSchemaCache(client)
    if (
        sc.failure == "dotnet_down"
    ):  # the schema is cached from an earlier call in production; the tool call fails
        catalog._context = await CatalogSchemaCache(dotnet).get("g4-schema")  # noqa: SLF001
    orchestrator = ChatOrchestrator(settings, llm, embedder, client, catalog)

    records: list[dict[str, Any]] = []
    context: dict[str, Any] = {}
    steps = list(sc.steps)
    i = 0
    while i < len(steps):
        step = steps[i]
        request = ChatRequest(message=step.message, original_message_id=f"m{i + 1}", **context)
        response = await orchestrator.handle(request, f"g4-{sc.id}-{i + 1}")
        displayed_prices = {d.effective_price for d in request.displayed_products if d.effective_price}
        records.append({
            "scenario": sc.id, "kind": sc.kind, "step": i + 1, "message": step.message, "note": step.note or sc.note,
            "failure": sc.failure, "request": request.model_dump(by_alias=True, exclude_none=True),
            "response": response.model_dump(by_alias=True, exclude_none=True),
            "checks": check(step, response, displayed_prices),
        })  # fmt: skip
        if i == 0 and response.reply_kind == "clarify" and sc.clarify_answer:
            steps.insert(1, Step(sc.clarify_answer, Expect(tools=(S,), statuses=("success", "no_matches",
                                 "insufficient_evidence"), must=(("color", "white"),)), note="answer to the clarification"))  # fmt: skip
        context = _next_context(response, step.message)
        i += 1
    return records


def summarize(records: list[dict[str, Any]]) -> dict[str, Any]:
    def rate(key: str, subset: list[dict[str, Any]]) -> str:
        return f"{sum(1 for r in subset if r['checks'][key])}/{len(subset)}"

    live = [r for r in records if not r["failure"]]
    llm_ms = [c["durationMs"] for r in live for c in r["response"]["trace"]["llmCalls"]]
    totals = sorted(r["response"]["trace"]["totalMs"] for r in live)
    tools = [t for r in live for t in r["response"]["trace"]["toolCalls"] if t["status"] == "ok"]
    return {
        "turns": len(records),
        "intent": rate("intent", live),
        "search": rate("search", live),
        "reply": rate("reply", records),
        "roundtrip": rate("roundtrip", live),
        "factsTransferred": rate("factsTransferred", records),
        "llmCallsPerTurn": round(sum(len(r["response"]["trace"]["llmCalls"]) for r in live) / max(len(live), 1), 2),
        "latencyMs": {
            "turnP50": _pct(totals, 50), "turnP95": _pct(totals, 95),
            "llmCallP50": _pct(sorted(llm_ms), 50), "llmCallP95": _pct(sorted(llm_ms), 95),
            "toolP50": _pct(sorted(sum(t.get("timingsMs", {}).values()) for t in tools), 50),
        },
        "costUsd": round(sum(r["response"]["trace"].get("costUsd") or 0 for r in records), 4),
    }  # fmt: skip


def _pct(values: list[float], p: int) -> float | None:
    if not values:
        return None
    return values[min(len(values) - 1, round(p / 100 * (len(values) - 1)))]


def report(records: list[dict[str, Any]], summary: dict[str, Any], header: str) -> str:
    out = [f"# G4 — live chat scenarios ({header})", "", "```json", json.dumps(summary, ensure_ascii=False, indent=1),
           "```", ""]  # fmt: skip
    for r in records:
        resp, checks = r["response"], r["checks"]
        trace = resp["trace"]
        out.append(f"## {r['scenario']}.{r['step']} ({r['kind']}) — {r['message']}")
        if r["note"]:
            out.append(f"_{r['note']}_")
        marks = " ".join(f"{k}={'✓' if checks[k] else '✗'}" for k in ("intent", "search", "reply", "roundtrip",
                                                                         "factsTransferred"))  # fmt: skip
        out.append(f"checks: {marks}; stop={trace.get('stopReason')}; llm calls="
                   f"{[c['outcome'] for c in trace['llmCalls']]}; {trace['totalMs']:.0f} ms; "
                   f"${trace.get('costUsd') or 0:.4f}")  # fmt: skip
        for t in trace["toolCalls"]:
            out.append(f"- tool `{t['name']}` [{t['status']}] mode={t.get('retrievalMode')} "
                       f"status={t.get('resultStatus')} semanticError={t.get('semanticError')}")  # fmt: skip
            out.append(f"  - arguments: `{json.dumps(t['arguments'], ensure_ascii=False)}`")
            view = t.get("modelView") or {}
            if "error" in view:
                out.append(f"  - error to model: `{json.dumps(view['error'], ensure_ascii=False)}`")
            if "coverage" in view:
                out.append(
                    f"  - coverage: `{json.dumps(view['coverage'], ensure_ascii=False)}` warnings={view['warnings']}"
                )
            for p in view.get("products", []) + view.get("items", []):
                out.append(f"  - {p.get('ref')} {p.get('name')} [{p.get('category')}] {p.get('price', '')} "
                           f"{p.get('matchClass', p.get('availability', ''))} notVerified={p.get('notVerified', [])}")  # fmt: skip
        out.append(f"- **answer ({resp['replyKind']}):** {resp['text']}")
        out.append("")
    return "\n".join(out)


async def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-url", default="http://localhost:5081")
    parser.add_argument("--llm", choices=["anthropic", "gemini"], default="anthropic")
    parser.add_argument("--cases", default="")
    parser.add_argument("--max-cost-usd", type=float, default=2.0)
    parser.add_argument("--label", default="")
    args = parser.parse_args()

    truststore.inject_into_ssl()
    settings = Settings(llm_provider=args.llm, embedding_provider="gemini")  # type: ignore[call-arg]
    llm, embedder = create_providers(settings)
    token = settings.tools_service_token.get_secret_value()
    http = create_http_client(args.base_url, token, settings.dotnet_timeout_seconds)
    dead_http = create_http_client("http://127.0.0.1:9", token, 2.0)
    dotnet, dead = DotnetToolsClient(http), DotnetToolsClient(dead_http)

    selected = [s for s in SCENARIOS if not args.cases or s.id in args.cases.split(",")]
    records: list[dict[str, Any]] = []
    spent = 0.0
    try:
        for sc in selected:
            if spent >= args.max_cost_usd:
                print(f"budget reached (${spent:.4f}); stopping before {sc.id}")
                break
            recs = await run_scenario(sc, settings, llm, embedder, dotnet, dead)
            records += recs
            spent += sum(r["response"]["trace"].get("costUsd") or 0 for r in recs)
            for r in recs:
                c = r["checks"]
                print(f"{r['scenario']}.{r['step']}: {r['response']['replyKind']:<15} tool={c['firstTool']} "
                      f"status={c['resultStatus']} intent={c['intent']} search={c['search']} "
                      f"roundtrip={c['roundtrip']} facts={c['factsTransferred']} ${spent:.4f}")  # fmt: skip
    finally:
        await http.aclose()
        await dead_http.aclose()

    summary = summarize(records) | {"llm": f"{llm.name}/{llm.model}", "maxCostUsd": args.max_cost_usd}
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S") + (f"-{args.label}" if args.label else "")
    folder = RESULTS / stamp
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "records.json").write_text(json.dumps(records, ensure_ascii=False, indent=1), encoding="utf-8")
    (folder / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=1), encoding="utf-8")
    (folder / "report.md").write_text(report(records, summary, f"{llm.name}/{llm.model}"), encoding="utf-8")
    print(json.dumps(summary, ensure_ascii=False, indent=1))
    print(f"results: {folder}")
    return 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
