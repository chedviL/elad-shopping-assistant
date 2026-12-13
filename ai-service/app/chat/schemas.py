"""Wire contracts of one chat turn: `POST /internal/ai/chat` (search spec §4.2, P0 subset).

Python is stateless between turns: the caller (.NET, later) owns the conversation state and sends the trusted
context; the response returns the new active search for the caller to keep. The answer text is natural prose
checked before release (spec §17): `verification` says how (verified / repaired / not_required / fallback).
"""

from typing import Any, Literal

from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel


class _Camel(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True, extra="forbid")


class RecentMessage(_Camel):
    role: Literal["user", "assistant"]
    text: str = Field(max_length=2000)
    message_id: str | None = Field(default=None, max_length=64)


class DisplayedProduct(_Camel):
    """A product the customer already saw, in display order (trusted: issued by the server, not the model)."""

    position: int = Field(ge=1, le=50)
    ref: str = Field(min_length=1, max_length=40)
    product_id: str = Field(min_length=1, max_length=40)
    variant_id: str | None = Field(default=None, max_length=40)
    name_he: str = Field(max_length=200)
    color_code: str | None = None
    effective_price: str | None = None
    message_id: str | None = None


class ChatRequest(_Camel):
    request_id: str | None = Field(default=None, max_length=64)
    original_message_id: str = Field(default="m-current", min_length=1, max_length=64)
    message: str = Field(min_length=1, max_length=2000)
    recent_messages: list[RecentMessage] = Field(default_factory=list, max_length=8)
    # Effective lean arguments of the active search (from the previous turn); .NET validates them again.
    active_search: dict[str, Any] | None = None
    displayed_products: list[DisplayedProduct] = Field(default_factory=list, max_length=20)


ReplyKind = Literal["answer", "respond", "clarify", "unsupported", "fallback", "technical_error"]
# verified = natural text, every check passed; repaired = flagged paragraphs deleted, the rest passed;
# not_required = conversational text without store facts (no audit); fallback = deterministic server text;
# not_verified = technical error (no text to verify).
Verification = Literal["verified", "repaired", "not_required", "fallback", "not_verified"]


class ProductCard(_Camel):
    """Built by code from the live tool result (never from the model's text)."""

    product_id: str
    product_slug: str | None = None
    name_he: str | None = None
    category: str | None = None
    effective_price: str | None = None
    regular_price: str | None = None
    match_class: str | None = None
    # The card is one SKU: id, sku, color, size and price always belong to the same variant.
    variant_id: str | None = None
    sku: str | None = None
    color_name: str | None = None
    size_label: str | None = None
    ref: str | None = None  # request-local ref (c1...) the answer used for it


class ToolTrace(_Camel):
    name: str
    tool_call_id: str | None = None
    arguments: dict[str, Any]
    status: Literal["ok", "rejected", "error", "refused"]
    error: dict[str, Any] | None = None
    retrieval_mode: str | None = None
    result_status: str | None = None
    semantic_error: str | None = None
    timings_ms: dict[str, float] = Field(default_factory=dict)
    model_view: dict[str, Any] | None = None  # exactly what the model received for this call
    # Ranking telemetry per candidate (for analysis; never sent to the model): basis, distance, S, P, score.
    ranking: list[dict[str, Any]] | None = None


class LlmCallTrace(_Camel):
    index: int
    duration_ms: float
    outcome: str  # tool_call:<name> | final | empty | error:<code>
    finish_reason: str | None = None
    prompt_tokens: int | None = None
    output_tokens: int | None = None
    cache_read_tokens: int | None = None
    cache_write_tokens: int | None = None


class TurnTrace(_Camel):
    llm_provider: str
    llm_model: str
    embedding_model: str
    prompt_version: str
    schema_version: str | None = None
    llm_calls: list[LlmCallTrace] = Field(default_factory=list)
    tool_calls: list[ToolTrace] = Field(default_factory=list)
    total_ms: float = 0.0
    catalog_ms: float | None = None  # Registry snapshot (cached after the first turn)
    cost_usd: float | None = None
    finalize_ms: list[float] = Field(default_factory=list)  # live .NET rechecks of the answer
    stop_reason: str | None = None  # why the loop ended (final, budget, deadline, provider_error, ...)
    corrections: list[str] = Field(default_factory=list)  # code corrections sent to the model this turn
    audit_prompt_version: str | None = None
    # Draft, deterministic/live/audit findings, removed paragraphs and the route
    # (spec §17.5 verificationReport).
    grounding: dict[str, Any] | None = None


class AnswerBlock(_Camel):
    """One piece of a verified answer, in display order: a paragraph of the published text, or the card of
    one SKU (by product id + variant id, never by name). The text blocks joined by blank lines are `text`."""

    kind: Literal["text", "product"]
    text: str | None = None
    product_id: str | None = None
    variant_id: str | None = None


class ChatResponse(_Camel):
    request_id: str
    reply_kind: ReplyKind
    text: str
    verification: Verification = "not_verified"
    products: list[ProductCard] = Field(default_factory=list)
    result_status: str | None = None
    active_search: dict[str, Any] | None = None
    # replace = `products` is a newly shown search list and becomes the reference list for the next turns
    # (in this order); keep = the caller keeps the list it already has.
    displayed_list: Literal["replace", "keep"] = "keep"
    # Verified answers only: the text interleaved with its cards (each card right before the paragraph that
    # first talks about it; `products` is in the same order). None = show the text, then the cards.
    blocks: list[AnswerBlock] | None = None
    trace: TurnTrace
