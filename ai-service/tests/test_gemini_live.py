"""Minimal REAL Gemini integration checks. Skipped unless GEMINI_API_KEY is configured.

Run:  uv run pytest -m gemini -v
They consume a little free-tier quota; they are not part of the default fast suite's guarantees.
"""

import pytest

from app.core.config import Settings
from app.providers.base import ToolResult
from app.providers.gemini import GeminiEmbedder, GeminiLlm
from app.tools.registry import LOOKUP_TEST_SKU

pytestmark = pytest.mark.gemini

_settings = Settings()  # reads the real environment / repo-root .env
_key = _settings.gemini_api_key.get_secret_value()
requires_key = pytest.mark.skipif(not _key, reason="GEMINI_API_KEY not set")


@requires_key
async def test_model_requests_the_tool_and_uses_its_result():
    llm = GeminiLlm(_key, _settings.gemini_model, _settings.gemini_timeout_seconds)
    conversation = llm.start(
        system="Answer in Hebrew. For SKU questions you must call lookup_test_sku.",
        user_message="מה המחיר של SKL-001?",
        tools=[LOOKUP_TEST_SKU],
    )

    first = await conversation.next()
    assert first.tool_calls, "model did not request the tool"
    call = first.tool_calls[0]
    assert call.name == "lookup_test_sku"
    assert call.args.get("sku", "").upper() == "SKL-001"

    tool_response = {
        "status": "found",
        "item": {
            "sku": "SKL-001",
            "nameHe": "תיק גב",
            "price": 249.9,
            "currency": "ILS",
            "stockQuantity": 7,
            "inStock": True,
        },
    }
    final = await conversation.next([ToolResult(call=call, response=tool_response)])
    assert final.text and "249" in final.text


@requires_key
async def test_embedding_has_configured_dimensions_and_ranks_related_text_closer():
    embedder = GeminiEmbedder(
        _key,
        _settings.gemini_embedding_model,
        _settings.embedding_dimensions,
        _settings.gemini_timeout_seconds,
    )
    query = await embedder.embed_query("תיק לעבודה עם מקום למחשב")
    bag = await embedder.embed_document("תיק גב שחור עם תא מרופד למחשב נייד")
    scarf = await embedder.embed_document("צעיף חם מצמר אפור לחורף")

    assert len(query) == _settings.embedding_dimensions

    def cosine(a, b):
        dot = sum(x * y for x, y in zip(a, b, strict=True))
        return dot / ((sum(x * x for x in a) ** 0.5) * (sum(y * y for y in b) ** 0.5))

    assert cosine(query, bag) > cosine(query, scarf)
