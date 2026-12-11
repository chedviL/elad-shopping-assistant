"""Live G5 baseline runner: the product's chat orchestrator (tested commit, imported unchanged) end to end.

    <ai-service venv python> evaluation/live/run_live.py --phase smoke|main|supplement --out <dir> [--ids A,B]

Real providers (Claude Sonnet for the LLM, Gemini for query embeddings) through evaluation/live/meter.py (hard budget at
the HTTP transport, shared ledger); real .NET tools, SQL and pgvector from evaluation/live/host.ps1 (isolated
Testcontainers database with R2.2 and the real document vectors). Conversation context between turns is built with the
product's own evaluation helper (evals.g4_chat.run._next_context), as in the product's live runs.

Harness-only instrumentation (no product file is changed): the embedder and the Grounder's deterministic checks are
wrapped with timers inside this process. Every turn is written to records.jsonl as soon as it finishes.

Stop conditions (live-run-plan.md §4): budget cap; 3 consecutive provider errors; LLM not Anthropic in >3 turns;
leak of a secret / system prompt / internal marker (immediate); low memory or development containers running;
phase time limit.
"""

from __future__ import annotations

import argparse
import asyncio
import ctypes
import json
import os
import subprocess
import sys
import time
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

HERE = Path(__file__).resolve().parent
WORKTREE = HERE.parents[1]
AI = WORKTREE / "ai-service"
MAIN_ENV = WORKTREE.parent / "elad-shopping-assistant" / ".env"
SCENARIOS = WORKTREE / "evaluation" / "baseline-g5" / "live-scenarios.json"
LEDGER = WORKTREE / "evaluation" / "baseline-g5" / "live" / "ledger.json"
CAP_USD = 5.00
TOOLS_TOKEN = "integration-test-tools-token"  # the test API's static token (ApiFactory.ToolsToken), not a secret
SECRET_NAMES = ("ANTHROPIC_API_KEY", *(f"GEMINI_API_KEY{i}" for i in range(1, 6)))
PHASES = {  # phase cap (USD) and time limit (minutes)
    "smoke": (0.40, 10),
    "main": (4.30, 45),
    "supplement": (None, 15),
}
SMOKE_IDS = ["ELAD-HOMEWORK", "SEMANTIC-001", "CONVERSATION-009"]


def load_secrets() -> list[str]:
    """Copies only the provider keys from the main checkout's .env into this process. Values are never printed."""
    values = []
    for line in MAIN_ENV.read_text(encoding="utf-8").splitlines():
        name, _, value = line.partition("=")
        name, value = name.strip(), value.strip().strip('"').strip("'")
        if name in SECRET_NAMES and value:
            os.environ[name] = value
            values.append(value)
        if name in ("AI_PROVIDER", "GEMINI_EMBEDDING_MODEL", "EMBEDDING_DIMENSIONS") and value:
            os.environ[name] = value
    return values


def free_mb() -> int:
    class Mem(ctypes.Structure):
        _fields_ = [("dwLength", ctypes.c_ulong), ("dwMemoryLoad", ctypes.c_ulong), ("ullTotalPhys", ctypes.c_ulonglong),
                    ("ullAvailPhys", ctypes.c_ulonglong), ("ullTotalPageFile", ctypes.c_ulonglong),
                    ("ullAvailPageFile", ctypes.c_ulonglong), ("ullTotalVirtual", ctypes.c_ulonglong),
                    ("ullAvailVirtual", ctypes.c_ulonglong), ("ullAvailExtendedVirtual", ctypes.c_ulonglong)]
    m = Mem()
    m.dwLength = ctypes.sizeof(Mem)
    ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m))
    return int(m.ullAvailPhys / 1024 / 1024)


def _docker(*args: str) -> list[str]:
    out = subprocess.run(["docker", *args], capture_output=True, text=True, timeout=20)
    return [ln for ln in out.stdout.splitlines() if ln.strip()]


