import math

from app.providers.fake import FakeEmbedder


def _cosine_distance(a: list[float], b: list[float]) -> float:
    return 1 - sum(x * y for x, y in zip(a, b, strict=True))


async def test_vectors_are_deterministic_normalized_and_sized():
    embedder = FakeEmbedder(768)
    first = await embedder.embed_query("תיק גב שחור")
    second = await embedder.embed_query("תיק גב שחור")

    assert first == second
    assert len(first) == 768
    assert math.isclose(math.sqrt(sum(v * v for v in first)), 1.0, rel_tol=1e-9)


async def test_shared_words_are_closer_than_unrelated_text():
    embedder = FakeEmbedder(768)
    query = await embedder.embed_query("תיק שחור")
    related = await embedder.embed_document("תיק גב שחור לעבודה")
    unrelated = await embedder.embed_document("צעיף צמר אפור")

    assert _cosine_distance(query, related) < _cosine_distance(query, unrelated)


async def test_empty_text_still_yields_a_valid_vector():
    vector = await FakeEmbedder(768).embed_query("   ")
    assert any(v != 0 for v in vector)
