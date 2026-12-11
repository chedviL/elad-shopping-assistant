"""Anthropic adapter, offline (fake client; no network, no cost). Live calls run only in the G0 harness."""

from types import SimpleNamespace

import anthropic
import httpx2
import pytest
from pydantic import ValidationError

from app.core.config import Settings
from app.providers.anthropic_provider import AnthropicLlm, strict_schema
from app.providers.base import ProviderError, ToolResult, ToolSpec
from app.providers.factory import create_providers
from app.providers.gemini import GeminiEmbedder

SCHEMA = {
    "type": "object",
    "properties": {
        "values": {"type": "array", "items": {"type": "string", "maxLength": 240}, "minItems": 1, "maxItems": 20},
        "minimum": {"type": "string", "description": "a property NAMED like a keyword stays"},
        "nested": {"type": "object", "properties": {"x": {"type": "integer", "maximum": 5}}},
    },
    "required": ["values"],
}


def block(kind, **fields):
    return SimpleNamespace(type=kind, **fields)


def message(content, stop_reason="end_turn", **usage):
    u = {"input_tokens": 100, "output_tokens": 20, "cache_read_input_tokens": 900, "cache_creation_input_tokens": 0}
    u.update(usage)
    return SimpleNamespace(
        content=content,
        stop_reason=stop_reason,
        usage=SimpleNamespace(**u, output_tokens_details=SimpleNamespace(thinking_tokens=12)),
    )


class FakeClient:
    def __init__(self, *responses):
        self.requests: list[dict] = []
        self._responses = list(responses)
        self.messages = self

    async def create(self, **request):
        self.requests.append({**request, "messages": list(request["messages"])})
        item = self._responses.pop(0)
        if isinstance(item, Exception):
            raise item
        return item


def llm(client) -> AnthropicLlm:
    return AnthropicLlm("unused", "claude-test", effort="low", client=client)


def test_strict_schema_drops_unsupported_bounds_and_closes_every_object():
    out = strict_schema(SCHEMA)
    assert out["additionalProperties"] is False and out["properties"]["nested"]["additionalProperties"] is False
    values = out["properties"]["values"]
    assert values == {"type": "array", "items": {"type": "string"}, "minItems": 1}
    assert "minimum" in out["properties"]  # property names are data, not keywords
    assert "maximum" not in out["properties"]["nested"]["properties"]["x"]
    assert "maxLength" in SCHEMA["properties"]["values"]["items"]  # the business contract itself is unchanged


async def test_request_uses_strict_tools_adaptive_thinking_and_caches_the_stable_prefix():
    client = FakeClient(message([block("text", text='{"action": "respond", "text": "שלום"}')]))
    turn = await llm(client).start(system="SYS", user_message="היי", tools=[ToolSpec("t", "d", SCHEMA)]).next()

    request = client.requests[0]
    assert request["tools"][0]["strict"] is True and request["tools"][0]["input_schema"]["additionalProperties"] is False
    assert request["tool_choice"]["type"] == "auto"  # forced tool use is not available on current models
    assert request["thinking"] == {"type": "adaptive"} and request["output_config"] == {"effort": "low"}
    assert request["system"][0]["cache_control"] == {"type": "ephemeral"}
    assert turn.text and not turn.tool_calls and turn.finish_reason == "end_turn"
    assert turn.usage.prompt_tokens == 1000 and turn.usage.cache_read_tokens == 900 and turn.usage.thought_tokens == 12


async def test_native_roundtrip_keeps_the_model_turn_verbatim_and_answers_by_call_id():
    thinking = block("thinking", thinking="", signature="sig")
    call = block("tool_use", id="toolu_1", name="search_products", input={"branches": []})
    client = FakeClient(
        message([thinking, call], stop_reason="tool_use"),
        message([block("text", text='{"action": "respond", "text": "נמצאו"}')]),
    )
    conversation = llm(client).start(system="S", user_message="תיק", tools=[ToolSpec("search_products", "d", SCHEMA)])

    first = await conversation.next()
    assert [c.id for c in first.tool_calls] == ["toolu_1"] and first.text is None
    await conversation.next([ToolResult(call=first.tool_calls[0], response={"status": "ok", "items": []})])

    second_request = client.requests[1]["messages"]
    assert second_request[1] == {"role": "assistant", "content": [thinking, call]}  # unchanged, thinking included
    result = second_request[2]["content"][0]
    assert result["type"] == "tool_result" and result["tool_use_id"] == "toolu_1" and '"status": "ok"' in result["content"]