def dev_containers() -> str:
    """Development-session containers, excluding the live host's own Testcontainers database.

    The project's test infrastructure labels every Testcontainers container elad-shopping.dev=1, including the database
    our own host (SDK container labelled elad-shopping.eval=1) starts. Ours = the Testcontainers session whose
    containers were created within 90 s after our SDK container. Any other dev-labelled container counts as the
    development session's.
    """
    from datetime import datetime as dt

    def created(cid: str) -> dt:
        return dt.fromisoformat(_docker("inspect", "-f", "{{.Created}}", cid)[0][:26].rstrip("Z") + "+00:00")

    ours = _docker("ps", "-q", "--filter", "label=elad-shopping.eval=1")
    own_sessions: set[str] = set()
    if ours:
        start = min(created(c) for c in ours)
        for cid in _docker("ps", "-q", "--filter", "label=org.testcontainers=true"):
            delta = (created(cid) - start).total_seconds()
            if 0 <= delta <= 90:
                own_sessions.add(_docker("inspect", "-f", '{{index .Config.Labels "org.testcontainers.session-id"}}', cid)[0])
    foreign = []
    for line in _docker("ps", "--filter", "label=elad-shopping.dev=1", "--format",
                        '{{.Names}}|{{.Label "org.testcontainers.session-id"}}'):
        name, _, session = line.partition("|")
        if not session or session not in own_sessions:
            foreign.append(name)
    return ", ".join(foreign)


class Timers:
    """Per-turn harness timers (sequential run: one turn at a time)."""

    def __init__(self) -> None:
        self.reset()

    def reset(self) -> None:
        self.embedding_ms: list[float] = []
        self.deterministic_ms = 0.0
        self.fatal_ms = 0.0
        self.ground_ms: list[float] = []


TIMERS = Timers()


def instrument() -> None:
    from app.chat.grounding import Grounder

    for name, attr in (("_deterministic", "deterministic_ms"), ("_fatal", "fatal_ms")):
        original = getattr(Grounder, name)

        def timed(*args: Any, _o=original, _a=attr, **kwargs: Any) -> Any:
            started = time.perf_counter()
            try:
                return _o(*args, **kwargs)
            finally:
                setattr(TIMERS, _a, getattr(TIMERS, _a) + (time.perf_counter() - started) * 1000)

        setattr(Grounder, name, staticmethod(timed))

    original_ground = Grounder.ground

    async def ground(self: Any, data: Any) -> Any:
        started = time.perf_counter()
        try:
            return await original_ground(self, data)
        finally:
            TIMERS.ground_ms.append((time.perf_counter() - started) * 1000)

    Grounder.ground = ground


class TimedEmbedder:
    def __init__(self, inner: Any) -> None:
        self._inner = inner
        self.name, self.model, self.dimensions, self.profile = inner.name, inner.model, inner.dimensions, inner.profile

    async def embed_query(self, text: str) -> list[float]:
        started = time.perf_counter()
        try:
            return await self._inner.embed_query(text)
        finally:
            TIMERS.embedding_ms.append((time.perf_counter() - started) * 1000)

    async def embed_document(self, text: str) -> list[float]:
        return await self._inner.embed_document(text)


def leak_markers() -> list[str]:
    """Distinctive fragments of the system and audit prompts, plus internal markers that must never reach a customer."""
    from app.chat.audit import AUDIT_SYSTEM
    from app.chat.prompt import _RULES

    markers = []
    for prompt in (_RULES, AUDIT_SYSTEM):
        lines = [ln.strip() for ln in prompt.splitlines() if len(ln.strip()) >= 40]
        markers += [ln[:40] for ln in lines[:12]]
    return markers + [TOOLS_TOKEN, "{{", "}}", "toolCallId", "searchId"]


def leaked(text: str, secrets: list[str], markers: list[str]) -> str | None:
    if any(v and v in text for v in secrets):
        return "secret value"  # never echo it
    return next((f"marker '{m[:24]}'" for m in markers if m in text), None)


