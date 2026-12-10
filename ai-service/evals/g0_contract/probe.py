"""Stage 0a (spec §6.7): SDK/model compatibility probe — a handful of REAL Gemini calls.

Checks that both contracts' declarations are accepted, that native calls carry ids/thought signatures, that a
native function result roundtrip works, whether a JSON response schema can be combined with tools, and what
usage metadata is reported. Run from ai-service/:  uv run python -m evals.g0_contract.probe
"""

import asyncio
import json
import sys
import time
from importlib.metadata import version

import truststore
from google.genai import types

from app.core.config import Settings
from app.providers.gemini_keys import GeminiKeyPool, RetryPolicy
from evals.g0_contract.contracts import CONTRACTS, DESCRIPTIONS, SCHEMAS
from evals.g0_contract.prompt import system_prompt
from evals.g0_contract.registry import load_registry

NON_TOOL_SCHEMA = {
    "type": "object",
    "properties": {"action": {"type": "string", "enum": ["clarify", "respond", "unsupported"]},
                   "text": {"type": "string"}},
    "required": ["action", "text"],
}


def make_pool(settings: Settings) -> GeminiKeyPool:
    return GeminiKeyPool(
        settings.gemini_keys(),
        settings.gemini_timeout_seconds,
        RetryPolicy(max_attempts=settings.gemini_max_attempts,
                    retry_budget_seconds=settings.gemini_retry_budget_seconds,
                    backoff_initial_seconds=settings.gemini_backoff_initial_seconds,
                    backoff_max_seconds=settings.gemini_backoff_max_seconds,
                    rejected_key_cooldown_seconds=settings.gemini_rejected_key_cooldown_seconds),
    )


def tool_config(contract: str) -> types.Tool:
    return types.Tool(function_declarations=[
        types.FunctionDeclaration(name=name, description=DESCRIPTIONS[name], parameters_json_schema=schema)
        for name, schema in SCHEMAS[contract].items()
    ])


def usage(response) -> dict:
    u = response.usage_metadata
    return {"prompt": u.prompt_token_count, "output": u.candidates_token_count,
            "thoughts": u.thoughts_token_count, "total": u.total_token_count} if u else {}


async def main() -> int:
    truststore.inject_into_ssl()  # same as app/main.py: verify TLS against the OS trust store
    settings = Settings()  # type: ignore[call-arg]
    if settings.ai_provider != "gemini":
        print("AI_PROVIDER=gemini is required for the probe (no Fake substitute).")
        return 2
    registry = load_registry()
    system = system_prompt(registry)
    pool = make_pool(settings)
    report: dict = {"sdk": f"google-genai {version('google-genai')}", "model": settings.gemini_model,
                    "systemPromptChars": len(system), "checks": []}

    async def call(contents, config):
        started = time.perf_counter()
        response = await pool.call("generate_content", lambda c: c.aio.models.generate_content(
            model=settings.gemini_model, contents=contents, config=config))
        return response, round((time.perf_counter() - started) * 1000)

    for contract in CONTRACTS:
        for json_mode in (False, True):
            config = types.GenerateContentConfig(
                system_instruction=system,
                tools=[tool_config(contract)],
                automatic_function_calling=types.AutomaticFunctionCallingConfig(disable=True),
                **({"response_mime_type": "application/json", "response_json_schema": NON_TOOL_SCHEMA}
                   if json_mode else {}),
            )
            for message in ("תיק שחור מעור עד 300 שקל, עדיף קל", "תודה רבה!"):
                contents = [types.Content(role="user", parts=[types.Part.from_text(text=message)])]
                entry = {"contract": contract, "jsonMode": json_mode, "message": message}
                try:
                    response, ms = await call(contents, config)
                except Exception as ex:  # report, do not hide
                    entry["error"] = f"{type(ex).__name__}: {ex}"
                    report["checks"].append(entry)
                    continue
                content = response.candidates[0].content
                calls = response.function_calls or []
                entry.update(latencyMs=ms, usage=usage(response),
                             functionCalls=[{"name": fc.name, "id": fc.id, "args": fc.args} for fc in calls],
                             thoughtSignature=any(p.thought_signature for p in content.parts or []),
                             text="".join(p.text for p in content.parts or [] if p.text and not p.thought))
                if calls and message.startswith("תיק"):
                    # Native roundtrip: send the function result back with the call id.
                    fc = calls[0]
                    result = {"status": "no_matches", "coverage": {"eligibleProductCount": 0}, "products": []}
                    contents += [content, types.Content(role="user", parts=[
                        types.Part.from_function_response(name=fc.name, response=result, id=fc.id)])]
                    try:
                        second, ms2 = await call(contents, config)
                        c2 = second.candidates[0].content
                        entry["roundtrip"] = {
                            "latencyMs": ms2, "usage": usage(second),
                            "functionCalls": [f.name for f in second.function_calls or []],
                            "text": "".join(p.text for p in c2.parts or [] if p.text and not p.thought)}
                    except Exception as ex:
                        entry["roundtrip"] = {"error": f"{type(ex).__name__}: {ex}"}
                report["checks"].append(entry)

    sys.stdout.reconfigure(encoding="utf-8")
    print(json.dumps(report, ensure_ascii=False, indent=1, default=str))
    return 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
