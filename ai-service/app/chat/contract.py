"""The lean tool contract frozen in G0 (search spec §6.2–6.4): declarations sent to the model + strict shape models.

The JSON Schemas are the exact declarations measured in the G0 experiment (`evals/g0_contract/contracts.py`, contract
"lean"); tests/test_chat_contract.py asserts they stay identical. The Pydantic models are what Python enforces before
any .NET call: unknown fields are rejected, never dropped. Business meaning (codes, operators, sources) is validated
again by .NET against the live Registry.
"""

from typing import Any, Literal

from pydantic import BaseModel, ConfigDict, Field

from app.providers.base import ToolSpec

MUST_OPS = ["eq", "neq", "in", "lt", "lte", "gt", "gte", "contains", "not_contains", "contains_any",
            "contains_all", "match_text"]  # fmt: skip
PREF_OPS = ["eq", "in", "contains_any", "contains_all", "lte", "gte", "lower", "higher", "match_text"]
SORTS = ["relevance", "price_asc", "price_desc", "attribute_asc", "attribute_desc"]
QUESTION_KINDS = ["details", "availability", "compare"]

# fmt: off
_SOURCE = {"type": "string", "maxLength": 240,
           "description": "Short exact quote from the user's words that states this requirement."}
_REFERENCE = {
    "type": "object",
    "description": "A product the user refers to, taken only from the displayed products in the context.",
    "properties": {
        "kind": {"type": "string", "enum": ["position", "previous_ref"],
                 "description": "position = 1-based position in the last displayed list; previous_ref = a ref "
                                "id shown in the context."},
        "value": {"type": "string"},
    },
    "required": ["kind", "value"],
}
_COMMON = {
    "semanticQuery": {"type": "string", "maxLength": 300,
                      "description": "Optional open, descriptive need that is NOT expressed by the structured "
                                     "conditions (style, occasion, feel). Used only for ranking, never as a "
                                     "filter."},
    "reference": _REFERENCE,
    "relativePrice": {"type": "string", "enum": ["cheaper", "more_expensive"],
                      "description": "Only with `reference`: cheaper/more expensive than that product."},
    "relativePriceSource": _SOURCE,
    "options": {
        "type": "object",
        "properties": {
            "sortBy": {"type": "string", "enum": SORTS},
            "sortAttribute": {"type": "string", "description": "Numeric attribute key for attribute_asc/desc."},
        },
    },
}
_FIELD_VOCAB = (
    "One of: category, color, color_family, size, effective_price (ILS, sale price if any), on_sale (eq "
    "'true'/'false': the SKU is on sale now), quantity (eq N: at least N units in stock of the same SKU), "
    "attribute.<key> (a Registry attribute key, e.g. attribute.material), capability.<key>, text (a requirement "
    "the catalog has no field for)."
)
# G0 froze the lean contract with the field list before on_sale/quantity were offered (G8 F1); that list is the
# only difference from the G0 declarations (tests/test_chat_contract.py).
G0_FIELD_VOCAB = (
    "One of: category, color, color_family, size, effective_price (ILS, sale price if any), attribute.<key> "
    "(a Registry attribute key, e.g. attribute.material), text (a requirement the catalog has no field for)."
)
_CLAUSE = {
    "type": "object",
    "properties": {
        "field": {"type": "string", "description": _FIELD_VOCAB},
        "operator": {"type": "string", "enum": MUST_OPS,
                     "description": "eq/neq/in for codes; lt/lte/gt/gte for numbers (lte = 'up to', lt = "
                                    "'less than'); contains/not_contains/contains_any/contains_all for list "
                                    "attributes; match_text only for field=text."},
        "values": {"type": "array", "items": {"type": "string", "maxLength": 240}, "minItems": 1,
                   "maxItems": 20,
                   "description": "Codes from the catalog, numbers as decimal strings ('300'), booleans as "
                                  "'true'/'false', sizes as system:label ('footwear_eu:38'). For text: the "
                                  "requirement in the user's words."},
        "sourceText": _SOURCE,
        "unit": {"type": "string", "description": "Only for numbers given in a unit other than the attribute's."},
    },
    "required": ["field", "operator", "values", "sourceText"],
}
_PREF = {
    "type": "object",
    "properties": {
        "field": {"type": "string", "description": _FIELD_VOCAB},
        "operator": {"type": "string", "enum": PREF_OPS,
                     "description": "lower/higher = prefer lower/higher values of a numeric field (values=[])."},
        "values": {"type": "array", "items": {"type": "string", "maxLength": 240}, "maxItems": 20},
        "sourceText": _SOURCE,
        "unit": {"type": "string"},
    },
    "required": ["field", "operator", "values", "sourceText"],
}
_PREFERENCES = {"type": "array", "maxItems": 12, "items": _PREF}


