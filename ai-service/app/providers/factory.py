from app.core.config import Settings
from app.providers.base import EmbeddingProvider, LlmProvider
from app.providers.fake import FakeEmbedder, FakeLlm
from app.providers.gemini import GeminiEmbedder, GeminiLlm


def create_providers(settings: Settings) -> tuple[LlmProvider, EmbeddingProvider]:
    if settings.resolved_provider() == "fake":
        return FakeLlm(), FakeEmbedder(settings.embedding_dimensions)

    api_key = settings.gemini_api_key.get_secret_value()
    if not api_key:
        raise RuntimeError("LLM_PROVIDER=gemini requires GEMINI_API_KEY")
    return (
        GeminiLlm(api_key, settings.gemini_model, settings.gemini_timeout_seconds),
        GeminiEmbedder(
            api_key,
            settings.gemini_embedding_model,
            settings.embedding_dimensions,
            settings.gemini_timeout_seconds,
        ),
    )
