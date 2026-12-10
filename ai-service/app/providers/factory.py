"""Builds the configured AI providers. The choice is explicit (AI_PROVIDER) — never inferred, and never a
silent fallback: if Gemini is configured and fails, requests fail with a clear error code.

The chat model and the embedding model are chosen separately (LLM_PROVIDER / EMBEDDING_PROVIDER, both
defaulting to AI_PROVIDER): changing the LLM never changes the embedding space, so it never forces a reindex.
Anthropic is chat-only (LLM_PROVIDER=anthropic); it has no embedding builder.

Adding a provider: implement LlmProvider and/or EmbeddingProvider (app/providers/base.py), add a builder
below and its name to AiProviderName (app/core/config.py). The orchestrator and business logic do not change.
"""

from collections.abc import Callable
from functools import cache

from app.core.config import Settings
from app.providers.anthropic_provider import AnthropicLlm
from app.providers.base import EmbeddingProvider, LlmProvider
from app.providers.fake import FakeEmbedder, FakeLlm
from app.providers.gemini import GeminiEmbedder, GeminiLlm
from app.providers.gemini_keys import GeminiKeyPool, RetryPolicy

Providers = tuple[LlmProvider, EmbeddingProvider]


def _gemini_pool(settings: Settings) -> GeminiKeyPool:
    return GeminiKeyPool(
        settings.gemini_keys(),
        settings.gemini_timeout_seconds,
        RetryPolicy(
            max_attempts=settings.gemini_max_attempts,
            retry_budget_seconds=settings.gemini_retry_budget_seconds,
            backoff_initial_seconds=settings.gemini_backoff_initial_seconds,
            backoff_max_seconds=settings.gemini_backoff_max_seconds,
            rejected_key_cooldown_seconds=settings.gemini_rejected_key_cooldown_seconds,
        ),
    )


# Fake = deterministic, offline. Only when chosen explicitly (tests, local runs).
_LLM_BUILDERS: dict[str, Callable[[Settings, Callable[[], GeminiKeyPool]], LlmProvider]] = {
    "fake": lambda s, pool: FakeLlm(),
    "gemini": lambda s, pool: GeminiLlm(pool(), s.gemini_model, s.gemini_function_calling_mode),
    "anthropic": lambda s, pool: AnthropicLlm(
        s.anthropic_api_key.get_secret_value(),
        s.anthropic_model,
        effort=s.anthropic_effort,
        max_tokens=s.anthropic_max_tokens,
        timeout_seconds=s.anthropic_timeout_seconds,
        max_retries=s.anthropic_max_retries,
        strict_tools=s.anthropic_strict_tools,
    ),
}
_EMBEDDING_BUILDERS: dict[str, Callable[[Settings, Callable[[], GeminiKeyPool]], EmbeddingProvider]] = {
    "fake": lambda s, pool: FakeEmbedder(s.embedding_dimensions),
    "gemini": lambda s, pool: GeminiEmbedder(pool(), s.gemini_embedding_model, s.embedding_dimensions),
}


def create_providers(settings: Settings) -> Providers:
    # One Gemini key pool when both roles use Gemini: same keys, same failover and retry rules.
    pool = cache(lambda: _gemini_pool(settings))
    return (
        _LLM_BUILDERS[settings.effective_llm_provider](settings, pool),
        _EMBEDDING_BUILDERS[settings.effective_embedding_provider](settings, pool),
    )