def _closed(schema: Any) -> Any:
    """Deep copy with additionalProperties: false on every object."""
    if isinstance(schema, dict):
        out = {k: _closed(v) for k, v in schema.items()}
        if out.get("type") == "object":
            out["additionalProperties"] = False
        return out
    if isinstance(schema, list):
        return [_closed(v) for v in schema]
    return schema


SEARCH_SCHEMA = _closed({
    "type": "object",
    "properties": {
        "branches": {
            "type": "array", "maxItems": 2,
            "description": "Alternatives joined by OR (usually one). Each branch's `must` conditions are joined "
                           "by AND and must hold for the same product variant.",
            "items": {"type": "object",
                      "properties": {"must": {"type": "array", "maxItems": 12, "items": _CLAUSE}},
                      "required": ["must"]},
        },
        "preferences": _PREFERENCES,
        **_COMMON,
    },
    "required": ["branches"],
})
REFINE_SCHEMA = _closed({
    "type": "object",
    "properties": {
        "changes": {
            "type": "array", "maxItems": 12,
            "description": "Changes to the active search; every condition not mentioned stays as it is. Empty "
                           "only when the customer asks for other options with no change.",
            "items": {
                "type": "object",
                "properties": {
                    "operation": {"type": "string", "enum": ["add", "replace", "remove", "expand"],
                                  "description": "add a condition; replace the condition on this field; "
                                                 "remove every condition on this field; expand = also allow "
                                                 "these values."},
                    "field": {"type": "string", "description": _FIELD_VOCAB},
                    "clauses": {"type": "array", "maxItems": 6, "items": _CLAUSE,
                                "description": "New conditions (empty only for remove)."},
                    "sourceText": _SOURCE,
                },
                "required": ["operation", "field", "clauses", "sourceText"],
            },
        },
        "alternatives": {"type": "boolean",
                         "description": "true when the customer asks for other/different options than the "
                                        "ones shown (keep the active conditions)."},
        "preferences": _PREFERENCES,
        "removePreferenceFields": {"type": "array", "items": {"type": "string"}, "maxItems": 12},
        **_COMMON,
    },
    "required": ["changes"],
})
GET_SCHEMA = _closed({
    "type": "object",
    "properties": {
        "references": {"type": "array", "minItems": 1, "maxItems": 5, "items": _REFERENCE},
        "questionKind": {"type": "string", "enum": QUESTION_KINDS},
        "variantConstraints": {"type": "array", "maxItems": 6, "items": _CLAUSE,
                               "description": "Optional color/size of interest (fields color, size only)."},
    },
    "required": ["references", "questionKind"],
})

SEARCH_DESCRIPTION = (
    "Search the store catalog. Every condition must come from the user's words; never add a condition the "
    "user did not state (no invented budget, size, color or category). Hard requirements go in branches; "
    "wishes ('preferably', 'if possible', 'עדיף', 'רצוי') go in preferences. The server validates everything "
    "against the catalog and returns live products."
)
REFINE_DESCRIPTION = (
    "Change the ACTIVE search shown in the context: send only what the customer changes (add, replace, remove "
    "or expand a condition); everything else stays. For a different kind of product use search_products "
    "instead (a new search inherits nothing)."
)
GET_DESCRIPTION = (
    "Live details, availability or comparison for products already shown to the user (by position or ref). "
    "Use it for questions about a displayed product; never with an id you invented."
)
# fmt: on

