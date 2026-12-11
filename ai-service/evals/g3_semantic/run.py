"""G3 retrieval baseline and latency on the real stack: demo API (shopping_demo, R2.2) + the configured embedding
provider (Gemini). Read-only: it only calls prepare/search and the coverage endpoint.

    uv run python -m evals.g3_semantic.run --base-url http://localhost:5081

For every case of backend/contracts/g3-semantic-eval.json it runs:
  * combined   prepare → embed the residual query (real provider) → search with the vector
  * structured the same request without a vector (what the engine returns when the provider is unavailable)
and reports top-5, precision@5 against the case's WEAK category label, statuses, coverage and timings.
Results go to evals/g3_semantic/results/<timestamp>/ (summary.json + report.md).
"""

import argparse
import asyncio
import json
import statistics
import sys
import time
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

import truststore

from app.clients.dotnet_client import DotnetToolsClient, create_http_client
from app.core.config import get_settings
from app.providers.factory import create_providers
from app.search.semantic import search_with_semantics

ROOT = Path(__file__).resolve().parents[3]
CASES = ROOT / "backend" / "contracts" / "g3-semantic-eval.json"
RESULTS = Path(__file__).resolve().parent / "results"
TOP = 5


def envelope(case: dict[str, Any], schema_version: str | None, n: int) -> dict[str, Any]:
    search: dict[str, Any] = {"branches": [{"must": case["must"]}]}
    if case.get("semanticQuery"):
        search["semanticQuery"] = case["semanticQuery"]
    return {
        "contractVersion": "1.0",
        "requestId": f"g3-{case['id']}-{n}",
        "toolCallId": f"tc-{case['id']}",
        "originalMessageId": "m1",
        "originalMessage": case["message"],
        "schemaVersion": schema_version,
        "search": search,
        "limit": 10,
    }


def top(result: dict[str, Any], relevant: set[str]) -> tuple[list[dict[str, Any]], float | None]:
    rows = [
        {
            "rank": c["rank"],
            "name": c["nameHe"],
            "category": c["primaryCategoryCode"],
            "relevant": c["primaryCategoryCode"] in relevant,
            "price": c["matchingVariants"][0]["effectivePrice"],
            "matchClass": c["matchClass"],
            "semanticStatus": c["ranking"]["semanticStatus"],
            "distance": c["ranking"]["semanticDistance"],
            "score": c["ranking"]["score"],
        }
        for c in result["candidates"][:TOP]
    ]
    precision = sum(r["relevant"] for r in rows) / len(rows) if rows else None
    return rows, precision


