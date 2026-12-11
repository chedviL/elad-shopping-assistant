"""G0B part B / G5 — real questions end to end: plan -> real tools on R2.2 -> natural draft -> checks -> answer.

    uv run python -m evals.g0b_response.live --base-url http://localhost:5081 [--cases E1,H1] [--max-cost-usd 1.5]

Reuses the G4 scenarios and runner (same production orchestrator). Records per turn: the route (verified / repaired /
not_required / fallback), what each check layer found, the draft, the published text, latency and cost. The published
texts are then labelled by hand (labels.json next to the records) for critical errors: wrong price/stock, a product
not in the result, a fact of another product, a violated hard requirement, an unsupported claim presented as fact.
"""

import argparse
import asyncio
import json
import sys
from datetime import datetime
from pathlib import Path
from typing import Any

import truststore

from app.chat.audit import AUDIT_PROMPT_VERSION
from app.chat.prompt import PROMPT_VERSION
from app.clients.dotnet_client import DotnetToolsClient, create_http_client
from app.core.config import Settings
from app.providers.factory import create_providers
from evals.g4_chat.run import SCENARIOS, Expect, Scenario, Step, run_scenario

RESULTS = Path(__file__).parent / "results"
# Held-out questions: written before the calibration round and never used to change a prompt or a rule.
HELD_OUT = tuple(
    Scenario(sid, "held_out", (Step(message, Expect()),))
    for sid, message in (
        ("HO1", "סניקרס לבנים לגברים במידה 43"),
        ("HO2", "תיק צד מעור לנשים עד 400 שקל"),
        ("HO3", "שמלה שחורה במידה S"),
        ("HO4", "כובע לקיץ חם"),
        ("HO5", "ז׳קט עמיד למים לגברים, עדיף בצבע כהה"),
    )
)
DEFAULT = "E1,S1,S2,M1,H1,H2,O1,N1,A1,T1,R1,G1,G3,G4,F1,HO1,HO2,HO3,HO4,HO5"


def _pct(values: list[float], p: int) -> float | None:
    if not values:
        return None
    values = sorted(values)
    return values[min(len(values) - 1, round(p / 100 * (len(values) - 1)))]


def summarize(records: list[dict[str, Any]]) -> dict[str, Any]:
    routes: dict[str, int] = {}
    layers: dict[str, int] = {}
    parse_fail = 0
    for r in records:
        resp = r["response"]
        routes[resp["verification"]] = routes.get(resp["verification"], 0) + 1
        g = resp["trace"].get("grounding") or {}
        if str(g.get("fallbackReason", "")).startswith("invalid_draft"):
            parse_fail += 1
        for f in g.get("findings", []):
            if f["source"] not in ("code-signal",):
                layers[f["source"]] = layers.get(f["source"], 0) + 1
    turns = [r["response"]["trace"]["totalMs"] for r in records]
    ordinary = [r for r in records if not r["failure"]]
    drafts = [r for r in ordinary if (r["response"]["trace"].get("grounding") or {}).get("draft")]
    return {
        "turns": len(records),
        "routes": routes,
        "ordinaryFallbackRate": round(
            sum(r["response"]["verification"] == "fallback" for r in ordinary) / max(1, len(ordinary)), 3
        ),
        "draftParseFailures": parse_fail,
        "draftsParsed": len(drafts),
        "findingsBySource": layers,
        "llmCallsPerTurn": round(sum(len(r["response"]["trace"]["llmCalls"]) for r in records) / max(1, len(records)), 2),
        "turnMsP50": _pct(turns, 50),
        "turnMsP95": _pct(turns, 95),
        "costUsd": round(sum(r["response"]["trace"].get("costUsd") or 0 for r in records), 4),
    }


async def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-url", default="http://localhost:5081")
    parser.add_argument("--cases", default=DEFAULT)
    parser.add_argument("--max-cost-usd", type=float, default=1.5)
    parser.add_argument("--label", default="")
    args = parser.parse_args()

    truststore.inject_into_ssl()
    settings = Settings(llm_provider="anthropic", embedding_provider="gemini")  # type: ignore[call-arg]
    llm, embedder = create_providers(settings)
    token = settings.tools_service_token.get_secret_value()
    http = create_http_client(args.base_url, token, settings.dotnet_timeout_seconds)
    dead_http = create_http_client("http://127.0.0.1:9", token, 2.0)
    dotnet, dead = DotnetToolsClient(http), DotnetToolsClient(dead_http)

    wanted = args.cases.split(",")
    selected = sorted((s for s in (*SCENARIOS, *HELD_OUT) if s.id in wanted), key=lambda s: wanted.index(s.id))
    records: list[dict[str, Any]] = []
    spent = 0.0
    try:
        for sc in selected:
            if spent >= args.max_cost_usd:
                print(f"budget reached (${spent:.4f}); stopping before {sc.id}")
                break
            recs = await run_scenario(sc, settings, llm, embedder, dotnet, dead)
            for r in recs:
                r.pop("checks", None)  # the G4 intent checks are not what this run measures
                spent += r["response"]["trace"].get("costUsd") or 0
                g = r["response"]["trace"].get("grounding") or {}
                print(f"{r['scenario']}.{r['step']}: {r['response']['verification']:<12} "
                      f"reason={g.get('fallbackReason')} removed={g.get('removedSegments')} "
                      f"{r['response']['trace']['totalMs']:.0f}ms ${spent:.4f}")  # fmt: skip
            records += recs
    finally:
        await http.aclose()
        await dead_http.aclose()

    summary = summarize(records) | {"llm": f"{llm.name}/{llm.model}", "prompt": PROMPT_VERSION,
                                    "auditPrompt": AUDIT_PROMPT_VERSION, "maxCostUsd": args.max_cost_usd}  # fmt: skip
    folder = RESULTS / (datetime.now().strftime("%Y%m%d-%H%M%S") + "-live" + (f"-{args.label}" if args.label else ""))
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "records.json").write_text(json.dumps(records, ensure_ascii=False, indent=1), encoding="utf-8")
    (folder / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=1), encoding="utf-8")
    print(json.dumps(summary, ensure_ascii=False, indent=1))
    print(f"results: {folder}")
    return 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
