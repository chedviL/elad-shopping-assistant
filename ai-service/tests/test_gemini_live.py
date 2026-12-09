"""Minimal REAL Gemini integration checks. Skipped unless AI_PROVIDER=gemini and GEMINI_API_KEY1 are set.

Run:  uv run pytest -m gemini -v
They consume a little free-tier quota; they are not part of the default fast suite's guarantees.
"""

import logging

import pytest
from pydantic import SecretStr, ValidationError

from app.core.config import Settings
from app.providers.base import ToolResult
from app.providers.factory import create_providers
from app.tools.registry import LOOKUP_TEST_SKU

pytestmark = pytest.mark.gemini


def _live_settings() -> Settings | None:
    """Real environment / repo-root .env. None (=skip) unless AI_PROVIDER=gemini with at least one key."""
    try:
        settings = Settings()  # type: ignore[call-arg]
    except ValidationError:
        return None
    return settings if settings.ai_provider == "gemini" else None


_settings = _live_settings()
requires_key = pytest.mark.skipif(_settings is None, reason="AI_PROVIDER=gemini with GEMINI_API_KEY1 not set")


@requires_key
async def test_model_requests_the_tool_and_uses_its_result():
    llm, _ = create_providers(_settings)  # the real production path: key pool, retries, failover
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
    _, embedder = create_providers(_settings)
    query = await embedder.embed_query("תיק לעבודה עם מקום למחשב")
    bag = await embedder.embed_document("תיק גב שחור עם תא מרופד למחשב נייד")
    scarf = await embedder.embed_document("צעיף חם מצמר אפור לחורף")

    assert len(query) == _settings.embedding_dimensions

    def cosine(a, b):
        dot = sum(x * y for x, y in zip(a, b, strict=True))
        return dot / ((sum(x * x for x in a) ** 0.5) * (sum(y * y for y in b) ** 0.5))

    assert cosine(query, bag) > cosine(query, scarf)


@requires_key
async def test_real_invalid_primary_key_is_classified_as_rejected_and_fails_over(caplog):
    """Checks the key assumption of the failover policy against Google's REAL answer to a bad key."""
    real_keys = _settings.gemini_keys()
    settings = _settings.model_copy(
        update={
            "gemini_api_key1": SecretStr("AQ.invalid-key-for-failover-test"),
            "gemini_api_key2": SecretStr(real_keys[0][1]),
        }
    )
    _, embedder = create_providers(settings)

    with caplog.at_level(logging.INFO, logger="app.providers.gemini_keys"):
        vector = await embedder.embed_query("בדיקת מעבר למפתח גיבוי")

    assert len(vector) == settings.embedding_dimensions
    assert "key=key1 attempt=1 failed kind=key_rejected" in caplog.text
    assert "key=key2 attempt=1 ok" in caplog.text
    assert real_keys[0][1] not in caplog.text
