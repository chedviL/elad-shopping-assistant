"""NaturalResponseDraft (search spec §17.2, P0 subset): free Hebrew prose plus metadata for the checks.

The model writes the text freely (no template). Exact store numbers (prices, stock, counts) appear in the
text only as placeholders such as {{c1.v1.price}}; .NET fills in the live value. The model declares its
factual claims, but a declaration is a hint for the checks, never proof: the auditor reads the whole text,
declared or not.
"""

import json
import re
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field, ValidationError

DraftAction = Literal["answer", "clarify", "respond", "unsupported"]
ClaimKind = Literal[
    "commercial_fact",
    "direct_fact",
    "comparative_fact",
    "set_claim",
    "negative_claim",
    "text_supported",
    "subjective_judgment",
    "user_context",
]
ClaimOp = Literal["none", "value", "eq", "neq", "lt", "lte", "gt", "gte"]
ClaimScope = Literal["explicit_items", "displayed_items", "all_eligible", "entire_catalog"]
# A reply the code writes itself (fixed text, no store facts): the only conversational route that skips the
# audit.
Conversational = Literal["none", "greeting", "thanks", "capabilities", "identity", "out_of_scope"]

MAX_SEGMENTS = 8
MAX_CLAIMS = 20
MAX_CHARS = 2000

PLACEHOLDER = re.compile(r"\{\{\s*([^{}\s]+)\s*\}\}")

_STR = {"type": "string"}
_REFS = {"type": "array", "items": _STR}

DRAFT_SCHEMA: dict = {
    "type": "object",
    "properties": {
        "action": {
            "type": "string",
            "enum": ["answer", "clarify", "respond", "unsupported"],
            "description": "answer = after a tool result; clarify = one question, no tool; "
            "respond = greeting, thanks or what you can do; unsupported = a request the store cannot handle.",
        },
        "conversational": {
            "type": "string",
            "enum": ["none", "greeting", "thanks", "capabilities", "identity", "out_of_scope"],
            "description": "Set only when the whole reply is a plain greeting, a thank-you answer, what you "
            "can do, who or what you are, or a polite refusal of a request outside shopping: the store "
            "then sends its own fixed "
            "text. "
            '"none" for anything else (any answer, question, explanation or fact).',
        },
        "recommendations": {
            "type": "array",
            "description": "Products presented to the customer, in the order the text mentions them "
            "(up to 5).",
            "items": {
                "type": "object",
                "properties": {"product": _STR, "variant": _STR},
                "required": ["product", "variant"],
                "additionalProperties": False,
            },
        },
        "segments": {
            "type": "array",
            "description": "The message to the customer in natural Hebrew, as 1-6 short paragraphs.",
            "items": {
                "type": "object",
                "properties": {
                    "id": _STR,
                    "text": _STR,
                    "products": {
                        "type": "array",
                        "items": _STR,
                        "description": "Refs of the products this paragraph talks about; [] if none.",
                    },
                },
                "required": ["id", "text", "products"],
                "additionalProperties": False,
            },
        },
        "claims": {
            "type": "array",
            "description": "Every factual statement about a product or the store, and every opinion "
            "about a product.",
            "items": {
                "type": "object",
                "properties": {
                    "segment": _STR,
                    "surface": {"type": "string", "description": "Exact substring of that segment's text."},
                    "kind": {"type": "string", "enum": list(ClaimKind.__args__)},
                    "subjects": _REFS,
                    "facts": _REFS,
                    "evidence": _REFS,
                    "op": {"type": "string", "enum": list(ClaimOp.__args__)},
                    "operands": _REFS,
                    "scope": {"type": "string", "enum": list(ClaimScope.__args__)},
                },
                "required": [
                    "segment",
                    "surface",
                    "kind",
                    "subjects",
                    "facts",
                    "evidence",
                    "op",
                    "operands",
                    "scope",
                ],
                "additionalProperties": False,
            },
        },
    },
    "required": ["action", "conversational", "recommendations", "segments", "claims"],
    "additionalProperties": False,
}


class _Strict(BaseModel):
    model_config = ConfigDict(extra="forbid")


class Recommendation(_Strict):
    product: str = Field(min_length=1, max_length=20)
    variant: str = Field(min_length=1, max_length=20)


class Segment(_Strict):
    id: str = Field(min_length=1, max_length=10)
    text: str = Field(min_length=1)
    # Products the paragraph talks about, by ref: what a deletion removes is decided by refs, never by names.
    products: list[str] = Field(default_factory=list, max_length=6)


class Claim(_Strict):
    segment: str
    surface: str = Field(min_length=1)
    kind: ClaimKind
    subjects: list[str] = Field(default_factory=list, max_length=6)
    facts: list[str] = Field(default_factory=list, max_length=12)
    evidence: list[str] = Field(default_factory=list, max_length=6)
    op: ClaimOp = "none"
    operands: list[str] = Field(default_factory=list, max_length=6)
    scope: ClaimScope = "explicit_items"


class Draft(_Strict):
    action: DraftAction
    conversational: Conversational = "none"
    recommendations: list[Recommendation] = Field(default_factory=list, max_length=5)
    segments: list[Segment] = Field(max_length=MAX_SEGMENTS)
    claims: list[Claim] = Field(default_factory=list, max_length=MAX_CLAIMS)
    dropped_claims: int = 0  # set by parse_draft (declarations with no surface text), never by the model

    def text_of(self, segment_id: str) -> str | None:
        return next((s.text for s in self.segments if s.id == segment_id), None)


_FENCE = re.compile(r"^```(?:json)?\s*|\s*```$", re.MULTILINE)


def parse_draft(raw: str | None) -> tuple[Draft | None, str | None]:
    """(draft, None) or (None, reason). A ```json fence is tolerated; nothing else is guessed."""
    if not raw or not raw.strip():
        return None, "empty"
    try:
        data = json.loads(_FENCE.sub("", raw.strip()))
    except json.JSONDecodeError:
        return None, "not_json"
    dropped = 0
    if isinstance(data, dict) and "dropped_claims" in data:
        return None, "shape:dropped_claims is not a model field"
    if isinstance(data, dict) and isinstance(data.get("claims"), list):
        # A declaration without surface words points at nothing: dropped (and counted), the draft is kept.
        # The audit reads the whole text, so no assertion escapes the check because its declaration was empty.
        kept = [
            c for c in data["claims"] if not (isinstance(c, dict) and not str(c.get("surface", "x")).strip())
        ]
        dropped = len(data["claims"]) - len(kept)
        data = {**data, "claims": kept}
    try:
        draft = Draft.model_validate(data)
    except ValidationError as ex:
        return None, "shape:" + "; ".join(
            f"{'.'.join(str(p) for p in e['loc'])}: {e['msg']}" for e in ex.errors()[:3]
        )
    if not draft.segments:
        return None, "no_segments"
    if dropped:
        draft = draft.model_copy(update={"dropped_claims": dropped})
    if len({s.id for s in draft.segments}) != len(draft.segments):
        return None, "duplicate_segment_id"
    if sum(len(PLACEHOLDER.sub("", s.text)) for s in draft.segments) > MAX_CHARS:
        return None, "too_long"
    return draft, None


def placeholders(text: str) -> list[str]:
    return PLACEHOLDER.findall(text)


def render(text: str, values: dict[str, str]) -> str:
    """Every placeholder replaced by its server display value. The caller checks first that all are known."""
    return PLACEHOLDER.sub(lambda m: values[m.group(1)], text)
