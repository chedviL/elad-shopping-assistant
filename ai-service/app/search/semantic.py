"""Search with an optional semantic query (spec §6.5, §11.2): prepare → embed the residual query → search.

.NET decides the route and the exact text to embed; Python only computes the vector. If the embedding provider
fails, or the configured embedder is in another space than the index, the search still runs WITHOUT a vector:
.NET returns the structured result and says that semantic ranking was unavailable. A provider failure never
becomes an empty result.
"""

import time
from dataclasses import dataclass, field
from typing import Any

from app.clients.dotnet_client import DotnetToolsClient
from app.providers.base import EmbeddingProvider, ProviderError


def embedding_space(embedder: EmbeddingProvider) -> dict[str, Any]:
    return {"model": embedder.model, "dimensions": embedder.dimensions, "profile": embedder.profile}


@dataclass
class SemanticSearchOutcome:
    preparation: dict[str, Any]
    result: dict[str, Any]
    # None when no semantic query was needed or the vector was sent; otherwise a provider-neutral reason.
    semantic_error: str | None = None
    timings_ms: dict[str, float] = field(default_factory=dict)


async def search_with_semantics(
    client: DotnetToolsClient, embedder: EmbeddingProvider, envelope: dict[str, Any], correlation_id: str
) -> SemanticSearchOutcome:
    timings: dict[str, float] = {}
    started = time.perf_counter()
    preparation = await client.prepare_search(envelope, correlation_id)
    timings["prepare"] = _ms(started)

    query_embeddings: list[dict[str, Any]] = []
    semantic_error: str | None = None
    queries = preparation["semanticQueries"]
    if queries:
        expected = preparation["embeddingSpace"]
        if embedding_space(embedder) != expected:
            # Never send a vector from another space: it would be compared with incomparable document vectors.
            semantic_error = "embedding_space_mismatch"
        else:
            query = queries[0]  # P0: one semantic query per search
            started = time.perf_counter()
            try:
                vector = await embedder.embed_query(query["text"])
                query_embeddings.append({"queryKey": query["queryKey"], **expected, "vector": vector})
            except ProviderError as ex:
                semantic_error = ex.code
            timings["embed_query"] = _ms(started)

    started = time.perf_counter()
    body = {**envelope, "queryEmbeddings": query_embeddings} if query_embeddings else envelope
    result = await client.search(body, correlation_id)
    timings["search"] = _ms(started)
    return SemanticSearchOutcome(preparation, result, semantic_error, timings)


def _ms(started: float) -> float:
    return round((time.perf_counter() - started) * 1000, 1)
