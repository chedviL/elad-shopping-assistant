"""H1 analysis ("נעלי נשים נוחות ליום עבודה ארוך"): the same .NET search with three readings of the request.

No model call and no ranking change: only the arguments differ, to show whether the result comes from the structured
filter or from the ranking. A = the arguments Claude produced in the G4 run; B = "work" as a preference instead of a
hard condition; C = without "work" at all. Same semantic query and cushioning preference in all three.

    uv run python -m evals.g4_chat.h1_variants --base-url http://localhost:5081
"""

import argparse
import asyncio
import json
import sys

import truststore

from app.clients.dotnet_client import DotnetToolsClient, create_http_client
from app.core.config import Settings
from app.providers.factory import create_providers
from app.search.semantic import search_with_semantics

MESSAGE = "נעלי נשים נוחות ליום עבודה ארוך"
BASE = [
    {"field": "category", "operator": "eq", "values": ["footwear"], "sourceText": "נעלי"},
    {"field": "attribute.target_audience", "operator": "contains", "values": ["women"], "sourceText": "נשים"},
]
WORK = {
    "field": "attribute.intended_use",
    "operator": "contains",
    "values": ["work"],
    "sourceText": "יום עבודה",
}
CUSHION = {
    "field": "attribute.cushioning",
    "operator": "in",
    "values": ["moderate", "high"],
    "sourceText": "נוחות",
}
WORK_PREF = {**WORK, "operator": "contains_any"}
SEMANTIC = "נעליים נוחות לעמידה והליכה ארוכה ביום עבודה"
VARIANTS = {
    "A_claude_work_hard": {
        "branches": [{"must": [*BASE, WORK]}],
        "preferences": [CUSHION],
        "semanticQuery": SEMANTIC,
    },
    "B_work_preference": {
        "branches": [{"must": BASE}],
        "preferences": [CUSHION, WORK_PREF],
        "semanticQuery": SEMANTIC,
    },
    "C_no_work": {"branches": [{"must": BASE}], "preferences": [CUSHION], "semanticQuery": SEMANTIC},
}


async def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-url", default="http://localhost:5081")
    args = parser.parse_args()
    truststore.inject_into_ssl()
    settings = Settings(llm_provider="fake", embedding_provider="gemini")  # type: ignore[call-arg]
    _, embedder = create_providers(settings)
    http = create_http_client(args.base_url, settings.tools_service_token.get_secret_value(), 10.0)
    client = DotnetToolsClient(http)
    out = {}
    try:
        for name, search in VARIANTS.items():
            envelope = {"contractVersion": "1.0", "requestId": f"h1-{name}", "toolCallId": name,
                        "originalMessageId": "m1", "originalMessage": MESSAGE, "search": search, "limit": 8}  # fmt: skip
            outcome = await search_with_semantics(client, embedder, envelope, "g4-h1")
            r = outcome.result
            out[name] = {
                "status": r["status"], "eligible": r["coverage"]["structuredEligibleProducts"],
                "semanticError": outcome.semantic_error,
                "top": [{"name": c["nameHe"], "category": c["primaryCategoryCode"], **{k: c["ranking"][k] for k in
                         ("semanticDistance", "semanticComponent", "preferenceComponent", "score")}}
                        for c in r["candidates"]],
            }  # fmt: skip
    finally:
        await http.aclose()
    print(json.dumps(out, ensure_ascii=False, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
