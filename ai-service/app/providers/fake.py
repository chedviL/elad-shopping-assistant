"""Deterministic Fake providers: run the whole pipeline without an API key, and power unit tests.

They are clearly labeled 'fake' in every response, so their output is never mistaken for a real model.
"""

import hashlib
import math
import re

from app.providers.base import LlmTurn, ToolCall, ToolResult, ToolSpec

_SKU = re.compile(r"\bSKL-\d{3}\b", re.IGNORECASE)
_WORD = re.compile(r"\w+", re.UNICODE)


class FakeLlm:
    """Calls the first tool when the message contains a test SKU, then answers from a template."""

    name = "fake"
    model = "fake-llm"

    def start(
        self, *, system: str, user_message: str, tools: list[ToolSpec], response_schema: dict | None = None
    ) -> "FakeConversation":
        return FakeConversation(user_message, tools)


class FakeConversation:
    def __init__(self, user_message: str, tools: list[ToolSpec]) -> None:
        self._message = user_message
        self._tools = tools

    async def next(
        self,
        tool_results: list[ToolResult] | None = None,
        *,
        allow_tools: bool = True,
        note: str | None = None,
    ) -> LlmTurn:
        if tool_results:
            return LlmTurn(text=_template_answer(tool_results[0].response))
        match = _SKU.search(self._message)
        if match and self._tools:
            return LlmTurn(
                text=None, tool_calls=[ToolCall(name=self._tools[0].name, args={"sku": match.group(0)})]
            )
        return LlmTurn(text='(Fake) לא זוהה מק"ט בהודעה. נסו למשל: מה המחיר של SKL-001?')


def _template_answer(result: dict) -> str:
    if "error" in result:  # a failed tool is never reported as "not found"
        return '(Fake) לא ניתן היה לבדוק את המק"ט כרגע (תקלה בכלי).'
    item = result.get("item")
    if result.get("status") != "found" or not item:
        return '(Fake) המק"ט לא נמצא בקטלוג הבדיקה.'
    availability = "במלאי" if item["inStock"] else "אזל מהמלאי"
    return f"(Fake) {item['nameHe']}: {item['price']} ₪, {availability}."


class FakeEmbedder:
    """Hashed bag-of-words vector: shared words → smaller cosine distance. Not semantic, but deterministic."""

    name = "fake"

    def __init__(self, dimensions: int) -> None:
        self.dimensions = dimensions
        self.model = f"fake-hash-{dimensions}"
        self.profile = "hash-bow-v1"

    async def embed_query(self, text: str) -> list[float]:
        return self._vector(text)

    async def embed_document(self, text: str) -> list[float]:
        return self._vector(text)

    def _vector(self, text: str) -> list[float]:
        vector = [0.0] * self.dimensions
        for word in _WORD.findall(text.lower()):
            digest = hashlib.blake2b(word.encode(), digest_size=8).digest()
            index = int.from_bytes(digest[:4], "little") % self.dimensions
            vector[index] += 1.0 if digest[4] % 2 == 0 else -1.0
        norm = math.sqrt(sum(v * v for v in vector))
        if norm == 0:
            vector[0] = 1.0  # a zero vector has no direction; keep the output valid
            return vector
        return [v / norm for v in vector]
