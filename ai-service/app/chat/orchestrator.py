"""One chat turn (search spec §18.1): finite logic owned by code, not an autonomous agent.

    model (native tools, live Registry in the prompt)
      -> a tool call is only a proposal: allowlist + strict shape (Pydantic)
      -> .NET prepare/search or get-products
         (.NET validates again against the live Registry, the original message and the active search)
      -> the model gets a compact projection of the REAL result (request-local refs), writes a natural draft
      -> the draft is checked (code, live .NET recheck, batch audit) before release (grounding.py); anything
         that cannot be checked ends in a safe deterministic fallback, never a guess.

Budgets: a hard cap on model calls and tool executions per turn (CallGuard), a cap on tool rounds, and a
turn deadline; every operation gets min(its own cap, the time left). A provider failure is a technical
answer, never an invented one; a tool failure is never presented as "no results". The audit call shares the
same model-call budget and deadline.
"""

import asyncio
import re
import time
import uuid
from collections.abc import Awaitable
from dataclasses import dataclass, field
from typing import Any, TypeVar

from pydantic import ValidationError

from app.chat import contract
from app.chat.audit import AUDIT_PROMPT_VERSION, AUDIT_SCHEMA, AUDIT_SYSTEM
from app.chat.catalog import CatalogContext, CatalogSchemaCache
from app.chat.costs import llm_cost_usd
from app.chat.draft import DRAFT_SCHEMA, parse_draft
from app.chat.facts import FactBook
from app.chat.grounding import FALLBACK_TEXT, Grounder, GroundingInput  # noqa: F401 - re-exported
from app.chat.projection import RefBook, project_products, project_search, tool_error
from app.chat.prompt import PROMPT_VERSION, system_prompt, turn_message
from app.chat.schemas import (
    ChatRequest,
    ChatResponse,
    LlmCallTrace,
    ProductCard,
    ReplyKind,
    ToolTrace,
    TurnTrace,
)
from app.clients.dotnet_client import DotnetToolError, DotnetToolsClient
from app.core.config import Settings
from app.orchestration.call_guard import BudgetExceededError, CallGuard
from app.providers.base import EmbeddingProvider, LlmProvider, LlmTurn, ProviderError, ToolCall, ToolResult
from app.search.semantic import search_with_semantics

CONTRACT_VERSION = "1.0"
_MIN_TIME_FOR_LLM_CALL = 1.0  # seconds; no model call is started with less time left
# A reply about products written before any tool ran in this turn has no store data behind it (deployed log:
# "fallback:answer_without_tool_result" after a no-match turn, tools=none). The model gets one correction;
# after a tool error it already got a typed error to repair, so this applies only when no tool was called.
_NO_TOOL_RESULT_NOTE = (
    'Your reply has action "answer", but no tool ran in this turn, so it has no store data. '
    "Facts from earlier turns are not current. Call the right tool now: search_products for a new request, "
    "refine_search to change the active search, get_products about a shown product. "
    "If no store data is needed, reply with action "
    '"clarify" or "respond" instead.'
)
_FINALIZE_RESERVE = 1.5  # seconds kept for the live .NET recheck after the audit (spec §18.2 final reserve)

TECHNICAL_TEXT = "מצטער, יש כרגע תקלה טכנית ולא הצלחתי לבדוק את הקטלוג. אפשר לנסות שוב בעוד רגע."

T = TypeVar("T")


class _Terminal(Exception):  # noqa: N818 - control flow: the turn ends with a technical answer
    def __init__(self, code: str) -> None:
        super().__init__(code)
        self.code = code


class _TimedEmbedder:
    """The configured embedder with the turn's time limit.

    A timeout is a provider failure: the search then runs without the vector.
    """

    def __init__(self, inner: EmbeddingProvider, seconds: float) -> None:
        self.name, self.model, self.dimensions, self.profile = (
            inner.name,
            inner.model,
            inner.dimensions,
            inner.profile,
        )
        self._inner, self._seconds = inner, seconds

    async def embed_query(self, text: str) -> list[float]:
        try:
            return await asyncio.wait_for(self._inner.embed_query(text), self._seconds)
        except TimeoutError as ex:
            raise ProviderError("embedding timed out", code="unavailable") from ex

    async def embed_document(self, text: str) -> list[float]:  # not used in a chat turn
        return await self._inner.embed_document(text)