async def test_strict_mode_can_be_limited_to_named_tools():
    client = FakeClient(message([block("text", text="x")]))
    tools = [ToolSpec("a", "d", SCHEMA), ToolSpec("b", "d", SCHEMA)]
    await AnthropicLlm("k", "m", strict_tools="b", client=client).start(system="S", user_message="x", tools=tools).next()
    sent = {t["name"]: t for t in client.requests[0]["tools"]}
    assert "strict" not in sent["a"] and sent["a"]["input_schema"] == SCHEMA  # non-strict tools get the schema as is
    assert sent["b"]["strict"] is True and sent["b"]["input_schema"]["additionalProperties"] is False


async def test_a_tool_call_cut_off_by_max_tokens_is_never_returned():
    call = block("tool_use", id="toolu_2", name="search_products", input={"branc": 1})
    turn = await llm(FakeClient(message([call], stop_reason="max_tokens"))).start(
        system="S", user_message="x", tools=[ToolSpec("search_products", "d", SCHEMA)]
    ).next()
    assert not turn.tool_calls and turn.finish_reason == "max_tokens"


@pytest.mark.parametrize(
    ("status", "error_type", "code"),
    [
        (401, anthropic.AuthenticationError, "auth_failed"),
        (429, anthropic.RateLimitError, "quota_exceeded"),
        (400, anthropic.BadRequestError, "bad_request"),
        (529, anthropic.APIStatusError, "unavailable"),
    ],
)
async def test_errors_map_to_provider_neutral_codes(status, error_type, code):
    response = httpx2.Response(status, request=httpx2.Request("POST", "https://api.anthropic.com/v1/messages"))
    client = FakeClient(error_type("boom", response=response, body=None))
    with pytest.raises(ProviderError) as caught:
        await llm(client).start(system="S", user_message="x", tools=[]).next()
    assert caught.value.code == code


def settings(**values) -> Settings:
    return Settings(_env_file=None, **values)


def test_anthropic_is_an_llm_only_choice_and_needs_its_own_key(monkeypatch):
    for name in ("AI_PROVIDER", "LLM_PROVIDER", "EMBEDDING_PROVIDER", "ANTHROPIC_API_KEY", "GEMINI_API_KEY1"):
        monkeypatch.delenv(name, raising=False)
    with pytest.raises(ValidationError, match="ANTHROPIC_API_KEY"):
        settings(ai_provider="gemini", gemini_api_key1="g", llm_provider="anthropic")
    with pytest.raises(ValidationError):
        settings(ai_provider="gemini", gemini_api_key1="g", embedding_provider="anthropic")  # no embeddings
    with pytest.raises(ValidationError):
        settings(ai_provider="anthropic")  # AI_PROVIDER covers embeddings too

    # LLM from Anthropic, embeddings unchanged (Gemini): switching the LLM never touches the index.
    llm_, embedder = create_providers(
        settings(ai_provider="gemini", gemini_api_key1="g", llm_provider="anthropic", anthropic_api_key="a")
    )
    assert isinstance(llm_, AnthropicLlm) and isinstance(embedder, GeminiEmbedder)


async def test_answer_only_call_keeps_the_tools_declared_but_disallows_calling_them():
    call = block("tool_use", id="toolu_1", name="search_products", input={"branches": []})
    client = FakeClient(message([call], stop_reason="tool_use"), message([block("text", text="{}")]))
    conversation = llm(client).start(system="S", user_message="תיק", tools=[ToolSpec("search_products", "d", SCHEMA)])
    first = await conversation.next()
    await conversation.next([ToolResult(call=first.tool_calls[0], response={"status": "success"})], allow_tools=False)
    assert client.requests[0]["tool_choice"]["type"] == "auto"
    assert client.requests[1]["tool_choice"] == {"type": "none"} and client.requests[1]["tools"]
    assert client.requests[1]["system"] == client.requests[0]["system"]  # the cached prefix is unchanged
