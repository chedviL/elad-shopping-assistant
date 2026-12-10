"""Per-request call budget, owned by code (never by the model or an SDK).

- A hard cap on model calls for the whole request (spec §18.2: at most 4 LLM calls per turn).
- A cap on tool executions.
- A repeated tool call — same tool, same arguments, already executed in this request — is not executed
  again: the model gets a typed `duplicate_call` result pointing at the earlier answer. This stops a model
  that searches again instead of answering, without hiding anything from it.
"""

import json
from dataclasses import dataclass, field
from typing import Any

from app.providers.base import ToolCall


class BudgetExceededError(Exception):
    """No model call may start: the request's call budget is spent."""


def _key(call: ToolCall) -> str:
    return call.name + ":" + json.dumps(call.args, sort_keys=True, ensure_ascii=False, separators=(",", ":"))


DUPLICATE_RESULT: dict[str, Any] = {
    "status": "duplicate_call",
    "error": {
        "code": "duplicate_call",
        "details": "This exact call was already executed in this turn; its result is above. Answer the "
        "customer from it instead of calling again.",
        "recoverable": False,
    },
}


@dataclass
class CallGuard:
    max_llm_calls: int
    max_tool_calls: int
    llm_calls: int = 0
    tool_calls: int = 0
    _seen: set[str] = field(default_factory=set)

    def before_llm_call(self) -> None:
        if self.llm_calls >= self.max_llm_calls:
            raise BudgetExceededError(f"LLM call budget ({self.max_llm_calls}) spent")
        self.llm_calls += 1

    def admit_tool_call(self, call: ToolCall) -> dict[str, Any] | None:
        """None = execute it. Otherwise the result to return to the model instead of executing."""
        key = _key(call)
        if key in self._seen:
            return DUPLICATE_RESULT
        if self.tool_calls >= self.max_tool_calls:
            return {"status": "budget_exhausted", "error": {"code": "budget_exhausted", "recoverable": False}}
        self._seen.add(key)
        self.tool_calls += 1
        return None
