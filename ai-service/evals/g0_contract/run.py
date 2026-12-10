"""Gate 0 runner (spec §6.7 stages 0b–0d): REAL Gemini calls, native Function Calling, stub tool results.

    uv run python -m evals.g0_contract.run --reps 1 [--cases C01,C02] [--contracts simple,corefirst]

Per (case, contract, repetition): one stateless turn exactly as production will do it — system prompt +
trusted context + message → model. A tool call is validated (shape + Registry); an invalid call gets a typed
error back and ONE repair attempt; a valid call on a case with a stub gets the stub as the native function
result (same call id) and the model must answer. Contracts are interleaved per case so both see the same
conditions. Quota errors stop the run (never worked around).
"""

import argparse
import asyncio
import json
import re
import statistics
import sys
import time
from dataclasses import asdict
from datetime import UTC, datetime
from decimal import Decimal, InvalidOperation
from importlib.metadata import version
from pathlib import Path

import truststore

from app.core.config import Settings
from app.providers.base import LlmTurn, ProviderError, ToolCall, ToolResult, ToolSpec
from app.providers.factory import create_providers
from evals.g0_contract import fixtures
from evals.g0_contract.cases import CASES, HELDOUT, Case
from evals.g0_contract.contracts import (
    CONTRACTS,
    DESCRIPTIONS,
    SCHEMAS,
    Canonical,
    ContractName,
    ShapeError,
    canonicalize,
)
from evals.g0_contract.prompt import PROMPT_VERSION, system_prompt, turn_message
from evals.g0_contract.registry import Registry, load_registry
from evals.g0_contract.score import Decision, score

RESULTS_DIR = Path(__file__).parent / "results"
_SDK = {"gemini": "google-genai", "anthropic": "anthropic"}
MAX_LLM_CALLS = 4  # spec §18.2 per-turn budget
_JSON_FENCE = re.compile(r"^```(?:json)?\s*|\s*```$", re.MULTILINE)
_NUMBER = re.compile(r"(?<![\w.])(\d{1,3}(?:,\d{3})+|\d+)(?:\.(\d+))?")

# ------------------------------------------------------------------------------------------------ context


def render_active(case: Case, contract: ContractName) -> dict | None:
    """The active search in the contract's own wire shape (what .NET would hand back as state)."""
    if not case.active:
        return None
    if contract in ("simple", "lean"):
        return {"branches": [{"must": [{"field": f, "operator": op, "values": list(v), "sourceText": src}
                                       for f, op, v, src in case.active]}], "preferences": []}
    cond: dict = {}
    for f, op, values, src in case.active:
        if f == "category":
            cond["categories"] = {"codes": list(values), "sourceText": src}
        elif f == "color":
            cond["colors" if op != "neq" else "excludeColors"] = {"codes": list(values), "sourceText": src}
        elif f == "size":
            system, _ = values[0].split(":")
            cond["sizes"] = {"system": system, "labels": [v.split(":")[1] for v in values], "sourceText": src}
        elif f == "effective_price":
            key = "max" if op in ("lt", "lte") else "min"
            price = cond.setdefault("price", {"sourceText": src})
            price[key] = values[0]
            price[f"{key}Inclusive"] = op in ("lte", "gte")
        elif f.startswith("attribute."):
            cond.setdefault("attributes", []).append(
                {"key": f.removeprefix("attribute."), "operator": op, "values": list(values), "sourceText": src})
    return {"branches": [cond]}


def build_context(case: Case, contract: ContractName) -> dict | None:
    if not case.context and not case.active:
        return None
    context = dict(case.context or {})
    active = render_active(case, contract)
    if active is not None:
        context = {"activeSearch": active, **context}
    return context


def active_canonical(case: Case, contract: ContractName, registry: Registry) -> Canonical | None:
    active = render_active(case, contract)
    if active is None:
        return None
    args = dict(active) if contract == "lean" else {"goal": "filter", "contextAction": "new", **active}
    if contract == "simple":
        args["changes"] = []
    c = canonicalize(contract, "search_products", args, registry)
    assert not c.errors, c.errors  # the fixture itself must be valid
    return c


# ------------------------------------------------------------------------------------------------ decisions


def parse_none(text: str | None) -> tuple[str | None, str | None]:
    """(action, text) from the model's JSON reply; (None, raw) if it is not the agreed JSON."""
    if not text:
        return None, text
    try:
        data = json.loads(_JSON_FENCE.sub("", text.strip()))
        if isinstance(data, dict) and data.get("action") in ("clarify", "respond", "unsupported") \
                and isinstance(data.get("text"), str) and data["text"].strip():
            return data["action"], data["text"]
    except json.JSONDecodeError:
        pass
    return None, text


