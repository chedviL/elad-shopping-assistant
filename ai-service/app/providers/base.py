"""Provider-neutral interfaces. The orchestrator depends only on these; Gemini and Fake implement them.

LLM and embeddings are separate on purpose (architecture §17.2): changing the LLM does not require
re-indexing, while changing the embedding model does.
"""

from dataclasses import dataclass, field
from typing import Any, Protocol


class ProviderError(Exception):
    """The model provider failed. `code` is a provider-neutral category the caller may report:

    auth_failed     every configured key/project was rejected
    quota_exceeded  rate/quota limit (never worked around by switching keys)
    unavailable     provider overloaded, server error or network failure after limited retries
    bad_request     the provider rejected the request itself (retrying cannot help)
    invalid_response  the provider answered, but not in a usable shape
    """

    def __init__(self, message: str, code: str = "unavailable") -> None:
        super().__init__(message)
        self.code = code


@dataclass(frozen=True)
class ToolSpec:
    name: str
    description: str
    parameters: dict[str, Any]  # JSON Schema of the arguments


@dataclass(frozen=True)
class ToolCall:
    name: str
    args: dict[str, Any]
    id: str | None = None


@dataclass(frozen=True)
class ToolResult:
    call: ToolCall
    response: dict[str, Any]  # what the model gets back (never secrets or stack traces)


@dataclass(frozen=True)
class LlmUsage:
    """Token counts as reported by the provider for one call (None when the provider does not report one)."""

    prompt_tokens: int | None = None
    output_tokens: int | None = None
    thought_tokens: int | None = None
    total_tokens: int | None = None
    # Part of prompt_tokens served from / written to the provider's prompt cache (priced differently).
    cache_read_tokens: int | None = None
    cache_write_tokens: int | None = None


@dataclass(frozen=True)
class LlmTurn:
    text: str | None
    tool_calls: list[ToolCall] = field(default_factory=list)
    usage: LlmUsage | None = None
    # Provider's stop reason (e.g. STOP, MALFORMED_FUNCTION_CALL). An empty turn is a failure, not an answer.
    finish_reason: str | None = None


class LlmConversation(Protocol):
    """One request's exchange with the model. Keeps provider-specific history (e.g. Gemini
    thought signatures) internally; the orchestrator owns the loop and the budget."""

    async def next(
        self,
        tool_results: list[ToolResult] | None = None,
        *,
        allow_tools: bool = True,
        note: str | None = None,
    ) -> LlmTurn:
        """`allow_tools=False`: this call must answer (the tools stay declared because the history refers to
        them, but the provider is told not to call one). Code decides this, e.g. after a successful
        tool result. `note`: a short correction from the code, sent as the next user message (for example
        "you answered without a tool result")."""
        ...


class LlmProvider(Protocol):
    name: str
    model: str

    def start(
        self,
        *,
        system: str,
        user_message: str,
        tools: list[ToolSpec],
        response_schema: dict[str, Any] | None = None,
    ) -> LlmConversation:
        """`response_schema`: JSON Schema of the final non-tool reply. A provider that can enforce it next to
        tools does so; the others rely on the prompt. Callers validate the reply either way."""
        ...


class EmbeddingProvider(Protocol):
    """model + dimensions + profile identify the embedding space. The profile names how this adapter turns
    documents and queries into embedding inputs (task types or task prefixes); vectors are only comparable
    within one space."""

    name: str
    model: str
    dimensions: int
    profile: str

    async def embed_query(self, text: str) -> list[float]: ...

    async def embed_document(self, text: str) -> list[float]: ...