@dataclass
class _Turn:
    request: ChatRequest
    request_id: str
    correlation_id: str
    deadline: float
    catalog: CatalogContext
    refs: RefBook
    trace: TurnTrace
    active_search: dict[str, Any] | None
    search_ran: bool = False
    last_search_view: dict[str, Any] | None = None
    cards: list[ProductCard] = field(default_factory=list)
    blocks: list[dict[str, Any]] | None = None  # the verified text interleaved with `cards`
    result_status: str | None = None
    book: FactBook = field(default_factory=FactBook)
    tool_views: list[dict[str, Any]] = field(default_factory=list)
    cards_by_ref: dict[str, ProductCard] = field(default_factory=dict)
    search_refs: set[str] = field(default_factory=set)  # product refs issued by a search of this turn
    verification: str = "not_verified"
    guard: CallGuard | None = None
    schema_refreshed: bool = False
    tool_counter: int = 0
    # Customer quotes of conditions the store found contradictory this turn (G8 F4): a later search keeps
    # every one of them; dropping one to get results is never the answer.
    contradicted: list[str] = field(default_factory=list)

    def remaining(self) -> float:
        return self.deadline - time.perf_counter()


class ChatOrchestrator:
    def __init__(
        self,
        settings: Settings,
        llm: LlmProvider,
        embedder: EmbeddingProvider,
        dotnet: DotnetToolsClient,
        catalog: CatalogSchemaCache,
    ) -> None:
        self._s = settings
        self._llm = llm
        self._embedder = embedder
        self._dotnet = dotnet
        self._catalog = catalog

    async def handle(self, request: ChatRequest, correlation_id: str) -> ChatResponse:
        started = time.perf_counter()
        trace = TurnTrace(
            llm_provider=self._llm.name,
            llm_model=self._llm.model,
            embedding_model=f"{self._embedder.model}/{self._embedder.dimensions}/{self._embedder.profile}",
            prompt_version=PROMPT_VERSION,
            audit_prompt_version=AUDIT_PROMPT_VERSION,
        )
        request_id = request.request_id or f"req-{uuid.uuid4().hex[:12]}"
        deadline = started + self._s.chat_deadline_seconds

        try:
            catalog = await self._bounded(
                self._catalog.get(correlation_id), self._s.chat_tool_timeout_seconds, deadline
            )
        except (DotnetToolError, TimeoutError):
            trace.stop_reason = "catalog_unavailable"
            return self._finish(request_id, "technical_error", TECHNICAL_TEXT, None, trace, started)
        trace.schema_version = catalog.schema_version
        trace.catalog_ms = _ms(started)

        turn = _Turn(
            request=request,
            request_id=request_id,
            correlation_id=correlation_id,
            deadline=deadline,
            catalog=catalog,
            refs=RefBook(request.displayed_products),
            trace=trace,
            active_search=request.active_search,
        )
        try:
            kind, text = await self._loop(turn)
        except _Terminal as ex:
            trace.stop_reason = ex.code
            turn.cards, turn.blocks, turn.result_status = [], None, None  # a failed turn shows no products
            kind, text = "technical_error", TECHNICAL_TEXT
        response = self._finish(request_id, kind, text, turn, trace, started)
        return response

    # ---------------------------------------------------------------------------------------------- the loop

    async def _loop(self, turn: _Turn) -> tuple[ReplyKind, str]:
        conversation = self._llm.start(
            system=system_prompt(turn.catalog.text),
            user_message=turn_message(turn.request.message, self._model_context(turn)),
            tools=contract.TOOLS,
            response_schema=DRAFT_SCHEMA,
        )
        guard = CallGuard(self._s.max_llm_calls, self._s.max_tool_calls)
        turn.guard = guard
        tool_results: list[ToolResult] | None = None
        note: str | None = None
        corrected = False
        rounds = 0
        while True:
            if turn.remaining() < _MIN_TIME_FOR_LLM_CALL:
                return await self._fallback(turn, "deadline")
            try:
                guard.before_llm_call()
            except BudgetExceededError:
                return await self._fallback(turn, "llm_budget")
            turn_out = await self._call_llm(
                turn, conversation, tool_results, len(turn.trace.llm_calls) + 1, note=note
            )
            note = None
            if turn_out is None:  # provider failure or timeout (already traced)
                if not turn.search_ran and len(turn.trace.llm_calls) == 1:
                    raise _Terminal(turn.trace.llm_calls[-1].outcome.replace("error:", "llm_"))
                return await self._fallback(turn, "llm_failed_after_tool")

            if not turn_out.tool_calls:
                if not corrected and not turn.trace.tool_calls and _is_product_answer(turn_out.text):
                    corrected, note, tool_results = True, _NO_TOOL_RESULT_NOTE, None
                    turn.trace.corrections.append("answer_without_tool_result")
                    continue
                turn.trace.stop_reason = "final"
                return await self._ground(turn, turn_out.text)

            rounds += 1
            if rounds > self._s.max_tool_rounds:
                return await self._fallback(turn, "tool_round_limit")
            tool_results = []
            for i, call in enumerate(turn_out.tool_calls):
                if i >= self._s.max_tool_calls_per_round:
                    refused = tool_error(
                        "not_executed", "One tool call per turn; this call was not run.", recoverable=False
                    )
                    self._trace_tool(turn, call, "refused", refused)
                    tool_results.append(ToolResult(call=call, response=refused))
                    continue
                refused = guard.admit_tool_call(call)
                if refused is not None:  # a repeated call or the tool budget: not executed, the model is told
                    self._trace_tool(turn, call, "refused", refused)
                    tool_results.append(ToolResult(call=call, response=refused))
                    continue
                tool_results.append(ToolResult(call=call, response=await self._execute(turn, call)))

    async def _call_llm(
        self,
        turn: _Turn,
        conversation: Any,
        results: list[ToolResult] | None,
        index: int,
        *,
        note: str | None = None,
    ):
        started = time.perf_counter()
        extra = {"note": note} if note else {}
        try:
            out: LlmTurn = await self._bounded(
                conversation.next(results, allow_tools=_may_call_again(results), **extra),
                self._s.chat_llm_timeout_seconds,
                turn.deadline,
            )
        except ProviderError as ex:
            turn.trace.llm_calls.append(
                LlmCallTrace(index=index, duration_ms=_ms(started), outcome=f"error:{ex.code}")
            )
            return None
        except TimeoutError:
            turn.trace.llm_calls.append(
                LlmCallTrace(index=index, duration_ms=_ms(started), outcome="error:timeout")
            )
            return None
        usage = out.usage
        outcome = (
            f"tool_call:{out.tool_calls[0].name}" if out.tool_calls else ("final" if out.text else "empty")
        )
        turn.trace.llm_calls.append(
            LlmCallTrace(
                index=index,
                duration_ms=_ms(started),
                outcome=outcome,
                finish_reason=out.finish_reason,
                prompt_tokens=usage.prompt_tokens if usage else None,
                output_tokens=usage.output_tokens if usage else None,
                cache_read_tokens=usage.cache_read_tokens if usage else None,
                cache_write_tokens=usage.cache_write_tokens if usage else None,
            )
        )
        return out

    # ------------------------------------------------------------------------------------------------ tools

    async def _execute(self, turn: _Turn, call: ToolCall) -> dict[str, Any]:
        shape = contract.SHAPES.get(call.name)
        if shape is None:
            error = tool_error("unknown_tool", f"There is no tool named {call.name!r}.")
            self._trace_tool(turn, call, "rejected", error)
            return error
        try:
            args = shape.model_validate(call.args)
        except ValidationError as ex:
            problems = "; ".join(
                f"{'.'.join(str(p) for p in e['loc']) or '(root)'}: {e['msg']}" for e in ex.errors()[:5]
            )
            error = tool_error("invalid_arguments", problems)
            self._trace_tool(turn, call, "rejected", error)
            return error

        turn.tool_counter += 1
        tool_call_id = call.id or f"tc-{turn.tool_counter}"
        if call.name == contract.GET_PRODUCTS:
            return await self._get_products(turn, call, args, tool_call_id)  # type: ignore[arg-type]
        return await self._search(turn, call, args, tool_call_id)

    def _envelope(self, turn: _Turn, tool_call_id: str) -> dict[str, Any]:
        return {
            "contractVersion": CONTRACT_VERSION,
            "requestId": turn.request_id,
            "toolCallId": tool_call_id,
            "originalMessageId": turn.request.original_message_id,
            "originalMessage": turn.request.message,
            "schemaVersion": turn.catalog.schema_version,
        }

    @staticmethod
    def _context_messages(turn: _Turn) -> list[dict[str, str]]:
        """Earlier CUSTOMER messages (never the assistant's): .NET may accept a quote from one of them, e.g.
        when the answer to a clarifying question restates the conditions given one message earlier."""
        return [
            {"messageId": m.message_id or f"recent-{i}", "text": m.text}
            for i, m in enumerate(turn.request.recent_messages, start=1)
            if m.role == "user"
        ]

    async def _search(self, turn: _Turn, call: ToolCall, args: Any, tool_call_id: str) -> dict[str, Any]:
        body: dict[str, Any] = {**self._envelope(turn, tool_call_id), "limit": self._s.chat_result_limit}
        if call.name == contract.REFINE_SEARCH:
            if turn.active_search is None:
                error = tool_error(
                    "no_active_search",
                    "There is no active search to change; start a new search with search_products.",
                )
                self._trace_tool(turn, call, "rejected", error)
                return error
            body |= {"refine": contract.wire(args), "activeSearch": turn.active_search}
        else:
            body["search"] = contract.wire(args)
        if (
            problem := _search_problem(args, body.get("search") or body.get("refine"), turn.contradicted)
        ) is not None:
            self._trace_tool(turn, call, "rejected", problem)
            return problem
        if args.reference is not None:
            # "Cheaper than the first one": the reference is resolved here from the trusted displayed list,
            # never from the model's words; .NET reads that SKU's live price.
            bound = turn.refs.resolve(args.reference.kind, args.reference.value)
            if bound is None:
                error = _unmatched_reference(args.reference)
                self._trace_tool(turn, call, "rejected", error)
                return error
            body["relativeTo"] = _resolved(bound)
        if context_messages := self._context_messages(turn):
            body["contextMessages"] = context_messages

        embedder = _TimedEmbedder(
            self._embedder, min(self._s.chat_embedding_timeout_seconds, turn.remaining())
        )
        cap = (
            self._s.chat_tool_timeout_seconds * 2 + self._s.chat_embedding_timeout_seconds
        )  # prepare+embed+search
        try:
            outcome = await self._with_schema_retry(
                turn,
                body,
                lambda b: search_with_semantics(self._dotnet, embedder, b, turn.correlation_id),
                cap,
            )
        except _ToolRejected as ex:
            if ex.error["error"]["code"] == "contradiction":
                turn.contradicted += _quotes(body.get("search") or body.get("refine"))
                ex.error["error"]["message"] += _CONTRADICTION_NOTE
            self._trace_tool(turn, call, "rejected", ex.error)
            return ex.error
        except _Terminal as ex:
            self._trace_tool(turn, call, "error", tool_error(ex.code, "technical failure", recoverable=False))
            raise

        result = outcome.result
        view, cards = project_search(result, turn.refs, turn.book)
        turn.search_ran = True
        turn.last_search_view = view
        turn.tool_views.append(view)
        turn.cards_by_ref |= {c.ref: c for c in cards if c.ref}
        turn.search_refs |= {c.ref.split(".")[0] for c in cards if c.ref}
        turn.result_status = result["status"]
        turn.active_search = _strip_nulls(result["effectiveArguments"])
        self._trace_tool(
            turn,
            call,
            "ok",
            None,
            view=view,
            mode=result["retrievalMode"],
            result_status=result["status"],
            semantic_error=outcome.semantic_error,
            timings=outcome.timings_ms,
        )
        turn.trace.tool_calls[-1].ranking = [
            {"name": c["nameHe"], "category": c["primaryCategoryCode"], "matchClass": c["matchClass"]}
            | c["ranking"]
            for c in result["candidates"]
        ]
        return view

    async def _get_products(self, turn: _Turn, call: ToolCall, args: contract.GetArgs, tool_call_id: str):
        resolved = []
        for reference in args.references:
            bound = turn.refs.resolve(reference.kind, reference.value)
            if bound is None:
                error = _unmatched_reference(reference)
                self._trace_tool(turn, call, "rejected", error)
                return error
            resolved.append(_resolved(bound))
        body = {
            **self._envelope(turn, tool_call_id),
            "resolvedReferences": resolved,
            "questionKind": args.questionKind,
        }
        if args.variantConstraints:
            body["variantConstraints"] = [
                c.model_dump(mode="json", exclude_none=True) for c in args.variantConstraints
            ]
            # A color/size asked earlier ("size L", then "in black?") is quoted from that customer message.
            if context_messages := self._context_messages(turn):
                body["contextMessages"] = context_messages
        try:
            result = await self._with_schema_retry(
                turn,
                body,
                lambda b: self._dotnet.get_products(b, turn.correlation_id),
                self._s.chat_tool_timeout_seconds,
            )
        except _ToolRejected as ex:
            self._trace_tool(turn, call, "rejected", ex.error)
            return ex.error
        except _Terminal as ex:
            self._trace_tool(turn, call, "error", tool_error(ex.code, "technical failure", recoverable=False))
            raise
        view, cards = project_products(
            result,
            turn.refs,
            turn.book,
            constrained=bool(args.variantConstraints),
            shown_variants=[r["variantId"] for r in resolved],
        )
        if args.variantConstraints:
            # What .NET checked (GetProductsService): with a color/size condition, every SKU of the product,
            # not only the one shown. Stated in the view so the answer and the audit read the same scope.
            view["checked"] = "every SKU of each product, all sizes and colors, against the asked color/size"
        turn.tool_views.append(view)
        turn.cards_by_ref |= {c.ref: c for c in cards if c.ref}
        turn.result_status = result["status"]
        self._trace_tool(turn, call, "ok", None, view=view, result_status=result["status"])
        return view

    async def _with_schema_retry(self, turn: _Turn, body: dict[str, Any], run, cap: float):
        """Business validation errors go back to the model (one repair under the budget); a stale schema
        refreshes
        the cached Registry once; anything technical ends the turn (never reported as an empty result)."""
        for _ in range(2):
            try:
                return await self._bounded(run(body), cap, turn.deadline)
            except TimeoutError as ex:
                raise _Terminal("tool_timeout") from ex
            except DotnetToolError as ex:
                if ex.status_code == 409 and ex.code == "schema_mismatch" and not turn.schema_refreshed:
                    turn.schema_refreshed = True
                    try:
                        turn.catalog = await self._catalog.get(turn.correlation_id, refresh=True)
                    except DotnetToolError as inner:
                        raise _Terminal("catalog_unavailable") from inner
                    body["schemaVersion"] = turn.catalog.schema_version
                    continue
                if ex.status_code in (400, 422):
                    message = ex.title or "invalid request"
                    if ex.errors:  # shape errors: name the offending paths so the model can repair them
                        message += " " + "; ".join(
                            f"{p}: {' '.join(m)}" for p, m in list(ex.errors.items())[:5]
                        )
                    raise _ToolRejected(
                        tool_error(ex.code or "invalid_request", message, path=ex.path)
                    ) from ex
                raise _Terminal(ex.code or "tool_unavailable") from ex
        raise _Terminal("schema_mismatch")

    # ------------------------------------------------------------------------------------------------ helpers

    def _model_context(self, turn: _Turn) -> dict[str, Any] | None:
        request = turn.request
        context: dict[str, Any] = {}
        if request.active_search:
            context["activeSearch"] = request.active_search
        if request.recent_messages:
            context["recentMessages"] = [m.model_dump() for m in request.recent_messages]
        if request.displayed_products:
            context["displayedProducts"] = [
                {
                    k: v
                    for k, v in {
                        "position": d.position,
                        "ref": d.ref,
                        "nameHe": d.name_he,
                        "color": d.color_code,
                        "effectivePrice": d.effective_price,
                    }.items()
                    if v is not None
                }
                for d in sorted(request.displayed_products, key=lambda d: d.position)
            ]
        return context or None

    # ------------------------------------------------------------------------------------------------ answer

    def _grounder(self, turn: _Turn) -> Grounder:
        async def audit(message: str) -> str | None:
            """One batch audit call under the same budget and deadline; None = it could not run."""
            if turn.remaining() < _MIN_TIME_FOR_LLM_CALL + _FINALIZE_RESERVE:
                return None
            try:
                if turn.guard is not None:
                    turn.guard.before_llm_call()
            except BudgetExceededError:
                return None
            index = len(turn.trace.llm_calls) + 1
            started = time.perf_counter()
            conversation = self._llm.start(
                system=AUDIT_SYSTEM, user_message=message, tools=[], response_schema=AUDIT_SCHEMA
            )
            try:
                out: LlmTurn = await self._bounded(
                    conversation.next(),
                    self._s.chat_llm_timeout_seconds,
                    turn.deadline - _FINALIZE_RESERVE,
                )
            except (ProviderError, TimeoutError) as ex:
                code = ex.code if isinstance(ex, ProviderError) else "timeout"
                turn.trace.llm_calls.append(
                    LlmCallTrace(index=index, duration_ms=_ms(started), outcome=f"audit_error:{code}")
                )
                return None
            usage = out.usage
            turn.trace.llm_calls.append(
                LlmCallTrace(
                    index=index,
                    duration_ms=_ms(started),
                    outcome="audit",
                    finish_reason=out.finish_reason,
                    prompt_tokens=usage.prompt_tokens if usage else None,
                    output_tokens=usage.output_tokens if usage else None,
                    cache_read_tokens=usage.cache_read_tokens if usage else None,
                    cache_write_tokens=usage.cache_write_tokens if usage else None,
                )
            )
            return out.text

        async def finalize(body: dict[str, Any]) -> dict[str, Any] | None:
            envelope = {
                "contractVersion": CONTRACT_VERSION,
                "requestId": turn.request_id,
                "schemaVersion": turn.catalog.schema_version,
                **body,
            }
            started = time.perf_counter()
            try:
                result = await self._bounded(
                    self._dotnet.finalize(envelope, turn.correlation_id),
                    self._s.chat_tool_timeout_seconds,
                    turn.deadline,
                )
            except (DotnetToolError, TimeoutError):
                result = None
            turn.trace.finalize_ms.append(_ms(started))
            return result

        return Grounder(audit, finalize)

    def _grounding_input(self, turn: _Turn, raw: str | None) -> GroundingInput:
        return GroundingInput(
            raw_draft=raw,
            book=turn.book,
            tool_views=turn.tool_views,
            search_view=turn.last_search_view,
            customer_message=turn.request.message,
            earlier_customer_messages=[m.text for m in turn.request.recent_messages if m.role == "user"],
            conversation=self._model_context(turn),
            cards=turn.cards_by_ref,
            color_families=turn.catalog.color_families,
            attributes=turn.catalog.attributes,
        )

    def _apply(self, turn: _Turn, reply: Any) -> tuple[ReplyKind, str]:
        turn.trace.grounding = reply.trace
        turn.cards, turn.blocks = reply.cards, reply.blocks
        turn.verification = reply.verification
        if reply.action == "fallback":
            turn.trace.stop_reason = f"fallback:{reply.trace.get('fallbackReason')}"
            if reply.cards:
                turn.result_status = "incomplete_search"
            elif turn.result_status != "no_matches":
                turn.result_status = None
        return reply.action, reply.text

    async def _ground(self, turn: _Turn, raw: str | None) -> tuple[ReplyKind, str]:
        reply = await self._grounder(turn).ground(self._grounding_input(turn, raw))
        return self._apply(turn, reply)

    async def _fallback(self, turn: _Turn, reason: str) -> tuple[ReplyKind, str]:
        """Spec §18.3: the deterministic last step of the ladder (live-rechecked structured results only)."""
        trace: dict[str, Any] = {"route": None, "findings": [], "removedSegments": [], "audit": None}
        reply = await self._grounder(turn).fallback(self._grounding_input(turn, None), trace, reason)
        return self._apply(turn, reply)

    def _trace_tool(
        self,
        turn: _Turn,
        call: ToolCall,
        status: str,
        error: dict[str, Any] | None,
        *,
        view: dict[str, Any] | None = None,
        mode: str | None = None,
        result_status: str | None = None,
        semantic_error: str | None = None,
        timings: dict[str, float] | None = None,
    ) -> None:
        turn.trace.tool_calls.append(
            ToolTrace(
                name=call.name,
                tool_call_id=call.id,
                arguments=call.args,
                status=status,  # type: ignore[arg-type]
                error=error.get("error") if error else None,
                retrieval_mode=mode,
                result_status=result_status,
                semantic_error=semantic_error,
                timings_ms=timings or {},
                model_view=view if view is not None else error,
            )
        )

    def _finish(
        self,
        request_id: str,
        kind: ReplyKind,
        text: str,
        turn: _Turn | None,
        trace: TurnTrace,
        started: float,
    ) -> ChatResponse:
        trace.total_ms = _ms(started)
        trace.cost_usd = llm_cost_usd(self._llm.model, trace.llm_calls)
        return ChatResponse(
            request_id=request_id,
            reply_kind=kind,
            text=text,
            products=turn.cards if turn else [],
            verification=turn.verification if turn else "not_verified",
            result_status=turn.result_status if turn else None,
            active_search=turn.active_search if turn else None,
            displayed_list=_displayed_list(turn),
            blocks=turn.blocks if turn else None,
            trace=trace,
        )

    @staticmethod
    async def _bounded(awaitable: Awaitable[T], cap: float, deadline: float) -> T:
        """min(cap, time left); never starts with no time left."""
        seconds = min(cap, deadline - time.perf_counter())
        if seconds <= 0:
            if asyncio.iscoroutine(awaitable):
                awaitable.close()
            raise TimeoutError
        return await asyncio.wait_for(awaitable, seconds)


