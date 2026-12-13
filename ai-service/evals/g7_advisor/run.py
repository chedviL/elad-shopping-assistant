"""G7 — the shopping advisor over whole conversations: continuity, preferences vs. requirements, wording, counts.

    uv run python -m evals.g7_advisor.run --base-url http://localhost:5081 [--cases C1,C2] [--max-cost-usd 0.8]
        [--label before]

The production orchestrator in-process (real Claude, real .NET tools over R2.2). Between turns the context is kept
the way the .NET conversation store keeps it: the displayed list changes only when the reply says "replace", the
active search is the one the reply returns, and the last few messages are sent as history. These conversations
were written for development measurement; they are not the evaluation set and no rule or prompt quotes them.
Records the route, the fallback reason, every finding (code, source), the draft and the published text, latency
and cost; the run stops before the budget is spent.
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
from app.chat.catalog import CatalogSchemaCache
from app.chat.orchestrator import ChatOrchestrator
from app.chat.prompt import PROMPT_VERSION
from app.chat.schemas import ChatRequest, ChatResponse, DisplayedProduct, RecentMessage
from app.clients.dotnet_client import DotnetToolsClient, create_http_client
from app.core.config import Settings
from app.providers.factory import create_providers

RESULTS = Path(__file__).parent / "results"
_HISTORY = 6  # messages sent back as recent history, like the conversation store

CONVERSATIONS: dict[str, tuple[str, ...]] = {
    # another colour / size of a shown product, then a detail question
    "C1": ("מעיל חם עם ברדס במידה L", "יש את זה בשחור?", "ובמידה M?"),
    # nothing matched, the customer changes one condition, then thanks
    "C2": ("נעלי ריצה במידה 47", "ואם במידה 44?", "תודה!"),
    # cheaper than a shown product (relative price)
    "C3": ("תיק גב שחור עד 300 שקל", "יש משהו דומה וזול יותר מהראשון?"),
    # a wish is not a requirement; then the customer insists
    "C4": ("סניקרס לבנים לנשים, עדיף מעור", "רק מעור"),
    # negation + a need
    "C5": ("חולצה למשרד, לא שחורה, עד 200 שקל",),
    # topic switch: nothing of the first search is inherited
    "C6": ("שמלה קלילה לקיץ", "בעצם אני צריכה מעיל לחורף"),
    # comparison of two shown products
    "C7": ("ג'ינס לגברים במידה 32", "מה ההבדל בין הראשון לשני?"),
    # a season + audience, then expand
    "C8": ("כובע לילדים לחורף", "גם צעיף"),
    # color or audience: the forms of "לבן" read by agreement and context (one message each)
    "A1": ("נעלי ספורט לבנות במידה 38",),
    "A2": ("נעלי ספורט לבנות בגיל 10",),
    "A3": ("חולצה לבנה",),
    "A4": ("חולצות לבנות",),
    "A5": ("נעליים לבנים",),
    "A6": ("תיק לבן לילדה",),
    "A7": ("נעלי ספורט בצבע לבן לבנות",),
}


def _displayed(response: ChatResponse, message_id: str) -> list[DisplayedProduct]:
    return [
        DisplayedProduct(position=i, ref=f"d{i}", product_id=p.product_id, variant_id=p.variant_id,
                         name_he=p.name_he or "", effective_price=p.effective_price, message_id=message_id)
        for i, p in enumerate(response.products, start=1)
    ]  # fmt: skip


async def run_conversation(cid: str, messages: tuple[str, ...], orchestrator: ChatOrchestrator) -> list[dict]:
    history: list[RecentMessage] = []
    displayed: list[DisplayedProduct] = []
    active: dict[str, Any] | None = None
    records = []
    for i, message in enumerate(messages, start=1):
        mid = f"{cid}-m{i}"
        request = ChatRequest(message=message, original_message_id=mid, recent_messages=history[-_HISTORY:],
                              active_search=active, displayed_products=displayed)  # fmt: skip
        response = await orchestrator.handle(request, f"g7-{cid}-{i}")
        records.append({"conversation": cid, "step": i, "message": message,
                        "response": response.model_dump(by_alias=True, exclude_none=True)})  # fmt: skip
        history += [RecentMessage(role="user", text=message, message_id=mid),
                    RecentMessage(role="assistant", text=response.text, message_id=f"{mid}-a")]  # fmt: skip
        if response.displayed_list == "replace":
            displayed = _displayed(response, f"{mid}-a")
        active = response.active_search
    return records


def summarize(records: list[dict[str, Any]]) -> dict[str, Any]:
    routes: dict[str, int] = {}
    reasons: dict[str, int] = {}
    findings: dict[str, int] = {}
    for r in records:
        resp = r["response"]
        routes[resp["verification"]] = routes.get(resp["verification"], 0) + 1
        g = resp["trace"].get("grounding") or {}
        if g.get("fallbackReason"):
            reasons[g["fallbackReason"]] = reasons.get(g["fallbackReason"], 0) + 1
        for f in g.get("findings", []):
            key = f"{f['source']}:{f['code']}"
            findings[key] = findings.get(key, 0) + 1
    ms = sorted(r["response"]["trace"]["totalMs"] for r in records)
    lengths = [len(r["response"]["text"]) for r in records if r["response"]["replyKind"] == "answer"]
    return {
        "turns": len(records),
        "routes": routes,
        "fallbackReasons": reasons,
        "findings": findings,
        "turnMsP50": ms[len(ms) // 2] if ms else None,
        "turnMsMax": ms[-1] if ms else None,
        "answerCharsMean": round(sum(lengths) / len(lengths)) if lengths else None,
        "costUsd": round(sum(r["response"]["trace"].get("costUsd") or 0 for r in records), 4),
    }


async def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-url", default="http://localhost:5081")
    parser.add_argument("--cases", default=",".join(CONVERSATIONS))
    parser.add_argument("--max-cost-usd", type=float, default=0.8)
    parser.add_argument("--label", default="")
    args = parser.parse_args()

    truststore.inject_into_ssl()
    settings = Settings(llm_provider="anthropic", embedding_provider="gemini")  # type: ignore[call-arg]
    llm, embedder = create_providers(settings)
    http = create_http_client(args.base_url, settings.tools_service_token.get_secret_value(),
                              settings.dotnet_timeout_seconds)  # fmt: skip
    dotnet = DotnetToolsClient(http)
    orchestrator = ChatOrchestrator(settings, llm, embedder, dotnet, CatalogSchemaCache(dotnet))
    records: list[dict[str, Any]] = []
    spent = 0.0
    try:
        for cid in args.cases.split(","):
            if spent >= args.max_cost_usd:
                print(f"budget reached (${spent:.4f}); stopping before {cid}")
                break
            for r in await run_conversation(cid, CONVERSATIONS[cid], orchestrator):
                spent += r["response"]["trace"].get("costUsd") or 0
                g = r["response"]["trace"].get("grounding") or {}
                print(f"{cid}.{r['step']}: {r['response']['verification']:<12} reason={g.get('fallbackReason')} "
                      f"{r['response']['trace']['totalMs']:.0f}ms ${spent:.4f}")  # fmt: skip
                records.append(r)
    finally:
        await http.aclose()

    summary = summarize(records) | {"llm": f"{llm.name}/{llm.model}", "prompt": PROMPT_VERSION,
                                    "auditPrompt": AUDIT_PROMPT_VERSION}  # fmt: skip
    folder = RESULTS / (datetime.now().strftime("%Y%m%d-%H%M%S") + (f"-{args.label}" if args.label else ""))
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "records.json").write_text(json.dumps(records, ensure_ascii=False, indent=1), encoding="utf-8")
    (folder / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=1), encoding="utf-8")
    print(json.dumps(summary, ensure_ascii=False, indent=1))
    print(f"results: {folder}")
    return 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
