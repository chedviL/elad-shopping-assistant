import logging

from fastapi import APIRouter, Depends, Request
from fastapi.responses import JSONResponse

from app.chat.orchestrator import ChatOrchestrator
from app.chat.schemas import ChatRequest, ChatResponse
from app.clients.dotnet_client import DotnetToolError
from app.core.security import correlation_id, require_service_token
from app.orchestration.skeleton_flow import Deps, LlmUnavailableError, index_skeleton, run_skeleton
from app.providers.base import ProviderError
from app.schemas.skeleton import IndexResponse, RunRequest, RunResponse, StatusResponse

logger = logging.getLogger(__name__)

public = APIRouter()
# Everything under /internal requires the service token (only .NET may call it).
internal = APIRouter(prefix="/internal", dependencies=[Depends(require_service_token)])


def _deps(request: Request) -> Deps:
    return request.app.state.deps


def _problem(status: int, code: str, cid: str) -> JSONResponse:
    # Machine-readable code only; no exception text or stack traces leave the service.
    return JSONResponse(
        status_code=status,
        content={"code": code, "correlationId": cid},
        media_type="application/problem+json",
    )


@public.get("/health")
async def health() -> dict[str, str]:
    """Liveness only; reveals nothing about configuration."""
    return {"status": "ok"}


@internal.get("/status", response_model=StatusResponse)
async def status(deps: Deps = Depends(_deps)) -> StatusResponse:
    return StatusResponse(
        status="ok",
        llm_provider=deps.llm.name,
        llm_model=deps.llm.model,
        embedding_provider=deps.embedder.name,
        embedding_model=deps.embedder.model,
        embedding_dimensions=deps.embedder.dimensions,
    )


@internal.post("/ai/chat", response_model=ChatResponse, response_model_by_alias=True)
async def chat(body: ChatRequest, request: Request, cid: str = Depends(correlation_id)) -> ChatResponse:
    """One chat turn (G4): native tools over the real .NET search tools. The answer is preliminary."""
    orchestrator: ChatOrchestrator = request.app.state.chat
    result = await orchestrator.handle(body, cid)
    # One structured summary line per turn; never the user's message or the model's answer.
    trace = result.trace
    logger.info(
        "chat.turn correlation=%s llm=%s/%s kind=%s verification=%s stop=%s corrections=%s llm_calls=%s "
        "tools=%s "
        "grounding_ms=%s finalize_ms=%s tokens_in=%s tokens_out=%s cache_read=%s total_ms=%.0f cost_usd=%s",
        cid,
        trace.llm_provider,
        trace.llm_model,
        result.reply_kind,
        result.verification,
        trace.stop_reason,
        ",".join(trace.corrections) or "none",
        ",".join(f"{c.outcome}:{c.duration_ms:.0f}" for c in trace.llm_calls) or "none",
        ",".join(
            f"{t.name}:{t.status}:{t.result_status or '-'}"
            + "".join(f":{k}={v:.0f}" for k, v in t.timings_ms.items())
            for t in trace.tool_calls
        )
        or "none",
        (trace.grounding or {}).get("timingsMs"),
        ",".join(f"{m:.0f}" for m in trace.finalize_ms) or "none",
        sum(c.prompt_tokens or 0 for c in trace.llm_calls),
        sum(c.output_tokens or 0 for c in trace.llm_calls),
        sum(c.cache_read_tokens or 0 for c in trace.llm_calls),
        trace.total_ms,
        trace.cost_usd,
    )
    return result


@internal.post("/skeleton/run", response_model=RunResponse)
async def skeleton_run(body: RunRequest, cid: str = Depends(correlation_id), deps: Deps = Depends(_deps)):
    try:
        result = await run_skeleton(body.message, cid, deps)
    except LlmUnavailableError as ex:
        logger.warning("LLM failed code=%s (correlation %s): %s", ex.code, cid, ex)
        return _problem(502, f"llm_{ex.code}", cid)
    # One structured summary line per run; never the user's message or the model's answer.
    logger.info(
        "skeleton.run correlation=%s llm=%s/%s llm_calls=%d tools=%s nearest=%s steps=%s",
        cid,
        result.llm_provider,
        result.llm_model,
        result.llm_calls,
        ",".join(f"{t.name}:{t.status}" for t in result.tool_calls) or "none",
        f"{result.nearest.status}:{len(result.nearest.items)}",
        ",".join(f"{s.name}={s.status}/{s.duration_ms:.0f}ms" for s in result.steps),
    )
    return result


@internal.post("/skeleton/index", response_model=IndexResponse)
async def skeleton_index(cid: str = Depends(correlation_id), deps: Deps = Depends(_deps)):
    try:
        result = await index_skeleton(cid, deps)
        logger.info(
            "skeleton.index correlation=%s model=%s requested=%d indexed=%d",
            cid,
            result.embedding_model,
            result.requested,
            result.indexed,
        )
        return result
    except ProviderError as ex:
        logger.warning("Embedding failed during indexing code=%s (correlation %s): %s", ex.code, cid, ex)
        return _problem(502, f"embedding_{ex.code}", cid)
    except DotnetToolError as ex:
        logger.warning("Tool call failed during indexing (correlation %s): %s", cid, ex)
        return _problem(502, ex.code or "dotnet_unavailable", cid)
