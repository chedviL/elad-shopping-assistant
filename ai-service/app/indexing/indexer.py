"""Catalog indexing job (spec §11.1): .NET lists documents that need a vector, the embedding provider
computes one per document, .NET stores it with compare-and-set on the content hash and builder version.

Runs as an explicit job (CLI), never inside a chat request. Calls are sequential: one document → one
embedding call → one store call, so a vector can never be attached to the wrong product, and the provider's
rate limits are respected (quota is never worked around; a quota, auth or availability failure STOPS the run
and leaves the rest pending).

A provider rejection that looks document-specific is only blamed on the document once the provider has been
seen working in the same run; several consecutive rejections mean an environment problem (e.g. TLS or a bad
configuration), so the run stops and NOTHING is marked failed.
"""

import time
import uuid
from dataclasses import dataclass, field
from typing import Any

from app.clients.dotnet_client import DotnetToolError, DotnetToolsClient
from app.providers.base import EmbeddingProvider, ProviderError
from app.search.semantic import embedding_space

# Possibly document-specific provider failures (retrying the same input cannot help).
_DOCUMENT_FAILURES = {"bad_request", "invalid_response"}
# This many rejections in a row, with no success in between, stop the run as an environment problem.
MAX_CONSECUTIVE_REJECTIONS = 3


@dataclass
class IndexReport:
    space: dict[str, Any]
    listed: int = 0
    saved: int = 0
    stale: int = 0
    failed: int = 0
    stopped_reason: str | None = None
    seconds: float = 0.0
    embed_ms: list[float] = field(default_factory=list)
    # Vectors stored in this run, for reuse in offline tests (slug + content hash bind a vector to one
    # document version).
    stored: list[dict[str, Any]] = field(default_factory=list)


@dataclass
class _Run:
    client: DotnetToolsClient
    embedder: EmbeddingProvider
    space: dict[str, Any]
    run_id: str
    report: IndexReport
    # Rejected documents not yet blamed: (productId, contentHash, builderVersion, code).
    suspects: list[tuple[int, str, str, str]] = field(default_factory=list)


async def run_index(
    client: DotnetToolsClient,
    embedder: EmbeddingProvider,
    *,
    page_size: int = 20,
    include_failed: bool = False,
    max_documents: int | None = None,
) -> IndexReport:
    space = embedding_space(embedder)
    run = _Run(client, embedder, space, f"index-{uuid.uuid4().hex[:8]}", IndexReport(space=space))
    started = time.perf_counter()
    attempted: set[int] = set()

    while run.report.stopped_reason is None and (max_documents is None or run.report.listed < max_documents):
        page = await client.list_pending_documents(space, page_size, include_failed, run.run_id)
        documents = [d for d in page["documents"] if d["productId"] not in attempted]
        if not documents:
            break  # done, or only documents this run already tried (no endless loop on a stuck document)
        for document in documents:
            if max_documents is not None and run.report.listed >= max_documents:
                break
            attempted.add(document["productId"])
            run.report.listed += 1
            if not await _index_one(run, document):
                break

    # Suspects are blamed only if the provider demonstrably worked in this run.
    if run.report.stopped_reason is None and run.report.saved > 0:
        await _blame_suspects(run)
    run.report.seconds = round(time.perf_counter() - started, 1)
    return run.report


async def _index_one(run: _Run, document: dict[str, Any]) -> bool:
    """Returns False when the whole run must stop."""
    report = run.report
    product_id = document["productId"]
    content_hash, builder = document["contentHash"], document["builderVersion"]
    call_started = time.perf_counter()
    try:
        vector = await run.embedder.embed_document(document["text"])
    except ProviderError as ex:
        if ex.code not in _DOCUMENT_FAILURES:
            report.stopped_reason = ex.code  # quota / auth / unavailable: stop; the rest stays pending
            return False
        run.suspects.append((product_id, content_hash, builder, ex.code))
        if len(run.suspects) >= MAX_CONSECUTIVE_REJECTIONS:
            report.stopped_reason = f"repeated_provider_rejections:{ex.code}"
            return False
        return True
    report.embed_ms.append(round((time.perf_counter() - call_started) * 1000, 1))

    try:
        await run.client.save_document_embedding(
            product_id, content_hash, builder, run.space, vector, run.run_id
        )
    except DotnetToolError as ex:
        if ex.status_code == 409 and ex.code == "stale_index_result":
            report.stale += 1  # the product changed meanwhile; it is listed again with its new content
            return True
        raise
    report.saved += 1
    report.stored.append(
        {
            "productSlug": document["productSlug"],
            "contentHash": content_hash,
            "builderVersion": builder,
            "vector": vector,
        }
    )
    await _blame_suspects(run)  # the provider works, so earlier rejections were about those documents
    return True


async def _blame_suspects(run: _Run) -> None:
    for product_id, content_hash, builder, code in run.suspects:
        await run.client.mark_document_failed(product_id, content_hash, builder, code, run.run_id)
        run.report.failed += 1
    run.suspects.clear()
