"""Indexing job and prepare → embed → search flow, against in-memory stand-ins for .NET and the provider."""

from typing import Any

import pytest

from app.clients.dotnet_client import DotnetToolError
from app.indexing.indexer import run_index
from app.providers.base import ProviderError
from app.providers.fake import FakeEmbedder
from app.search.semantic import embedding_space, search_with_semantics


class FakeDotnet:
    """Minimal .NET index/search stand-in: pending documents, compare-and-set on the hash, recorded calls."""

    def __init__(self, documents: list[dict[str, Any]], stale_ids: set[int] | None = None) -> None:
        self.documents = {d["productId"]: d for d in documents}
        self.ready: dict[int, dict[str, Any]] = {}
        self.failed: dict[int, str] = {}
        self.stale_ids = stale_ids or set()
        self.searches: list[dict[str, Any]] = []
        self.preparation: dict[str, Any] = {}

    async def list_pending_documents(self, space, limit, include_failed, correlation_id):
        pending = [
            d
            for pid, d in sorted(self.documents.items())
            if pid not in self.ready and (include_failed or pid not in self.failed)
        ]
        return {
            "space": space,
            "builderVersion": "catalog-doc-v2",
            "remaining": len(pending),
            "documents": pending[:limit],
        }

    async def save_document_embedding(
        self, product_id, content_hash, builder_version, space, vector, correlation_id
    ):
        if product_id in self.stale_ids:
            self.stale_ids.discard(product_id)
            self.documents[product_id] = {**self.documents[product_id], "contentHash": "f" * 64}
            raise DotnetToolError("stale", 409, "stale_index_result")
        assert content_hash == self.documents[product_id]["contentHash"]
        self.ready[product_id] = {"space": space, "vector": vector, "hash": content_hash}

    async def mark_document_failed(self, product_id, content_hash, builder_version, reason, correlation_id):
        self.failed[product_id] = reason

    async def prepare_search(self, envelope, correlation_id):
        return self.preparation

    async def search(self, envelope, correlation_id):
        self.searches.append(envelope)
        return {"status": "success"}


def _doc(pid: int, text: str) -> dict[str, Any]:
    return {
        "productId": pid,
        "productSlug": f"p-{pid}",
        "text": text,
        "contentHash": f"{pid:064x}",
        "builderVersion": "catalog-doc-v2",
    }


class FailingEmbedder(FakeEmbedder):
    def __init__(self, fail_on: dict[str, str]) -> None:
        super().__init__(8)
        self.fail_on = fail_on

    async def embed_document(self, text: str) -> list[float]:
        if text in self.fail_on:
            raise ProviderError("provider failed", code=self.fail_on[text])
        return await super().embed_document(text)

    async def embed_query(self, text: str) -> list[float]:
        if text in self.fail_on:
            raise ProviderError("provider failed", code=self.fail_on[text])
        return await super().embed_query(text)


async def test_every_document_gets_its_own_vector_bound_to_its_hash_and_space() -> None:
    dotnet = FakeDotnet([_doc(i, f"מוצר {i}") for i in range(1, 46)])
    embedder = FakeEmbedder(8)
    report = await run_index(dotnet, embedder, page_size=20)
    assert (report.listed, report.saved, report.failed, report.stopped_reason) == (45, 45, 0, None)
    assert set(dotnet.ready) == set(range(1, 46))
    for pid, stored in dotnet.ready.items():
        assert stored["space"] == {"model": "fake-hash-8", "dimensions": 8, "profile": "hash-bow-v1"}
        assert stored["vector"] == await embedder.embed_document(f"מוצר {pid}")
    assert [s["productSlug"] for s in report.stored] == [f"p-{i}" for i in range(1, 46)]


async def test_stale_result_is_rejected_and_the_document_stays_pending() -> None:
    dotnet = FakeDotnet([_doc(1, "א"), _doc(2, "ב")], stale_ids={2})
    report = await run_index(dotnet, FakeEmbedder(8))
    # The stale attempt is counted; the document is not retried in the same run (no endless loop), it stays
    # pending.
    assert (report.saved, report.stale) == (1, 1)
    assert 2 not in dotnet.ready


async def test_quota_stops_the_run_and_leaves_the_rest_pending() -> None:
    dotnet = FakeDotnet([_doc(1, "א"), _doc(2, "ב"), _doc(3, "ג")])
    report = await run_index(dotnet, FailingEmbedder({"ב": "quota_exceeded"}))
    assert report.stopped_reason == "quota_exceeded"
    assert set(dotnet.ready) == {1}
    assert dotnet.failed == {}  # a quota problem is not the document's fault