SEARCH_PRODUCTS = "search_products"
REFINE_SEARCH = "refine_search"
GET_PRODUCTS = "get_products"

TOOLS: list[ToolSpec] = [
    ToolSpec(SEARCH_PRODUCTS, SEARCH_DESCRIPTION, SEARCH_SCHEMA),
    ToolSpec(REFINE_SEARCH, REFINE_DESCRIPTION, REFINE_SCHEMA),
    ToolSpec(GET_PRODUCTS, GET_DESCRIPTION, GET_SCHEMA),
]

# --------------------------------------------------------------------------------------- strict shape models


class _Strict(BaseModel):
    model_config = ConfigDict(extra="forbid")


class Reference(_Strict):
    kind: Literal["position", "previous_ref"]
    value: str = Field(min_length=1, max_length=40)


class Options(_Strict):
    sortBy: Literal["relevance", "price_asc", "price_desc", "attribute_asc", "attribute_desc"] = "relevance"
    sortAttribute: str | None = None


class Clause(_Strict):
    field: str = Field(min_length=1, max_length=60)
    operator: Literal[*MUST_OPS]  # type: ignore[valid-type]
    values: list[str] = Field(min_length=1, max_length=20)
    sourceText: str = Field(min_length=1, max_length=240)
    unit: str | None = None


class Preference(_Strict):
    field: str = Field(min_length=1, max_length=60)
    operator: Literal[*PREF_OPS]  # type: ignore[valid-type]
    values: list[str] = Field(default_factory=list, max_length=20)
    sourceText: str = Field(min_length=1, max_length=240)
    unit: str | None = None


class Branch(_Strict):
    must: list[Clause] = Field(max_length=12)


class Delta(_Strict):
    operation: Literal["add", "replace", "remove", "expand"]
    field: str
    clauses: list[Clause] = Field(default_factory=list, max_length=6)
    sourceText: str = Field(min_length=1, max_length=240)


class _Common(_Strict):
    semanticQuery: str | None = Field(default=None, max_length=300)
    reference: Reference | None = None
    relativePrice: Literal["cheaper", "more_expensive"] | None = None
    relativePriceSource: str | None = Field(default=None, max_length=240)
    options: Options | None = None
    preferences: list[Preference] = Field(default_factory=list, max_length=12)


class SearchArgs(_Common):
    branches: list[Branch] = Field(min_length=1, max_length=2)


class RefineArgs(_Common):
    changes: list[Delta] = Field(max_length=12)
    alternatives: bool = False
    removePreferenceFields: list[str] = Field(default_factory=list, max_length=12)


class GetArgs(_Strict):
    references: list[Reference] = Field(min_length=1, max_length=5)
    questionKind: Literal["details", "availability", "compare"]
    variantConstraints: list[Clause] = Field(default_factory=list, max_length=6)


SHAPES: dict[str, type[BaseModel]] = {
    SEARCH_PRODUCTS: SearchArgs,
    REFINE_SEARCH: RefineArgs,
    GET_PRODUCTS: GetArgs,
}


def wire(model: BaseModel) -> dict[str, Any]:
    """The validated arguments as .NET expects them: omitted = absent (never null), defaults not invented.

    One exception: every clause carries `values` (the contract requires it; a model may omit it for lower/higher,
    which take none), so an omitted list is sent as the empty list it means."""
    return _with_values(model.model_dump(mode="json", exclude_none=True, exclude_unset=True))


def _with_values(node: Any) -> Any:
    if isinstance(node, list):
        return [_with_values(v) for v in node]
    if isinstance(node, dict):
        out = {k: _with_values(v) for k, v in node.items()}
        if "operator" in out and "field" in out and "values" not in out:
            out["values"] = []
        return out
    return node
