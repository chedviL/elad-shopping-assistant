"""Gemini implementation (google-genai SDK, native async client).

Model IDs come from configuration: Google retires model IDs regularly (e.g. gemini-2.0-flash is shut
down), so nothing here hard-codes one. Every API call goes through GeminiKeyPool (key failover and
bounded retry, see gemini_keys.py); this module only builds requests and reads responses.
"""

from typing import Any

from google.genai import types

from app.providers.base import LlmTurn, LlmUsage, ProviderError, ToolCall, ToolResult, ToolSpec
from app.providers.gemini_keys import GeminiKeyPool


class GeminiLlm:
    name = "gemini"

    def __init__(self, pool: GeminiKeyPool, model: str, function_calling_mode: str = "auto") -> None:
        self.model = model
        self._pool = pool
        # "auto": the model may produce calls that ignore the declared schema; "validated": calls are
        # constrained to the schema (text answers are still allowed). Chosen by configuration, see G0 results.
        self._mode = types.FunctionCallingConfigMode(function_calling_mode.upper())

    def start(
        self, *, system: str, user_message: str, tools: list[ToolSpec], response_schema: dict | None = None
    ) -> "GeminiConversation":
        # response_schema is not sent: this API rejects a JSON response schema together with tools (HTTP 400,
        # measured in G0). The prompt asks for the shape and the caller validates it.
        return GeminiConversation(self._pool, self.model, system, user_message, tools, self._mode)


class GeminiConversation:
    def __init__(
        self,
        pool: GeminiKeyPool,
        model: str,
        system: str,
        user_message: str,
        tools: list[ToolSpec],
        mode: types.FunctionCallingConfigMode = types.FunctionCallingConfigMode.AUTO,
    ) -> None:
        self._pool = pool
        self._model = model
        self._contents: list[types.Content] = [
            types.Content(role="user", parts=[types.Part.from_text(text=user_message)])
        ]
        self._config = types.GenerateContentConfig(
            system_instruction=system,
            tools=[
                types.Tool(
                    function_declarations=[
                        types.FunctionDeclaration(
                            name=t.name, description=t.description, parameters_json_schema=t.parameters
                        )
                        for t in tools
                    ]
                )
            ],
            # We execute tools ourselves (validated, budgeted, via .NET) — never let the SDK do it.
            automatic_function_calling=types.AutomaticFunctionCallingConfig(disable=True),
            tool_config=types.ToolConfig(function_calling_config=types.FunctionCallingConfig(mode=mode))
            if tools
            else None,
        )

    async def next(
        self,
        tool_results: list[ToolResult] | None = None,
        *,
        allow_tools: bool = True,
        note: str | None = None,
    ) -> LlmTurn:
        if note:
            self._contents.append(types.Content(role="user", parts=[types.Part(text=note)]))
        if tool_results:
            self._contents.append(
                types.Content(
                    role="user",
                    parts=[
                        types.Part.from_function_response(name=r.call.name, response=r.response, id=r.call.id)
                        for r in tool_results
                    ],
                )
            )

        config = self._config
        if not allow_tools and config.tools:
            # Declarations stay (the history has function calls); the model must answer now.
            config = config.model_copy(
                update={
                    "tool_config": types.ToolConfig(
                        function_calling_config=types.FunctionCallingConfig(
                            mode=types.FunctionCallingConfigMode.NONE
                        )
                    )
                }
            )
        # The whole history is resent on every call, so a key failover mid-conversation is possible.
        response = await self._pool.call(
            "generate_content",
            lambda client: client.aio.models.generate_content(
                model=self._model, contents=self._contents, config=config
            ),
        )

        if not response.candidates or response.candidates[0].content is None:
            raise ProviderError("Gemini returned no candidate content", code="invalid_response")

        # Keep the model's own turn verbatim: Gemini 3+ requires its thought signatures to be sent back.
        content = response.candidates[0].content
        self._contents.append(content)

        calls = [
            ToolCall(name=fc.name or "", args=dict(fc.args or {}), id=fc.id)
            for fc in (response.function_calls or [])
        ]
        text = "".join(p.text for p in (content.parts or []) if p.text and not p.thought) or None
        reason = response.candidates[0].finish_reason
        return LlmTurn(
            text=None if calls else text,
            tool_calls=calls,
            usage=_usage(response),
            finish_reason=reason.value if reason is not None else None,
        )


def _usage(response: types.GenerateContentResponse) -> LlmUsage | None:
    u = response.usage_metadata
    if u is None:
        return None
    return LlmUsage(
        prompt_tokens=u.prompt_token_count,
        output_tokens=u.candidates_token_count,
        thought_tokens=u.thoughts_token_count,
        total_tokens=u.total_token_count,
        cache_read_tokens=u.cached_content_token_count,
    )


class GeminiEmbedder:
    name = "gemini"

    def __init__(self, pool: GeminiKeyPool, model: str, dimensions: int) -> None:
        self.model = model
        self.dimensions = dimensions
        self._pool = pool
        # gemini-embedding-2 rejects task_type; the task is written into the text instead.
        self._task_in_text = model.startswith("gemini-embedding-2")
        # Part of the embedding space id: changing the prefixes or task types below is a new profile (full
        # re-index).
        self.profile = "task-prefix-v1" if self._task_in_text else "task-type-v1"

    async def embed_query(self, text: str) -> list[float]:
        if self._task_in_text:
            return await self._embed(f"task: search result | query: {text}", None)
        return await self._embed(text, "RETRIEVAL_QUERY")

    async def embed_document(self, text: str) -> list[float]:
        if self._task_in_text:
            return await self._embed(f"title: none | text: {text}", None)
        return await self._embed(text, "RETRIEVAL_DOCUMENT")

    async def _embed(self, text: str, task_type: str | None) -> list[float]:
        config: dict[str, Any] = {"output_dimensionality": self.dimensions}
        if task_type:
            config["task_type"] = task_type
        response = await self._pool.call(
            "embed_content",
            lambda client: client.aio.models.embed_content(
                model=self.model, contents=text, config=types.EmbedContentConfig(**config)
            ),
        )

        if not response.embeddings or not response.embeddings[0].values:
            raise ProviderError("Gemini returned no embedding", code="invalid_response")
        values = list(response.embeddings[0].values)
        if len(values) != self.dimensions:
            raise ProviderError(
                f"Expected {self.dimensions} dimensions, got {len(values)}", code="invalid_response"
            )
        return values
