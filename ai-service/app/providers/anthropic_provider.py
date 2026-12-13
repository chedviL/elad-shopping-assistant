"""Anthropic (Claude) chat implementation of LlmProvider — LLM only; embeddings stay with EMBEDDING_PROVIDER.

Provider-specific choices live here, not in the business contract:
- Tools are sent with `strict: true` (arguments constrained to the declared JSON Schema). The API's strict
  mode does not support some JSON Schema keywords (length/size/number bounds); they are removed from the copy
  sent to Anthropic only. The server-side validation still enforces the full contract.
- The model's turn is kept verbatim (thinking + tool_use blocks): the API requires it for the next call.
- The stable prefix (tools + system prompt) is marked for prompt caching: same output, lower cost/latency.
- Errors map to the provider-neutral ProviderError codes. Retries are the SDK's own, bounded (429 honours the
  server's retry-after; nothing switches keys or bypasses a quota).
"""

import json
from typing import Any

import anthropic

from app.providers.base import LlmTurn, LlmUsage, ProviderError, ToolCall, ToolResult, ToolSpec

# JSON Schema keywords strict tool use rejects (Anthropic structured-outputs limitations).
_STRICT_UNSUPPORTED = {
    "minLength", "maxLength", "maxItems", "minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum",
    "multipleOf", "uniqueItems", "minProperties", "maxProperties",
}  # fmt: skip


def strict_schema(schema: Any) -> Any:
    """Copy of `schema` accepted by strict tool use: unsupported bounds removed, every object closed."""
    if isinstance(schema, list):
        return [strict_schema(item) for item in schema]
    if not isinstance(schema, dict):
        return schema
    out = {}
    for key, value in schema.items():
        if key in _STRICT_UNSUPPORTED or (key == "minItems" and value not in (0, 1)):
            continue
        if key == "properties":  # property names are data, not keywords (a property may be called "minimum")
            out[key] = {name: strict_schema(sub) for name, sub in value.items()}
        else:
            out[key] = strict_schema(value)
    if out.get("type") == "object":
        out["additionalProperties"] = False
    return out


def _error(ex: Exception) -> ProviderError:
    if isinstance(ex, (anthropic.AuthenticationError, anthropic.PermissionDeniedError)):
        return ProviderError("Anthropic rejected the API key", code="auth_failed")
    if isinstance(ex, anthropic.RateLimitError):
        return ProviderError("Anthropic rate limit or quota reached", code="quota_exceeded")
    if isinstance(ex, anthropic.BadRequestError):
        return ProviderError(f"Anthropic rejected the request: {ex.message}", code="bad_request")
    if isinstance(ex, anthropic.APIStatusError):
        if ex.status_code >= 500:
            return ProviderError(f"Anthropic unavailable ({ex.status_code})", code="unavailable")
        return ProviderError(f"Anthropic request failed ({ex.status_code})", code="bad_request")
    return ProviderError("Anthropic unreachable (network or timeout)", code="unavailable")


class AnthropicLlm:
    name = "anthropic"

    def __init__(
        self,
        api_key: str,
        model: str,
        *,
        effort: str = "low",
        max_tokens: int = 4096,
        timeout_seconds: float = 30.0,
        max_retries: int = 2,
        strict_tools: str = "all",
        client: Any = None,
    ) -> None:
        self.model = model
        self._client = client or anthropic.AsyncAnthropic(
            api_key=api_key, timeout=timeout_seconds, max_retries=max_retries
        )
        self._effort = effort
        self._max_tokens = max_tokens
        # "all" | "none" | comma-separated tool names
        self._strict = strict_tools.strip()

    def start(
        self, *, system: str, user_message: str, tools: list[ToolSpec], response_schema: dict | None = None
    ) -> "AnthropicConversation":
        names = {n.strip() for n in self._strict.split(",") if n.strip()}
        strict = {t.name for t in tools if self._strict == "all" or t.name in names}
        tool_params = [
            {
                "name": t.name,
                "description": t.description,
                "input_schema": strict_schema(t.parameters) if t.name in strict else t.parameters,
                **({"strict": True} if t.name in strict else {}),
            }
            for t in tools
        ]
        request = {
            "model": self.model,
            "max_tokens": self._max_tokens,
            # Cache breakpoint on the system prompt caches tools + system (render order tools -> system).
            "system": [{"type": "text", "text": system, "cache_control": {"type": "ephemeral"}}],
            "thinking": {"type": "adaptive"},
            "output_config": {
                "effort": self._effort,
                # Structured output frames only the final text reply; tool calls are unaffected, and free
                # string fields (the Hebrew text) keep their wording free.
                **(
                    {"format": {"type": "json_schema", "schema": strict_schema(response_schema)}}
                    if response_schema
                    else {}
                ),
            },
            # At most one tool call per model turn: the orchestrator decides step by step.
            **(
                {"tools": tool_params, "tool_choice": {"type": "auto", "disable_parallel_tool_use": True}}
                if tools
                else {}
            ),
        }
        return AnthropicConversation(self._client, request, user_message)


class AnthropicConversation:
    def __init__(self, client: Any, request: dict[str, Any], user_message: str) -> None:
        self._client = client
        self._request = request
        self._messages: list[dict[str, Any]] = [{"role": "user", "content": user_message}]

    async def next(
        self,
        tool_results: list[ToolResult] | None = None,
        *,
        allow_tools: bool = True,
        note: str | None = None,
    ) -> LlmTurn:
        if note:
            self._messages.append({"role": "user", "content": note})
        if tool_results:
            self._messages.append(
                {
                    "role": "user",
                    "content": [
                        {
                            "type": "tool_result",
                            "tool_use_id": r.call.id,
                            "content": json.dumps(r.response, ensure_ascii=False),
                        }
                        for r in tool_results
                    ],
                }
            )
        try:
            request = self._request
            if not allow_tools and "tools" in request:
                # Tools stay declared (the history has tool_use blocks); the model must answer now.
                request = {**request, "tool_choice": {"type": "none"}}
            response = await self._client.messages.create(**request, messages=self._messages)
        except anthropic.APIError as ex:
            raise _error(ex) from ex

        # Keep the model's turn verbatim (thinking blocks included): the next call sends it back unchanged.
        self._messages.append({"role": "assistant", "content": response.content})

        complete = response.stop_reason != "max_tokens"  # a cut-off tool input must never be executed
        calls = [
            ToolCall(name=b.name, args=dict(b.input or {}), id=b.id)
            for b in response.content
            if b.type == "tool_use" and complete
        ]
        text = "".join(b.text for b in response.content if b.type == "text") or None
        return LlmTurn(
            text=None if calls else text,
            tool_calls=calls,
            usage=_usage(response.usage),
            finish_reason=response.stop_reason,
        )


def _usage(u: Any) -> LlmUsage | None:
    if u is None:
        return None
    read = u.cache_read_input_tokens or 0
    write = u.cache_creation_input_tokens or 0
    prompt = (u.input_tokens or 0) + read + write
    details = getattr(u, "output_tokens_details", None)
    return LlmUsage(
        prompt_tokens=prompt,
        output_tokens=u.output_tokens,
        thought_tokens=getattr(details, "thinking_tokens", None),
        total_tokens=prompt + (u.output_tokens or 0),
        cache_read_tokens=read,
        cache_write_tokens=write,
    )