class _ToolRejected(Exception):  # noqa: N818 - control flow: a typed error returned to the model
    def __init__(self, error: dict[str, Any]) -> None:
        super().__init__(error["error"]["code"])
        self.error = error


def _may_call_again(results: list[ToolResult] | None) -> bool:
    """After a round of tool results, the model may call a tool again only to repair a call rejected as
    invalid (recoverable). A successful result must be answered: searching again on its own to relax or change
    the customer's requirements is not allowed (spec §18.1; seen in G0 and in the first G4 run)."""
    if not results:
        return True
    return any(r.response.get("status") == "validation_error" for r in results)


def _strip_nulls(value: Any) -> Any:
    if isinstance(value, dict):
        return {k: _strip_nulls(v) for k, v in value.items() if v is not None}
    if isinstance(value, list):
        return [_strip_nulls(v) for v in value]
    return value


def _ms(started: float) -> float:
    return round((time.perf_counter() - started) * 1000, 1)


def _displayed_list(turn: "_Turn | None") -> str:
    """Spec §10 (references): only a list shown from a search of this turn becomes the list the customer can
    refer to ("the second one"); details of one product, a thank-you or a reply without cards keep the old
    list."""
    if turn is None or not turn.cards:
        return "keep"
    shown_from_search = [c for c in turn.cards if c.ref and c.ref.split(".")[0] in turn.search_refs]
    return "replace" if shown_from_search else "keep"


