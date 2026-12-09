"""Builds the configured AI providers. The choice is explicit (AI_PROVIDER) — never inferred, and never a
silent fallback: if Gemini is configured and fails, requests fail with a clear error code.

Adding a provider: implement LlmProvider/EmbeddingProvider (app/providers/base.py), add a builder here and
its name to AiProviderName (app/core/config.py). The orchestrator and business logic do not change.
"""

from collections.abc import Callable

from app.core.config import Settings
from app.providers.base import EmbeddingProvider, LlmProvider
from app.providers.fake import FakeEmbedder, FakeLlm
from app.providers.gemini import GeminiEmbedder, GeminiLlm
from app.providers.gemini_keys import GeminiKeyPool, RetryPolicy

Providers = tuple[LlmProvider, EmbeddingProvider]


def _fake(settings: Settings) -> Providers:
    # Deterministic, offline. Only when AI_PROVIDER=fake is set explicitly (tests, local runs).
    return FakeLlm(), FakeEmbedder(settings.embedding_dimensions)


def _gemini(settings: Settings) -> Providers:
    pool = GeminiKeyPool(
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
    # One pool for chat and embeddings: same keys, same failover and retry rules.
    return (
        GeminiLlm(pool, settings.gemini_model),
        GeminiEmbedder(pool, settings.gemini_embedding_model, settings.embedding_dimensions),
    )


_BUILDERS: dict[str, Callable[[Settings], Providers]] = {"gemini": _gemini, "fake": _fake}


def create_providers(settings: Settings) -> Providers:
    return _BUILDERS[settings.ai_provider](settings)