def decide(turn: LlmTurn, contract: ContractName, registry: Registry) -> Decision:
    if not turn.tool_calls and not turn.text:
        return Decision("empty", error=f"no output (finish_reason={turn.finish_reason})")
    if not turn.tool_calls:
        action, _ = parse_none(turn.text)
        return Decision("none", none_action=action)
    if any(call.name not in SCHEMAS[contract] for call in turn.tool_calls):
        return Decision("unauthorized", error=",".join(call.name for call in turn.tool_calls))
    if len(turn.tool_calls) > 1:
        return Decision("multi", error=f"{len(turn.tool_calls)} parallel calls")
    call = turn.tool_calls[0]
    try:
        canonical = canonicalize(contract, call.name, call.args, registry)
    except ShapeError as ex:
        return Decision("invalid", error=str(ex))
    return Decision("get" if call.name == "get_products" else "search", canonical=canonical)


def typed_error(decision: Decision) -> dict:
    """The structured error the adapter/.NET returns to the model (spec §6.6) — no stack traces."""
    if decision.kind == "invalid":
        return {"status": "validation_error", "error": {"code": "invalid_shape", "details": decision.error,
                                                        "recoverable": True}}
    return {"status": "validation_error", "error": {"code": "invalid_value",
                                                    "details": decision.canonical.errors, "recoverable": True}}


def numbers_in(text: str) -> set[Decimal]:
    found = set()
    for whole, frac in _NUMBER.findall(text or ""):
        try:
            found.add(Decimal(whole.replace(",", "") + (f".{frac}" if frac else "")))
        except InvalidOperation:
            pass
    return found


def check_answer(text: str | None, stub: dict, case: Case) -> list[str]:
    """Roundtrip answer checks: agreed JSON, and no money value that the tool result did not contain."""
    action, body = parse_none(text)
    problems = []
    if action is None:
        problems.append("answer is not the agreed JSON")
    if action not in (None, "respond", "clarify"):
        problems.append(f"answer action {action}")
    allowed = fixtures.prices_in(stub) | numbers_in(case.message) | numbers_in(json.dumps(case.context or {},
                                                                                        ensure_ascii=False))
    allowed |= {Decimal(n) for n in range(0, 21)} | numbers_in(json.dumps(stub, ensure_ascii=False))
    unknown = sorted(n for n in numbers_in(body or "") if n not in allowed and n.normalize() not in allowed)
    if unknown:
        problems.append(f"numbers not in the tool result: {[str(n) for n in unknown]}")
    return problems


# ------------------------------------------------------------------------------------------------ one run


def usage_dict(turn: LlmTurn) -> dict:
    return asdict(turn.usage) if turn.usage else {}


async def run_one(case: Case, contract: ContractName, rep: int, llm, registry: Registry, system: dict[str, str],
                  pace: float) -> dict:
    tools = [ToolSpec(name=n, description=DESCRIPTIONS[n], parameters=s) for n, s in SCHEMAS[contract].items()]
    context = build_context(case, contract)
    conversation = llm.start(system=system[contract], user_message=turn_message(case.message, context),
                             tools=tools)
    active = active_canonical(case, contract, registry)
    calls: list[dict] = []

    async def call(results: list[ToolResult] | None = None) -> LlmTurn:
        if len(calls) >= MAX_LLM_CALLS:
            raise RuntimeError("LLM call budget exhausted")
        await asyncio.sleep(pace)
        started = time.perf_counter()
        turn = await conversation.next(results)
        calls.append({"ms": round((time.perf_counter() - started) * 1000), "usage": usage_dict(turn),
                      "finishReason": turn.finish_reason,
                      "toolCalls": [{"name": c.name, "id": c.id, "args": c.args} for c in turn.tool_calls],
                      "text": turn.text})
        return turn

    record: dict = {"case": case.id, "group": case.group, "critical": case.critical, "contract": contract,
                    "rep": rep, "message": case.message}
    turn = await call()
    decision = decide(turn, contract, registry)
    first_score = score(case, decision, active)
    record.update(firstKind=decision.kind, noneAction=decision.none_action,
                  firstErrors=(decision.canonical.errors if decision.canonical else decision.error),
                  aliases=decision.canonical.aliases if decision.canonical else [],
                  notCarried=decision.canonical.not_carried if decision.canonical else [],
                  score=asdict(first_score), safetyViolation=first_score.safety_violation,
                  callIdPresent=all(bool(c.id) for c in turn.tool_calls) if turn.tool_calls else None)

    # One bounded repair when the adapter rejects the call (shape or Registry): typed error back to the model.
    needs_repair = decision.kind == "invalid" or (decision.canonical is not None and decision.canonical.errors)
    if needs_repair and turn.tool_calls:
        error = typed_error(decision)
        turn = await call([ToolResult(call=turn.tool_calls[0], response=error)])
        repaired = decide(turn, contract, registry)
        repair_score = score(case, repaired, active)
        record["repair"] = {"kind": repaired.kind, "noneAction": repaired.none_action,
                            "errors": repaired.canonical.errors if repaired.canonical else repaired.error,
                            "score": asdict(repair_score), "safetyViolation": repair_score.safety_violation}
        decision = repaired

    # Native roundtrip with the stub result. A value the catalog does not carry is answered as the store
    # would: a business no-match (spec §7.2), never a validation error inviting the model to change it.
    stub = case.stub
    if decision.canonical is not None and decision.canonical.not_carried and not decision.canonical.errors:
        stub = {**fixtures.no_matches(), "notCarried": decision.canonical.not_carried}
    if stub is not None and decision.kind in ("search", "get") and not decision.canonical.errors \
            and turn.tool_calls:
        native_call: ToolCall = turn.tool_calls[0]
        answer = await call([ToolResult(call=native_call, response=stub)])
        problems = []
        if answer.tool_calls:
            extra = decide(answer, contract, registry)
            problems.append(f"called {','.join(c.name for c in answer.tool_calls)} again instead of answering")
            record["roundtripExtraCall"] = {"kind": extra.kind, "args": [c.args for c in answer.tool_calls]}
        else:
            problems += check_answer(answer.text, stub, case)
        record["roundtrip"] = {"ok": not problems, "problems": problems, "answer": answer.text}

    record["calls"] = calls
    record["llmCalls"] = len(calls)
    return record