# Filler a model writes when it has no need to describe: never a meaning to rank by.
_FILLER_QUERIES = {
    *("placeholder", "none", "null", "n/a", "na", "test", "query", "tbd", "todo", "string", "text"),
    *("semantic", "semantic query", "any", "all", "general", "כללי", "הכל", "כלום", "אין"),
}
# Price words in a meaning query: the price is ranked by meaning instead of being checked as a number (G7
# INTENT-027 "מחיר בסביבות 200 שקלים"). A number alone ("15 אינץ'") is fine.
_PRICE_TEXT = re.compile(r"₪|ש\"ח|ש״ח|(?<![א-ת])(שקל|שקלים|מחיר|במחיר|תקציב|בתקציב)(?![א-ת])")
_CONTRADICTION_NOTE = (
    " If the customer really asked for both, do not search again: answer (action clarify), say in plain"
    " words which two conditions cannot hold together and ask which one to keep. Search again only to fix"
    " a condition you mapped wrongly, keeping every one the customer stated."
)


def _quotes(value: Any) -> list[str]:
    """Every sourceText in a wire search or refine (the customer's words behind each condition)."""
    if isinstance(value, dict):
        own = [value["sourceText"]] if isinstance(value.get("sourceText"), str) else []
        return own + [q for v in value.values() for q in _quotes(v)]
    if isinstance(value, list):
        return [q for v in value for q in _quotes(v)]
    return []


