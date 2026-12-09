"""Gemini implementation (google-genai SDK, native async client).

Model IDs come from configuration: Google retires model IDs regularly (e.g. gemini-2.0-flash is shut
down), so nothing here hard-codes one.
"""

from typing import Any

from google import genai
from google.genai import errors, types

from app.providers.base import LlmTurn, ProviderError, ToolCall, ToolResult, ToolSpec


def _client(api_key: str, timeout_seconds: float) -> genai.Client:
    return genai.Client(api_key=api_key, http_options=types.HttpOptions(timeout=int(timeout_seconds * 1000)))


class GeminiLlm:
    name = "gemini"

    def __init__(self, api_key: str, model: str, timeout_seconds: float) -> None:
        self.model = model
        self._client = _client(api_key, timeout_seconds)

    def start(self, *, system: str, user_message: str, tools: list[ToolSpec]) -> "GeminiConversation":
        return GeminiConversation(self._client, self.model, system, user_message, tools)


class GeminiConversation:
    def __init__(
        self, client: genai.Client, model: str, system: str, user_message: str, tools: list[ToolSpec]
    ) -> None:
        self._client = client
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
        )

    async def next(self, tool_results: list[ToolResult] | None = None) -> LlmTurn:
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

        try:
            response = await self._client.aio.models.generate_content(
                model=self._model, contents=self._contents, config=self._config
            )
        except errors.APIError as ex:
            raise ProviderError(f"Gemini API error {ex.code}") from ex
        except Exception as ex:  # network / timeout inside the SDK
            raise ProviderError(f"Gemini call failed: {type(ex).__name__}") from ex

        if not response.candidates or response.candidates[0].content is None:
            raise ProviderError("Gemini returned no candidate content")

        # Keep the model's own turn verbatim: Gemini 3+ requires its thought signatures to be sent back.
        content = response.candidates[0].content
        self._contents.append(content)

        calls = [
            ToolCall(name=fc.name or "", args=dict(fc.args or {}), id=fc.id)
            for fc in (response.function_calls or [])
        ]
        text = "".join(p.text for p in (content.parts or []) if p.text and not p.thought) or None
        return LlmTurn(text=None if calls else text, tool_calls=calls)


class GeminiEmbedder:
    name = "gemini"

    def __init__(self, api_key: str, model: str, dimensions: int, timeout_seconds: float) -> None:
        self.model = model
        self.dimensions = dimensions
        self._client = _client(api_key, timeout_seconds)
        # gemini-embedding-2 rejects task_type; the task is written into the text instead.
        self._task_in_text = model.startswith("gemini-embedding-2")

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
        try:
            response = await self._client.aio.models.embed_content(
                model=self.model, contents=text, config=types.EmbedContentConfig(**config)
            )
        except errors.APIError as ex:
            raise ProviderError(f"Gemini embedding error {ex.code}") from ex
        except Exception as ex:
            raise ProviderError(f"Gemini embedding failed: {type(ex).__name__}") from ex

        if not response.embeddings or not response.embeddings[0].values:
            raise ProviderError("Gemini returned no embedding")
        values = list(response.embeddings[0].values)
        if len(values) != self.dimensions:
            raise ProviderError(f"Expected {self.dimensions} dimensions, got {len(values)}")
        return values