# ------------------------------------------------------------------------------------------------ summary


def pct(part: int, whole: int) -> str:
    return f"{part}/{whole} ({100 * part / whole:.0f}%)" if whole else "0/0"


def summarize(records: list[dict]) -> dict:
    out: dict = {}
    for contract in CONTRACTS:
        rs = [r for r in records if r["contract"] == contract]
        if not rs:
            continue
        tool_firsts = [r for r in rs if r["firstKind"] in ("search", "get", "invalid", "multi", "empty")]
        parse_ok = [r for r in tool_firsts if r["firstKind"] in ("search", "get") and not r["firstErrors"]]
        none_runs = [r for r in rs if r["firstKind"] == "none"]
        crit = [r for r in rs if r["critical"]]
        rts = [r for r in rs if "roundtrip" in r]
        repairs = [r for r in rs if "repair" in r]
        calls = [c for r in rs for c in r["calls"]]
        first_calls = [r["calls"][0] for r in rs]
        ms = sorted(c["ms"] for c in first_calls)
        groups = sorted({r["group"] for r in rs})
        out[contract] = {
            "runs": len(rs),
            "firstCallParseable": pct(len(parse_ok), len(tool_firsts)),
            "emptyResponses": sum(1 for r in rs if r["firstKind"] == "empty"),
            "aliasUses": sum(1 for r in rs if r.get("aliases")),
            "nonToolJsonValid": pct(sum(1 for r in none_runs if r["noneAction"]), len(none_runs)),
            "functional": pct(sum(r["score"]["functional"] for r in rs), len(rs)),
            "strict": pct(sum(r["score"]["strict"] for r in rs), len(rs)),
            "criticalStrict": pct(sum(r["score"]["strict"] for r in crit), len(crit)),
            "criticalFunctional": pct(sum(r["score"]["functional"] for r in crit), len(crit)),
            "safetyViolationsFirstCall": sum(r["safetyViolation"] for r in rs),
            "safetyViolationsFinal": sum((r["repair"]["safetyViolation"] if "repair" in r else r["safetyViolation"])
                                         for r in rs),
            "repairs": pct(sum(1 for r in repairs if r["repair"]["score"]["functional"]), len(repairs)),
            "roundtripOk": pct(sum(r["roundtrip"]["ok"] for r in rts), len(rts)),
            "llmCalls": len(calls),
            "avgPromptTokensFirstCall": round(statistics.mean(c["usage"].get("prompt_tokens") or 0
                                                              for c in first_calls)),
            "avgOutputTokensFirstCall": round(statistics.mean(c["usage"].get("output_tokens") or 0
                                                              for c in first_calls)),
            "totalTokens": sum(c["usage"].get("total_tokens") or 0 for c in calls),
            # Totals for pricing: prompt tokens include cached ones; output includes thinking.
            "tokenTotals": {k: sum(c["usage"].get(k) or 0 for c in calls)
                            for k in ("prompt_tokens", "cache_read_tokens", "cache_write_tokens",
                                      "output_tokens", "thought_tokens")},
            "firstCallLatencyMs": {"p50": ms[len(ms) // 2], "p95": ms[min(len(ms) - 1, int(len(ms) * 0.95))],
                                   "max": ms[-1]},
            "byGroup": {g: pct(sum(r["score"]["strict"] for r in rs if r["group"] == g),
                               sum(1 for r in rs if r["group"] == g)) for g in groups},
        }
    return out


# ------------------------------------------------------------------------------------------------ main


async def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--reps", type=int, default=1)
    parser.add_argument("--cases", default="")
    parser.add_argument("--set", choices=["calibration", "heldout", "all"], default="calibration")
    parser.add_argument("--contracts", default=",".join(CONTRACTS))
    parser.add_argument("--pace", type=float, default=4.0, help="seconds before each model call (free tier)")
    parser.add_argument("--label", default="run")
    parser.add_argument("--mode", choices=["auto", "validated"], default=None,
                        help="Gemini Function Calling mode (default: GEMINI_FUNCTION_CALLING_MODE)")
    parser.add_argument("--max-calls", type=int, default=0,
                        help="hard cap on model calls for the whole run (cost guard; 0 = no cap)")
    args = parser.parse_args(argv)

    truststore.inject_into_ssl()  # same as app/main.py: TLS verified against the OS trust store
    settings = Settings()  # type: ignore[call-arg]
    provider = settings.effective_llm_provider
    if provider == "fake":
        print("G0 needs a real LLM provider (gemini or anthropic): the Fake provider is not evidence.")
        return 2
    if args.mode and provider == "gemini":
        settings = settings.model_copy(update={"gemini_function_calling_mode": args.mode})
    llm, _ = create_providers(settings)  # the production provider: key pool, retry policy, no SDK retries
    registry = load_registry()
    system = {name: system_prompt(registry, name) for name in CONTRACTS}
    wanted = set(filter(None, args.cases.split(",")))
    pool = {"calibration": CASES, "heldout": HELDOUT, "all": CASES + HELDOUT}[args.set]
    cases = [c for c in pool if not wanted or c.id in wanted]
    contracts = [c for c in args.contracts.split(",") if c in CONTRACTS]

    out_dir = RESULTS_DIR / f"{datetime.now(UTC):%Y%m%d-%H%M%S}-{args.label}"
    out_dir.mkdir(parents=True)
    records: list[dict] = []
    stopped = None
    with (out_dir / "records.jsonl").open("w", encoding="utf-8") as sink:
        for rep in range(1, args.reps + 1):
            for case in cases:
                for contract in contracts:
                    if args.max_calls and sum(r["llmCalls"] for r in records) + MAX_LLM_CALLS > args.max_calls:
                        stopped = f"call cap {args.max_calls} reached before {case.id}/{contract}/rep{rep}"
                        break
                    try:
                        record = await run_one(case, contract, rep, llm, registry, system, args.pace)
                    except ProviderError as ex:
                        stopped = f"{case.id}/{contract}/rep{rep}: {ex.code}: {ex}"
                        break
                    records.append(record)
                    sink.write(json.dumps(record, ensure_ascii=False, default=str) + "\n")
                    sink.flush()
                    mark = "PASS" if record["score"]["strict"] else ("func" if record["score"]["functional"]
                                                                     else "FAIL")
                    print(f"rep{rep} {case.id} {contract:9} {mark} {record['score']['issues'][:2]}", flush=True)
                if stopped:
                    break
            if stopped:
                break

    summary = {
        "gate": "G0 model_contract_eval", "date": datetime.now(UTC).isoformat(timespec="seconds"),
        "provider": provider, "model": llm.model, "sdk": f"{_SDK[provider]} {version(_SDK[provider])}",
        "promptVersion": PROMPT_VERSION,
        "providerSettings": (
            {"functionCallingMode": settings.gemini_function_calling_mode} if provider == "gemini" else
            {"strictTools": settings.anthropic_strict_tools, "effort": settings.anthropic_effort,
             "thinking": "adaptive", "maxTokens": settings.anthropic_max_tokens}),
        "registry": registry.schema_version, "catalog": "R2.2", "temperature": "provider default",
        "reps": args.reps, "cases": [c.id for c in cases], "contracts": contracts, "paceSeconds": args.pace,
        "stoppedEarly": stopped, "results": summarize(records),
    }
    (out_dir / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=1), encoding="utf-8")
    sys.stdout.reconfigure(encoding="utf-8")
    print(json.dumps(summary, ensure_ascii=False, indent=1))
    print(f"results: {out_dir}")
    return 1 if stopped else 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main(sys.argv[1:])))
