"""AI_PROVIDER is explicit: no default, no inference from keys, no silent fallback to Fake."""

import pytest
from google.genai import errors
from pydantic import ValidationError

from app.core.config import Settings
from app.providers.factory import create_providers
from app.providers.fake import FakeLlm
from app.providers.gemini import GeminiEmbedder, GeminiLlm
from app.providers.gemini_keys import GeminiKeyPool, RetryPolicy
from tests.conftest import AUTH, client_for


@pytest.fixture(autouse=True)
def clean_environment(monkeypatch):
    """The developer's shell may hold real values; these tests must see only what they pass."""
    providers = ["AI_PROVIDER", "LLM_PROVIDER", "EMBEDDING_PROVIDER"]
    for name in [*providers, *(f"GEMINI_API_KEY{i}" for i in range(1, 6))]:
        monkeypatch.delenv(name, raising=False)


def settings(**values) -> Settings:
    return Settings(_env_file=None, **values)


def test_ai_provider_is_required():
    with pytest.raises(ValidationError, match="ai_provider"):
        settings()


def test_the_old_implicit_auto_mode_is_rejected():
    with pytest.raises(ValidationError):
        settings(ai_provider="auto", gemini_api_key1="k")


def test_gemini_without_any_key_fails_at_startup_instead_of_falling_back_to_fake():
    with pytest.raises(ValidationError, match="GEMINI_API_KEY1"):
        settings(ai_provider="gemini")


def test_fake_must_be_chosen_explicitly_and_then_needs_no_key():
    llm, embedder = create_providers(settings(ai_provider="fake"))
    assert isinstance(llm, FakeLlm) and embedder.name == "fake"


def test_llm_and_embedding_providers_default_to_ai_provider_and_can_be_chosen_separately():
    llm, embedder = create_providers(settings(ai_provider="gemini", gemini_api_key1="k"))
    assert isinstance(llm, GeminiLlm) and isinstance(embedder, GeminiEmbedder)  # existing .env keeps working

    # Switching only the chat model keeps the embedding provider (and so the index) unchanged.
    llm, embedder = create_providers(settings(ai_provider="gemini", llm_provider="fake", gemini_api_key1="k"))
    assert isinstance(llm, FakeLlm) and isinstance(embedder, GeminiEmbedder)

    llm, embedder = create_providers(settings(ai_provider="fake", llm_provider="", embedding_provider=" "))
    assert isinstance(llm, FakeLlm) and embedder.name == "fake"  # blank (as in .env.example) = AI_PROVIDER

    llm, embedder = create_providers(settings(ai_provider="fake", llm_provider="gemini", gemini_api_key1="k"))
    assert isinstance(llm, GeminiLlm) and embedder.name == "fake"


def test_a_gemini_role_still_needs_a_key_and_unknown_role_providers_are_rejected():
    with pytest.raises(ValidationError, match="GEMINI_API_KEY1"):
        settings(ai_provider="fake", embedding_provider="gemini")
    with pytest.raises(ValidationError):
        settings(ai_provider="fake", llm_provider="anthropic")  # not built yet: rejected, never a fallback


def test_gemini_keys_keep_priority_order_and_allow_gaps():
    s = settings(ai_provider="gemini", gemini_api_key2="second", gemini_api_key4="fourth")
    assert [label for label, _ in s.gemini_keys()] == ["key2", "key4"]

    llm, embedder = create_providers(s)  # builds clients only; no network call
    assert isinstance(llm, GeminiLlm) and isinstance(embedder, GeminiEmbedder)


def test_a_failing_gemini_is_reported_as_an_error_never_answered_by_fake():
    def quota_client(_value, _timeout):
        class Models:
            async def generate_content(self, **_):
                raise errors.ClientError(429, {"error": {"code": 429, "status": "RESOURCE_EXHAUSTED"}})

        class Aio:
            models = Models()

        class Client:
            aio = Aio()

        return Client()

    pool = GeminiKeyPool([("key1", "a"), ("key2", "b")], 15, RetryPolicy(), client_factory=quota_client)
    llm = GeminiLlm(pool, "gemini-test")

    with client_for(llm=llm) as c:
        response = c.post("/internal/skeleton/run", json={"message": "SKL-001?"}, headers=AUTH)

    assert response.status_code == 502
    assert response.json()["code"] == "llm_quota_exceeded"


def test_configuration_errors_never_echo_secret_values():
    with pytest.raises(ValidationError) as info:
        settings(ai_provider="gemini", ai_service_token="TOKEN-MUST-NOT-LEAK", gemini_model="x")
    assert "TOKEN-MUST-NOT-LEAK" not in str(info.value)

    with pytest.raises(ValidationError) as info:
        settings(ai_provider="not-a-provider", gemini_api_key1="KEY-MUST-NOT-LEAK")
    assert "KEY-MUST-NOT-LEAK" not in str(info.value)


async def test_gemini_sends_the_configured_function_calling_mode_and_reports_usage():
    from google.genai import types

    from app.providers.base import ToolSpec

    seen = {}

    def client_factory(_value, _timeout):
        class Models:
            async def generate_content(self, *, model, contents, config):
                seen["mode"] = config.tool_config.function_calling_config.mode
                return types.GenerateContentResponse(
                    candidates=[
                        types.Candidate(
                            content=types.Content(role="model", parts=[]),
                            finish_reason=types.FinishReason.MALFORMED_FUNCTION_CALL,
                        )
                    ],
                    usage_metadata=types.GenerateContentResponseUsageMetadata(
                        prompt_token_count=100, candidates_token_count=0, total_token_count=100
                    ),
                )

        class Aio:
            models = Models()

        class Client:
            aio = Aio()

        return Client()

    pool = GeminiKeyPool([("key1", "a")], 15, RetryPolicy(), client_factory=client_factory)
    llm = GeminiLlm(pool, "gemini-test", "validated")
    tool = ToolSpec(name="t", description="d", parameters={"type": "object", "properties": {}})
    turn = await llm.start(system="s", user_message="m", tools=[tool]).next()

    assert seen["mode"] == types.FunctionCallingConfigMode.VALIDATED
    assert turn.text is None and not turn.tool_calls  # an empty turn, visible as such to the caller
    assert turn.finish_reason == "MALFORMED_FUNCTION_CALL"
    assert turn.usage.prompt_tokens == 100