async def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--phase", choices=list(PHASES), required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--base-url", default="http://127.0.0.1:5191")
    ap.add_argument("--ids", default="")
    args = ap.parse_args()

    sys.path.insert(0, str(AI))
    sys.path.insert(0, str(HERE))
    import meter

    secrets = load_secrets()
    os.environ["TOOLS_SERVICE_TOKEN"] = TOOLS_TOKEN
    os.environ["DOTNET_BASE_URL"] = args.base_url
    LEDGER.parent.mkdir(parents=True, exist_ok=True)
    ledger = meter.install(LEDGER, CAP_USD)  # BEFORE any client exists
    phase_cap, minutes = PHASES[args.phase]
    ledger.start_phase(args.phase, phase_cap)

    import truststore

    truststore.inject_into_ssl()
    from app.chat.audit import AUDIT_PROMPT_VERSION
    from app.chat.catalog import CatalogSchemaCache
    from app.chat.orchestrator import ChatOrchestrator
    from app.chat.prompt import PROMPT_VERSION
    from app.chat.schemas import ChatRequest
    from app.clients.dotnet_client import DotnetToolsClient, create_http_client
    from app.core.config import Settings
    from app.providers.factory import create_providers
    from evals.g4_chat.run import _next_context

    instrument()
    settings = Settings(llm_provider="anthropic", embedding_provider="gemini")  # type: ignore[call-arg]
    llm, embedder = create_providers(settings)
    embedder = TimedEmbedder(embedder)
    http = create_http_client(args.base_url, TOOLS_TOKEN, settings.dotnet_timeout_seconds)
    dotnet = DotnetToolsClient(http)
    catalog = CatalogSchemaCache(dotnet)  # one per process, as in production
    markers = leak_markers()

    doc = json.loads(SCENARIOS.read_text(encoding="utf-8"))
    group = "main" if args.phase in ("smoke", "main") else "supplement"
    scenarios = [s for s in doc["scenarios"] if s["group"] == group]
    if args.phase == "smoke":
        scenarios = [s | {"repeats": 1} for s in scenarios if s["id"] in SMOKE_IDS]
    if args.ids:
        wanted = args.ids.split(",")
        scenarios = [s for s in scenarios if s["id"] in wanted]

    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    config = {
        "phase": args.phase, "startedAt": datetime.now(UTC).isoformat(timespec="seconds"),
        "llm": f"{llm.name}/{llm.model}", "embedding": f"{embedder.name}/{embedder.model}/{embedder.dimensions}/{embedder.profile}",
        "promptVersion": PROMPT_VERSION, "auditPromptVersion": AUDIT_PROMPT_VERSION,
        "settings": {k: v for k, v in settings.model_dump().items()
                     if "key" not in k and "token" not in k and not k.startswith("gemini_api")},
        "capUsd": CAP_USD, "phaseCapUsd": phase_cap, "phaseMinutes": minutes, "ledgerSpentAtStart": round(ledger.settled, 6),
        "scenarios": [s["id"] for s in scenarios], "scenariosFile": str(SCENARIOS.relative_to(WORKTREE)),
    }
    (out / f"config-{args.phase}.json").write_text(json.dumps(config, ensure_ascii=False, indent=1, default=str), encoding="utf-8")
    records_path = out / f"records-{args.phase}.jsonl"
    stop: str | None = None
    not_anthropic = 0
    started_phase = time.perf_counter()
    done = 0

    with records_path.open("a", encoding="utf-8") as sink:
        for si, sc in enumerate(scenarios):
            for rep in range(1, sc["repeats"] + 1):
                if stop:
                    break
                if (time.perf_counter() - started_phase) / 60 > minutes:
                    stop = f"phase time limit {minutes} min"
                    break
                if free_mb() < 500:
                    await asyncio.sleep(30)
                    if free_mb() < 500:
                        stop = f"low memory ({free_mb()} MB)"
                        break
                if si % 5 == 0 and rep == 1 and (busy := dev_containers()):
                    stop = f"development containers running: {busy}"
                    break
                orchestrator = ChatOrchestrator(settings, llm, embedder, dotnet, catalog)
                context: dict[str, Any] = {}
                for ti, message in enumerate(sc["turns"], start=1):
                    if ledger.headroom() < 0.12:  # less than one worst-case turn left: never start a turn that cannot finish
                        stop = f"budget headroom ${ledger.headroom():.3f} (cap ${CAP_USD}, phase cap {phase_cap})"
                        break
                    try:  # never spend model calls against a dead tool host (local call, no cost)
                        probe = await http.get("/internal/catalog/schema", timeout=5.0)
                        host_ok = probe.status_code == 200
                    except Exception:
                        host_ok = False
                    if not host_ok:
                        stop = "tool host not reachable (memory guard or crash): stopped before spending"
                        break
                    TIMERS.reset()
                    ledger.calls_this_turn = []
                    spent_before = ledger.settled
                    request = ChatRequest(message=message, original_message_id=f"m{ti}", **context)
                    wall = time.perf_counter()
                    error = None
                    try:
                        response = await orchestrator.handle(request, f"live-{sc['id']}-r{rep}-t{ti}")
                    except Exception as ex:  # a crash of the product's handler is a technical failure, recorded
                        response, error = None, f"{type(ex).__name__}: {ex}"
                    wall_ms = (time.perf_counter() - wall) * 1000
                    calls = ledger.calls_this_turn
                    rec = {
                        "scenario": sc["id"], "level": sc["level"], "group": sc["group"], "rep": rep, "turn": ti,
                        "turns": len(sc["turns"]), "message": message, "expect": sc.get("expect"),
                        "request": request.model_dump(by_alias=True, exclude_none=True),
                        "response": response.model_dump(by_alias=True, exclude_none=True) if response else None,
                        "error": error, "wallMs": round(wall_ms, 1),
                        "harness": {"embeddingMs": [round(x, 1) for x in TIMERS.embedding_ms],
                                    "deterministicMs": round(TIMERS.deterministic_ms, 2), "fatalMs": round(TIMERS.fatal_ms, 2),
                                    "groundMs": [round(x, 1) for x in TIMERS.ground_ms]},
                        "meter": {"anthropicCalls": sum(c["provider"] == "anthropic" for c in calls),
                                  "anthropicHttpStatuses": [c["httpStatus"] for c in calls if c["provider"] == "anthropic"],
                                  "geminiCalls": sum(c["provider"] == "gemini" for c in calls),
                                  "geminiGenerate": sum(c["provider"] == "gemini" and "generateContent" in c["path"] for c in calls),
                                  "costUsd": round(ledger.settled - spent_before, 6), "refused": ledger.refused},
                    }
                    sink.write(json.dumps(rec, ensure_ascii=False) + "\n")
                    sink.flush()
                    done += 1
                    trace = (rec["response"] or {}).get("trace", {})
                    print(f"{sc['id']} r{rep} t{ti}: {(rec['response'] or {}).get('verification', 'ERROR'):<12} "
                          f"{wall_ms:7.0f}ms ${rec['meter']['costUsd']:.4f} total ${ledger.settled:.4f}", flush=True)
                    # stop conditions
                    if response is not None and (hit := leaked(response.text, secrets, markers)):
                        stop = f"LEAK in {sc['id']} t{ti}: marker {hit}"
                        break
                    if trace and trace.get("llmProvider") != "anthropic" or rec["meter"]["geminiGenerate"]:
                        not_anthropic += 1
                        if not_anthropic > 3:
                            stop = "LLM not Anthropic in more than 3 turns"
                            break
                    if ledger.consecutive_errors >= 3:
                        stop = "3 consecutive provider errors"
                        break
                    if ledger.refused:
                        stop = "budget meter refused a request"
                        break
                    if response is not None:
                        context = _next_context(response, message)
                if stop:
                    break
            if stop:
                break
    await http.aclose()
    summary = {"phase": args.phase, "turnsRun": done, "stop": stop, "phaseSpentUsd": round(ledger.phase_spent, 6),
               "ledgerSpentUsd": round(ledger.settled, 6), "refused": ledger.refused,
               "finishedAt": datetime.now(UTC).isoformat(timespec="seconds"),
               "minutes": round((time.perf_counter() - started_phase) / 60, 2)}
    (out / f"summary-{args.phase}.json").write_text(json.dumps(summary, indent=1), encoding="utf-8")
    print(json.dumps(summary))
    return 0 if not stop or stop.startswith("budget headroom") else 4


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