async def test_a_rejected_document_is_marked_failed_and_the_run_continues() -> None:
    dotnet = FakeDotnet([_doc(1, "א"), _doc(2, "ב"), _doc(3, "ג")])
    report = await run_index(dotnet, FailingEmbedder({"ב": "bad_request"}))
    assert (report.saved, report.failed, report.stopped_reason) == (2, 1, None)
    assert dotnet.failed == {2: "bad_request"}


async def test_repeated_rejections_are_an_environment_problem_and_mark_nothing_failed() -> None:
    # e.g. TLS verification failing on every call: classified as a rejection, not the documents' fault.
    texts = ["א", "ב", "ג", "ד", "ה"]
    dotnet = FakeDotnet([_doc(i + 1, t) for i, t in enumerate(texts)])
    report = await run_index(dotnet, FailingEmbedder(dict.fromkeys(texts, "bad_request")))
    assert report.stopped_reason == "repeated_provider_rejections:bad_request"
    assert (report.listed, report.saved, report.failed) == (3, 0, 0)
    assert dotnet.failed == {}


def _preparation(embedder, queries: list[dict[str, str]]) -> dict[str, Any]:
    return {
        "semanticQueries": queries,
        "embeddingSpace": embedding_space(embedder),
        "retrievalMode": "hybrid_structured_semantic",
    }


ENVELOPE = {"contractVersion": "1.0", "requestId": "r1", "toolCallId": "t1", "search": {"branches": []}}


async def test_semantic_query_is_embedded_and_sent_with_its_key_and_space() -> None:
    embedder = FakeEmbedder(8)
    dotnet = FakeDotnet([])
    dotnet.preparation = _preparation(
        embedder, [{"queryKey": "q-1", "text": "נוח ליום עבודה", "source": "semantic_query"}]
    )
    outcome = await search_with_semantics(dotnet, embedder, ENVELOPE, "c1")
    sent = dotnet.searches[0]["queryEmbeddings"]
    assert sent == [
        {
            "queryKey": "q-1",
            **embedding_space(embedder),
            "vector": await embedder.embed_query("נוח ליום עבודה"),
        }
    ]
    assert outcome.semantic_error is None
    assert set(outcome.timings_ms) == {"prepare", "embed_query", "search"}


async def test_provider_failure_still_searches_without_a_vector_and_reports_why() -> None:
    embedder = FailingEmbedder({"נוח": "unavailable"})
    dotnet = FakeDotnet([])
    dotnet.preparation = _preparation(
        embedder, [{"queryKey": "q-1", "text": "נוח", "source": "semantic_query"}]
    )
    outcome = await search_with_semantics(dotnet, embedder, ENVELOPE, "c1")
    assert "queryEmbeddings" not in dotnet.searches[0]
    assert outcome.semantic_error == "unavailable"
    assert outcome.result == {"status": "success"}


async def test_a_vector_from_another_space_is_never_sent() -> None:
    embedder = FakeEmbedder(8)
    dotnet = FakeDotnet([])
    other = {"model": "gemini-embedding-2", "dimensions": 768, "profile": "task-prefix-v1"}
    dotnet.preparation = {
        "semanticQueries": [{"queryKey": "q-1", "text": "x", "source": "semantic_query"}],
        "embeddingSpace": other,
    }
    outcome = await search_with_semantics(dotnet, embedder, ENVELOPE, "c1")
    assert "queryEmbeddings" not in dotnet.searches[0]
    assert outcome.semantic_error == "embedding_space_mismatch"


@pytest.mark.parametrize("queries", [[]])
async def test_structured_route_makes_no_embedding_call(queries) -> None:
    embedder = FailingEmbedder({})
    dotnet = FakeDotnet([])
    dotnet.preparation = _preparation(embedder, queries)
    outcome = await search_with_semantics(dotnet, embedder, ENVELOPE, "c1")
    assert "embed_query" not in outcome.timings_ms
    assert "queryEmbeddings" not in dotnet.searches[0]


def test_eval_file_texts_match_the_net_derivation() -> None:
    from app.indexing.__main__ import query_texts

    data = {
        "cases": [
            {"semanticQuery": "  נוח ליום עבודה ", "must": [{"field": "text", "values": ["x"]}]},
            {
                "semanticQuery": None,
                "must": [
                    {"field": "category", "values": ["bags"]},
                    {"field": "text", "values": [" מתאים לטיסות "]},
                ],
            },
            {"semanticQuery": None, "must": [{"field": "category", "values": ["bags"]}]},
        ]
    }
    assert query_texts(data) == ["נוח ליום עבודה", "מתאים לטיסות"]
    assert query_texts(["a", "b"]) == ["a", "b"]
