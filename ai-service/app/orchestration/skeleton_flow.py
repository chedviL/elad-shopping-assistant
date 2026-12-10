"""TEMPORARY walking-skeleton flow (Phase 1).

run:   LLM (with one test tool) → Python validates & calls the .NET tool → LLM answers;
       then query embedding → .NET pgvector nearest-neighbour query.
index: .NET lists texts → Python embeds them → .NET stores the vectors (trusted indexing path).

The loop is owned here, in code, with a hard budget — not by the model or the SDK.
"""

import time
from dataclasses import dataclass

from app.clients.dotnet_client import DotnetToolError, DotnetToolsClient
from app.core.config import Settings
from app.orchestration.call_guard import CallGuard
from app.providers.base import EmbeddingProvider, LlmProvider, ProviderError, ToolResult
from app.schemas.skeleton import IndexResponse, NearestOutcome, RunResponse, Step, ToolCallRecord
from app.tools.registry import ALLOWED_TOOLS, execute_tool

SYSTEM_PROMPT = (
    "You are a test assistant for a Hebrew shopping store. Answer in Hebrew, in one short sentence. "
    "For any question about a specific SKU you must call lookup_test_sku and use only its result. "
    "Never invent prices or stock."
)
NEAREST_LIMIT = 3


class LlmUnavailableError(Exception):
    """The model could not produce an answer. Reported as an error, never as an empty answer."""

    def __init__(self, message: str, code: str) -> None:
        super().__init__(message)
        self.code = code  # provider-neutral category from ProviderError (e.g. quota_exceeded)


@dataclass
class Deps:
    settings: Settings
    llm: LlmProvider
    embedder: EmbeddingProvider
    dotnet: DotnetToolsClient


def _ms(start: float) -> float:
    return round((time.perf_counter() - start) * 1000, 1)


async def run_skeleton(message: str, correlation_id: str, deps: Deps) -> RunResponse:
    steps: list[Step] = []
    records: list[ToolCallRecord] = []
    llm_calls = 0
    guard = CallGuard(deps.settings.max_llm_calls, deps.settings.max_tool_calls)

    conversation = deps.llm.start(
        system=SYSTEM_PROMPT, user_message=message, tools=list(ALLOWED_TOOLS.values())
    )

    async def call_llm(tool_results: list[ToolResult] | None = None):
        nonlocal llm_calls
        started = time.perf_counter()
        guard.before_llm_call()  # raises BudgetExceededError: never more model calls than the budget
        llm_calls += 1
        try:
            turn = await conversation.next(tool_results)
        except ProviderError as ex:
            steps.append(
                Step(name=f"llm.call#{llm_calls}", status="error", duration_ms=_ms(started), detail=str(ex))
            )
            raise LlmUnavailableError(str(ex), ex.code) from ex
        detail = f"{len(turn.tool_calls)} tool call(s)" if turn.tool_calls else "final text"
        steps.append(Step(name=f"llm.call#{llm_calls}", status="ok", duration_ms=_ms(started), detail=detail))
        return turn

    turn = await call_llm()
    rounds = 0
    while (
        turn.tool_calls and rounds < deps.settings.max_tool_rounds and guard.llm_calls < guard.max_llm_calls
    ):
        rounds += 1
        results: list[ToolResult] = []
        for call in turn.tool_calls[: deps.settings.max_tool_calls_per_round]:
            refused = guard.admit_tool_call(call)
            if refused is not None:  # repeated call or tool budget spent: not executed, the model is told
                steps.append(
                    Step(name=f"tool.{call.name}", status="error", duration_ms=0, detail=refused["status"])
                )
                results.append(ToolResult(call=call, response=refused))
                continue
            started = time.perf_counter()
            record, response = await execute_tool(call, deps.dotnet, correlation_id)
            records.append(record)
            steps.append(
                Step(
                    name=f"tool.{call.name}",
                    status="ok" if record.status == "ok" else "error",
                    duration_ms=_ms(started),
                    detail=record.error,
                )
            )
            results.append(ToolResult(call=call, response=response))
        turn = await call_llm(results)

    if turn.tool_calls:  # budget exhausted while the model still wants tools
        answer = "לא ניתן היה להשלים את הבקשה במסגרת מגבלת הפעולות."
        steps.append(Step(name="budget", status="error", duration_ms=0, detail="tool round limit reached"))
    else:
        answer = turn.text or ""

    nearest = await _nearest(message, correlation_id, deps, steps)

    return RunResponse(
        correlation_id=correlation_id,
        answer=answer,
        llm_provider=deps.llm.name,
        llm_model=deps.llm.model,
        llm_calls=llm_calls,
        embedding_provider=deps.embedder.name,
        embedding_model=deps.embedder.model,
        tool_calls=records,
        nearest=nearest,
        steps=steps,
    )


async def _nearest(message: str, correlation_id: str, deps: Deps, steps: list[Step]) -> NearestOutcome:
    """Semantic part is non-fatal: if it fails, the trace says so explicitly."""
    started = time.perf_counter()
    try:
        vector = await deps.embedder.embed_query(message)
    except ProviderError as ex:
        steps.append(Step(name="embedding.query", status="error", duration_ms=_ms(started), detail=str(ex)))
        return NearestOutcome(status="error", error=f"embedding_{ex.code}")
    steps.append(
        Step(name="embedding.query", status="ok", duration_ms=_ms(started), detail=f"{len(vector)} dims")
    )

    started = time.perf_counter()
    try:
        items = await deps.dotnet.nearest(vector, deps.embedder.model, NEAREST_LIMIT, correlation_id)
    except DotnetToolError as ex:
        steps.append(Step(name="tool.nearest", status="error", duration_ms=_ms(started), detail=ex.code))
        return NearestOutcome(status="error", error=ex.code or "nearest_failed")
    detail = f"{len(items)} item(s)" if items else "no vectors for this model yet — run indexing"
    steps.append(Step(name="tool.nearest", status="ok", duration_ms=_ms(started), detail=detail))
    return NearestOutcome(status="ok", items=items)


async def index_skeleton(correlation_id: str, deps: Deps) -> IndexResponse:
    documents = await deps.dotnet.list_index_documents(deps.embedder.model, correlation_id)
    if documents.dimensions != deps.embedder.dimensions:
        raise ProviderError(
            f".NET expects {documents.dimensions} dimensions, embedder produces {deps.embedder.dimensions}"
        )

    indexed = 0
    for document in documents.documents:
        vector = await deps.embedder.embed_document(document.text)
        await deps.dotnet.save_embedding(document.id, vector, deps.embedder.model, correlation_id)
        indexed += 1

    return IndexResponse(
        embedding_model=deps.embedder.model, requested=len(documents.documents), indexed=indexed
    )