async def run(base_url: str, repeats: int) -> Path:
    settings = get_settings()
    embedder = create_providers(settings)[1]
    cases = json.loads(CASES.read_text(encoding="utf-8"))["cases"]
    http = create_http_client(base_url, settings.tools_service_token.get_secret_value(), 30.0)
    records = []
    async with http:
        client = DotnetToolsClient(http)
        coverage = await client.index_coverage("g3-eval")
        schema = (await http.get("/internal/catalog/schema")).json()["schemaVersion"]
        for case in cases:
            relevant = set(case["relevantCategories"])
            runs = []
            for n in range(repeats):
                started = time.perf_counter()
                outcome = await search_with_semantics(
                    client, embedder, envelope(case, schema, n), f"g3-{case['id']}"
                )
                total = round((time.perf_counter() - started) * 1000, 1)
                runs.append({**outcome.timings_ms, "total": total, "semanticError": outcome.semantic_error})
            combined = outcome.result
            started = time.perf_counter()
            structured = await client.search(envelope(case, schema, 99), f"g3-{case['id']}-structured")
            structured_ms = round((time.perf_counter() - started) * 1000, 1)
            combined_top, combined_p = top(combined, relevant)
            structured_top, structured_p = top(structured, relevant)
            records.append(
                {
                    "id": case["id"],
                    "kind": case["kind"],
                    "message": case["message"],
                    "semanticQuery": outcome.preparation["semanticQueries"][0]["text"]
                    if outcome.preparation["semanticQueries"]
                    else None,
                    "retrievalMode": combined["retrievalMode"],
                    "status": combined["status"],
                    "structuredStatus": structured["status"],
                    "warnings": combined["warnings"],
                    "structuredWarnings": structured["warnings"],
                    "coverage": combined["coverage"],
                    "precisionAt5": combined_p,
                    "structuredPrecisionAt5": structured_p,
                    "combinedTop": combined_top,
                    "structuredTop": structured_top,
                    "timingsMs": runs,
                    "structuredSearchMs": structured_ms,
                }
            )
            print(
                f"{case['id']}: P@5 combined={combined_p} structured={structured_p} total={runs[-1]['total']}ms"
            )

    out = RESULTS / datetime.now(UTC).strftime("%Y%m%d-%H%M%S")
    out.mkdir(parents=True, exist_ok=True)
    summary = summarize(records, coverage, embedder)
    (out / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    (out / "records.json").write_text(json.dumps(records, ensure_ascii=False, indent=2), encoding="utf-8")
    (out / "report.md").write_text(report(records, summary), encoding="utf-8")
    return out


def _pct(values: list[float], q: float) -> float:
    values = sorted(values)
    return values[min(len(values) - 1, int(round(q * (len(values) - 1))))]


def summarize(records: list[dict[str, Any]], coverage: dict[str, Any], embedder: Any) -> dict[str, Any]:
    def mean(key: str, kinds: set[str]) -> float | None:
        values = [r[key] for r in records if r["kind"] in kinds and r[key] is not None]
        return round(statistics.mean(values), 3) if values else None

    timings = [t for r in records for t in r["timingsMs"] if t["semanticError"] is None]
    latency = {
        key: {"p50": _pct([t[key] for t in timings], 0.5), "p95": _pct([t[key] for t in timings], 0.95)}
        for key in ("prepare", "embed_query", "search", "total")
        if all(key in t for t in timings) and timings
    }
    structured_ms = [r["structuredSearchMs"] for r in records]
    latency["structuredSearch"] = {"p50": _pct(structured_ms, 0.5), "p95": _pct(structured_ms, 0.95)}
    return {
        "space": {"model": embedder.model, "dimensions": embedder.dimensions, "profile": embedder.profile},
        "indexCoverage": coverage,
        "cases": len(records),
        "semanticErrors": sum(1 for r in records for t in r["timingsMs"] if t["semanticError"]),
        "precisionAt5": {
            "semantic": {
                "combined": mean("precisionAt5", {"semantic"}),
                "structuredOrder": mean("structuredPrecisionAt5", {"semantic"}),
            },
            "hybrid": {
                "combined": mean("precisionAt5", {"hybrid"}),
                "structuredOrder": mean("structuredPrecisionAt5", {"hybrid"}),
            },
            "text": {
                "combined": mean("precisionAt5", {"text"}),
                "structuredOrder": mean("structuredPrecisionAt5", {"text"}),
            },
        },
        "latencyMs": latency,
    }


def report(records: list[dict[str, Any]], summary: dict[str, Any]) -> str:
    lines = ["# G3 — semantic and combined search on R2.2 (real Gemini query embeddings)", ""]
    lines.append(
        f"Space `{summary['space']}`; index coverage: {summary['indexCoverage']['ready']}/"
        f"{summary['indexCoverage']['activeProducts']} active products ready."
    )
    lines.append("")
    lines.append(
        "precision@5 is against a WEAK category label (see the eval file); 'structured order' = the same filters "
        "without a query vector (stable product order)."
    )
    lines.append("")
    lines.append("| kind | combined P@5 | structured-order P@5 |")
    lines.append("|---|---|---|")
    for kind, values in summary["precisionAt5"].items():
        lines.append(f"| {kind} | {values['combined']} | {values['structuredOrder']} |")
    lines.append("")
    lines.append("| latency (ms) | p50 | p95 |")
    lines.append("|---|---|---|")
    for key, values in summary["latencyMs"].items():
        lines.append(f"| {key} | {values['p50']} | {values['p95']} |")
    for r in records:
        lines += ["", f"## {r['id']} ({r['kind']}) — {r['message']}", ""]
        lines.append(
            f"mode `{r['retrievalMode']}`, status `{r['status']}` (structured: `{r['structuredStatus']}`), "
            f"warnings {r['warnings']}, semantic text: {r['semanticQuery']!r}"
        )
        cov = r["coverage"]
        lines.append(
            f"eligible {cov['structuredEligibleProducts']}, indexed {cov['indexedEligibleProducts']}, "
            f"index complete {cov['semanticIndexComplete']}; P@5 combined {r['precisionAt5']} vs structured "
            f"{r['structuredPrecisionAt5']}"
        )
        lines.append("")
        lines.append("| # | combined (distance) | category | | structured order | category |")
        lines.append("|---|---|---|---|---|---|")
        for i in range(max(len(r["combinedTop"]), len(r["structuredTop"]))):
            c = r["combinedTop"][i] if i < len(r["combinedTop"]) else None
            s = r["structuredTop"][i] if i < len(r["structuredTop"]) else None
            cc = f"{c['name']} ({c['distance']})" if c else ""
            lines.append(
                f"| {i + 1} | {cc} | {c['category'] if c else ''} | {'✓' if c and c['relevant'] else ''} | "
                f"{s['name'] if s else ''} | {s['category'] if s else ''} |"
            )
    return "\n".join(lines) + "\n"


def main() -> int:
    truststore.inject_into_ssl()  # same TLS policy as the service; verification is never disabled
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-url", default="http://localhost:5081")
    parser.add_argument("--repeats", type=int, default=2)
    args = parser.parse_args()
    out = asyncio.run(run(args.base_url, args.repeats))
    print(f"results: {out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
