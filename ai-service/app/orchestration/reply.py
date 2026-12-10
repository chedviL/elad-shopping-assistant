"""The assistant's final (non-tool) reply: a small provider-neutral contract.

Only the frame is fixed (what kind of reply this is); `text` is free Hebrew prose written by the model, so
structure never constrains the wording. Providers that can enforce a JSON shape next to tools get
REPLY_SCHEMA as a constraint (Anthropic: structured output); the others are asked for it in the prompt and
parse_reply() checks it the same way for everyone.
"""

import json
import re
from dataclasses import dataclass
from typing import Literal

ReplyAction = Literal["clarify", "respond", "unsupported"]
REPLY_ACTIONS: tuple[ReplyAction, ...] = ("clarify", "respond", "unsupported")

REPLY_SCHEMA: dict = {
    "type": "object",
    "properties": {
        "action": {
            "type": "string",
            "enum": list(REPLY_ACTIONS),
            "description": "clarify = one question to the customer; respond = an answer; unsupported = a "
            "request the store cannot handle.",
        },
        "text": {"type": "string", "description": "The message to the customer, in natural Hebrew."},
    },
    "required": ["action", "text"],
    "additionalProperties": False,
}

_FENCE = re.compile(r"^```(?:json)?\s*|\s*```$", re.MULTILINE)


@dataclass(frozen=True)
class Reply:
    action: ReplyAction
    text: str


def parse_reply(raw: str | None) -> Reply | None:
    """The reply if it matches REPLY_SCHEMA (a ```json fence is tolerated), else None — never a guess."""
    if not raw:
        return None
    try:
        data = json.loads(_FENCE.sub("", raw.strip()))
    except json.JSONDecodeError:
        return None
    if not isinstance(data, dict) or set(data) != {"action", "text"}:
        return None
    action, text = data["action"], data["text"]
    if action not in REPLY_ACTIONS or not isinstance(text, str) or not text.strip():
        return None
    return Reply(action=action, text=text.strip())
