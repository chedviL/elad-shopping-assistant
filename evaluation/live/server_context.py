"""The server-side conversation context of the product, ported line by line for the evaluation (no product import).

Source: backend/Shopping.Application/Conversations/ConversationService.cs (ff95816): BuildRequest + ConversationState.After.
  * recentMessages = the last 8 stored messages BEFORE this turn (user and assistant), text truncated to 2000, id = message id;
  * activeSearch   = the previous reply's activeSearch when it is a JSON object, else none (technical_error keeps the state);
  * displayedProducts = replaced only when the reply shows cards AND displayedList == "replace" (max 20, in shown order,
    position i+1, ref d{i+1}, colorCode none, messageId = the assistant message); otherwise the previous list is kept;
  * public cards = cards with a non-empty nameHe (ConversationService.PublicCards).

Used two ways: (1) in --mode public it is computed next to the real server and compared with the request .NET actually sent
(contextParity per turn), so a divergence of this port is visible; (2) in --mode direct it builds the request itself.
"""

from __future__ import annotations

import uuid
from typing import Any

RECENT_MESSAGES = 8
MAX_DISPLAYED = 20
MAX_MESSAGE_LENGTH = 2000


class ServerContext:
    def __init__(self) -> None:
        self.history: list[dict[str, Any]] = []  # stored messages: {role, text, id}
        self.active_search: dict[str, Any] | None = None
        self.displayed: list[dict[str, Any]] = []

    def request(self, message: str, client_message_id: str) -> dict[str, Any]:
        """The AiChatRequest fields (camelCase, as .NET serializes them) for the next turn."""
        recent = [{"role": m["role"], "text": m["text"][:MAX_MESSAGE_LENGTH], "messageId": m["id"]}
                  for m in self.history[-RECENT_MESSAGES:]]
        return {"originalMessageId": client_message_id, "message": message, "recentMessages": recent,
                "activeSearch": self.active_search, "displayedProducts": [dict(d) for d in self.displayed]}

    def after(self, message: str, reply: dict[str, Any]) -> None:
        """Stores the turn and moves the state like ConversationService.SendAsync + ConversationState.After."""
        user_id, assistant_id = uuid.uuid4().hex, uuid.uuid4().hex
        self.history += [{"role": "user", "text": message, "id": user_id},
                         {"role": "assistant", "text": reply.get("text") or "", "id": assistant_id}]
        if reply.get("replyKind") == "technical_error":
            return
        shown = public_cards(reply.get("products"))[:MAX_DISPLAYED]
        if shown and reply.get("displayedList") == "replace":
            self.displayed = [{"position": i + 1, "ref": f"d{i + 1}", "productId": p["productId"], "variantId": p.get("variantId"),
                               "nameHe": p["nameHe"], "colorCode": None, "effectivePrice": p.get("effectivePrice"),
                               "messageId": assistant_id} for i, p in enumerate(shown)]
        active = reply.get("activeSearch")
        self.active_search = active if isinstance(active, dict) else None


def public_cards(cards: list[dict[str, Any]] | None) -> list[dict[str, Any]]:
    return [c for c in (cards or []) if c.get("nameHe")]


def parity(expected: dict[str, Any], actual: dict[str, Any]) -> dict[str, Any]:
    """Compares this port with the request the server built. Message ids are server-generated and not compared."""
    diffs = []
    exp_recent = [(m["role"], m["text"]) for m in expected["recentMessages"]]
    act_recent = [(m.get("role"), m.get("text")) for m in actual.get("recentMessages") or []]
    if exp_recent != act_recent:
        diffs.append("recentMessages")
    if (expected["activeSearch"] or None) != (actual.get("activeSearch") or None):
        diffs.append("activeSearch")
    key = lambda d: (d.get("position"), str(d.get("productId")), str(d.get("variantId")), d.get("effectivePrice"))  # noqa: E731
    if [key(d) for d in expected["displayedProducts"]] != [key(d) for d in actual.get("displayedProducts") or []]:
        diffs.append("displayedProducts")
    return {"ok": not diffs, "diffs": diffs}
