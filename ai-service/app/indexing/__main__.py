"""Indexing CLI (explicit job; never part of a chat request).

  uv run python -m app.indexing coverage  --base-url http://localhost:5081
  uv run python -m app.indexing index     --base-url http://localhost:5081 [--export FILE] [--include-failed]
  uv run python -m app.indexing embed-queries --input queries.json --output FILE

The provider is the configured EMBEDDING_PROVIDER (explicit; no silent fallback). `--export` and
`embed-queries` write vectors to a LOCAL file (e.g. catalog-data/embeddings/, git-ignored) so the .NET
integration tests can run on real vectors without network access; every vector is stored with its space and
document hash, never reused across versions.
"""

import argparse
import asyncio
import json
import sys
from pathlib import Path
from typing import Any

import truststore

from app.clients.dotnet_client import DotnetToolsClient, create_http_client
from app.core.config import get_settings
from app.indexing.indexer import run_index
from app.providers.base import EmbeddingProvider
from app.providers.factory import create_providers
from app.search.semantic import embedding_space


def _embedder() -> EmbeddingProvider:
    return create_providers(get_settings())[1]


def _client(base_url: str | None) -> tuple[Any, DotnetToolsClient]:
    settings = get_settings()
    http = create_http_client(
        base_url or settings.dotnet_base_url,
        settings.tools_service_token.get_secret_value(),
        settings.dotnet_timeout_seconds,
    )
    return http, DotnetToolsClient(http)


def _merge_file(
    path: Path, space: dict[str, Any], key: str, items: list[dict[str, Any]], section: str
) -> int:
    """Merges items into a vectors file of the SAME space (another space is refused, never mixed)."""
    data: dict[str, Any] = {"space": space, section: []}
    if path.exists():
        data = json.loads(path.read_text(encoding="utf-8"))
        if data.get("space") != space:
            raise SystemExit(f"{path} holds vectors of another space {data.get('space')}; use a new file.")
    merged = {item[key]: item for item in data[section]}
    merged.update({item[key]: item for item in items})
    data[section] = sorted(merged.values(), key=lambda i: i[key])
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
    return len(data[section])


async def _coverage(args: argparse.Namespace) -> int:
    http, client = _client(args.base_url)
    async with http:
        print(json.dumps(await client.index_coverage("index-cli"), ensure_ascii=False, indent=2))
    return 0


async def _index(args: argparse.Namespace) -> int:
    embedder = _embedder()
    http, client = _client(args.base_url)
    async with http:
        before = await client.index_coverage("index-cli")
        report = await run_index(
            client,
            embedder,
            page_size=args.page_size,
            include_failed=args.include_failed,
            max_documents=args.max_documents,
        )
        after = await client.index_coverage("index-cli")
    embed = sorted(report.embed_ms)
    summary = {
        "space": report.space,
        "listed": report.listed,
        "saved": report.saved,
        "stale": report.stale,
        "failed": report.failed,
        "stoppedReason": report.stopped_reason,
        "seconds": report.seconds,
        "embedMsMedian": embed[len(embed) // 2] if embed else None,
        "embedMsMax": embed[-1] if embed else None,
        "coverageBefore": before,
        "coverageAfter": after,
    }
    print(json.dumps(summary, ensure_ascii=False, indent=2))
    if args.export and report.stored:
        total = _merge_file(Path(args.export), report.space, "productSlug", report.stored, "documents")
        print(f"exported {len(report.stored)} vectors ({total} in file) to {args.export}")
    return 0 if report.stopped_reason is None and report.failed == 0 else 1


async def _embed_queries(args: argparse.Namespace) -> int:
    embedder = _embedder()
    texts: list[str] = args.texts
    items = [{"text": text, "vector": await embedder.embed_query(text)} for text in dict.fromkeys(texts)]
    total = _merge_file(Path(args.output), embedding_space(embedder), "text", items, "queries")
    print(f"embedded {len(items)} queries ({total} in file) into {args.output}")
    return 0


def query_texts(data: Any) -> list[str]:
    """A list of texts, or an eval file ({"cases": [...]}) giving the residual semantic text of each case
    exactly as .NET derives it: the trimmed semanticQuery, else the text requirements joined by " ; "."""
    if isinstance(data, list):
        return [str(t) for t in data]
    texts = []
    for case in data["cases"]:
        if case.get("semanticQuery"):
            texts.append(case["semanticQuery"].strip())
        else:
            values = [v.strip() for c in case["must"] if c["field"] == "text" for v in c["values"]]
            texts.append(" ; ".join(dict.fromkeys(v for v in values if v)))
    return [t for t in texts if t]


def main(argv: list[str] | None = None) -> int:
    # Same TLS policy as the service (app/main.py): verify against the OS trust store. Never disables checks.
    truststore.inject_into_ssl()
    parser = argparse.ArgumentParser(prog="python -m app.indexing")
    sub = parser.add_subparsers(dest="command", required=True)
    coverage = sub.add_parser("coverage")
    coverage.add_argument("--base-url")
    index = sub.add_parser("index")
    index.add_argument("--base-url")
    index.add_argument("--export")
    index.add_argument("--include-failed", action="store_true")
    index.add_argument("--page-size", type=int, default=20)
    index.add_argument("--max-documents", type=int)
    queries = sub.add_parser("embed-queries")
    queries.add_argument("--input", required=True)
    queries.add_argument("--output", required=True)
    args = parser.parse_args(argv)
    if args.command == "embed-queries":
        # Read before the event loop starts (no blocking file I/O inside async code).
        args.texts = query_texts(json.loads(Path(args.input).read_text(encoding="utf-8")))
    handler = {"coverage": _coverage, "index": _index, "embed-queries": _embed_queries}[args.command]
    return asyncio.run(handler(args))


if __name__ == "__main__":
    sys.exit(main())