def _search_problem(args: Any, wire: Any, contradicted: list[str]) -> dict[str, Any] | None:
    """G8 F4: a search that would bypass the customer's request instead of answering it. A semanticQuery
    with no meaning (empty, filler, no letters) is an invalid call to fix; after a contradiction, a search
    that leaves out one of the contradicting conditions is not run: the customer is asked instead."""
    query = getattr(args, "semanticQuery", None)
    if query is not None:
        bare = query.strip().strip(".…-_ ").lower()
        if _PRICE_TEXT.search(query):
            return tool_error(
                "invalid_semantic_query",
                "A price is a number for effective_price (a limit, a range or a preference), never text in"
                " semanticQuery: remove it from semanticQuery.",
                path="semanticQuery",
            )
        if not any(ch.isalpha() for ch in bare) or bare in _FILLER_QUERIES:
            return tool_error(
                "invalid_semantic_query",
                "semanticQuery must describe the customer's need in their own words; leave it out when"
                " there is none.",
                path="semanticQuery",
            )
    if contradicted:
        kept = " ".join(_quotes(wire))
        dropped = [q for q in dict.fromkeys(contradicted) if q not in kept]
        if dropped:
            return tool_error(
                "contradiction_unresolved",
                f"This search leaves out what the customer asked ({', '.join(dropped)}) after the store found"
                " the conditions contradict each other. Do not search: answer (action clarify), say which two"
                " conditions cannot hold together and ask which one to keep.",
                recoverable=False,
            )
    return None


def _unmatched_reference(reference: Any) -> dict[str, Any]:
    return tool_error(
        "ambiguous_reference",
        f"{reference.kind}={reference.value!r} does not match a product shown to the customer. "
        "Ask the customer which product they mean; do not guess.",
        recoverable=False,
    )


def _resolved(bound: Any) -> dict[str, Any]:
    return {
        "productId": bound.product_id,
        "variantId": bound.variant_id,
        "sourceMessageId": bound.source_message_id,
        "position": bound.position,
        "origin": bound.origin,
    }


def _is_product_answer(text: str | None) -> bool:
    """A parsed draft that answers with store data (action "answer"). Anything else is grounded as it is."""
    draft, _ = parse_draft(text)
    return draft is not None and draft.action == "answer"
