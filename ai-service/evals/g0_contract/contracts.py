"""The two candidate wire contracts for search_products / get_products (search spec §6.2–6.4, §6.7).

A — "simple":     uniform SimpleClause {field, operator, values[], sourceText}; branches = OR of AND.
B — "corefirst":  named core fields (categories, colors, sizes, price) + the same clause for dynamic attributes.

Both are mapped by `canonicalize` into one comparable form (atoms), so the experiment scores the same business
requirements regardless of the wire shape. Validation against the Registry here stands in for the .NET
normalizer (G1); it is strict on purpose: an unknown field/code/operator is an error, never a silent drop.
"""

from dataclasses import dataclass, field
from decimal import Decimal, InvalidOperation
from typing import Any, Literal

from pydantic import BaseModel, ConfigDict, Field, ValidationError

from evals.g0_contract.registry import Registry

ContractName = Literal["simple", "corefirst", "lean"]
CONTRACTS: tuple[ContractName, ...] = ("simple", "corefirst", "lean")

GOALS = ["discover", "filter", "refine", "alternatives"]
CONTEXT_ACTIONS = ["new", "refine", "alternatives"]
MUST_OPS = ["eq", "neq", "in", "lt", "lte", "gt", "gte", "contains", "not_contains", "contains_any",
            "contains_all", "match_text"]
PREF_OPS = ["eq", "in", "contains_any", "contains_all", "lte", "gte", "lower", "higher", "match_text"]
SORTS = ["relevance", "price_asc", "price_desc", "attribute_asc", "attribute_desc"]
QUESTION_KINDS = ["details", "availability", "compare"]

# ---------------------------------------------------------------------------------------------------------------
# JSON Schemas sent to Gemini (shared pieces)
# ---------------------------------------------------------------------------------------------------------------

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
_SEARCH_COMMON = {
    "goal": {"type": "string", "enum": GOALS},
    "contextAction": {"type": "string", "enum": CONTEXT_ACTIONS,
                      "description": "new = a new search that inherits nothing; refine = change the active "
                                     "search (send only the changes); alternatives = other options for the "
                                     "active search."},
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
_SEARCH_DESCRIPTION = (
    "Search the store catalog. Every condition must come from the user's words; never add a condition the "
    "user did not state (no invented budget, size, color or category). Hard requirements go in branches; "
    "wishes ('preferably', 'if possible', 'עדיף', 'רצוי') go in preferences. The server validates everything "
    "against the catalog and returns live products."
)
_GET_DESCRIPTION = (
    "Live details, availability or comparison for products already shown to the user (by position or ref). "
    "Use it for questions about a displayed product; never with an id you invented."
)

# --- Contract A: SimpleClause ----------------------------------------------------------------------------------

_FIELD_VOCAB = (
    "One of: category, color, color_family, size, effective_price (ILS, sale price if any), attribute.<key> "
    "(a Registry attribute key, e.g. attribute.material), text (a requirement the catalog has no field for)."
)
_A_CLAUSE = {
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
_A_PREF = {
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
SIMPLE_SEARCH_SCHEMA = {
    "type": "object",
    "properties": {
        **_SEARCH_COMMON,
        "branches": {
            "type": "array", "maxItems": 2,
            "description": "new only: alternatives joined by OR (usually one). Each branch's `must` conditions "
                           "are joined by AND and must hold for the same product variant. Empty for refine.",
            "items": {"type": "object",
                      "properties": {"must": {"type": "array", "maxItems": 12, "items": _A_CLAUSE}},
                      "required": ["must"]},
        },
        "changes": {
            "type": "array", "maxItems": 12,
            "description": "refine/alternatives only: changes to the active search. Empty for new.",
            "items": {
                "type": "object",
                "properties": {
                    "operation": {"type": "string", "enum": ["add", "replace", "remove", "expand"],
                                  "description": "add a condition; replace the condition on this field; "
                                                 "remove every condition on this field; expand = also allow "
                                                 "these values."},
                    "field": {"type": "string", "description": _FIELD_VOCAB},
                    "clauses": {"type": "array", "maxItems": 6, "items": _A_CLAUSE,
                                "description": "New conditions (empty only for remove)."},
                    "sourceText": _SOURCE,
                },
                "required": ["operation", "field", "clauses", "sourceText"],
            },
        },
        "preferences": {"type": "array", "maxItems": 12, "items": _A_PREF},
        "removePreferenceFields": {"type": "array", "items": {"type": "string"}, "maxItems": 12},
    },
    "required": ["goal", "contextAction", "branches", "changes"],
}
SIMPLE_GET_SCHEMA = {
    "type": "object",
    "properties": {
        "references": {"type": "array", "minItems": 1, "maxItems": 5, "items": _REFERENCE},
        "questionKind": {"type": "string", "enum": QUESTION_KINDS},
        "variantConstraints": {"type": "array", "maxItems": 6, "items": _A_CLAUSE,
                               "description": "Optional color/size of interest (fields color, size only)."},
        "requestedFields": {"type": "array", "items": {"type": "string"}, "maxItems": 10},
    },
    "required": ["references", "questionKind"],
}

# --- Contract B: core-first ------------------------------------------------------------------------------------

_B_CODES = {"type": "object",
            "properties": {"codes": {"type": "array", "items": {"type": "string"}, "minItems": 1, "maxItems": 20},
                           "sourceText": _SOURCE},
            "required": ["codes", "sourceText"]}
_B_ATTRIBUTE = {
    "type": "object",
    "properties": {
        "key": {"type": "string", "description": "A Registry attribute key, e.g. material."},
        "operator": {"type": "string", "enum": MUST_OPS[:-1] + ["lower", "higher"],
                     "description": "eq/neq/in for codes and booleans; lt/lte/gt/gte for numbers; contains/"
                                    "not_contains/contains_any/contains_all for list attributes; lower/higher "
                                    "only in preferences (values=[])."},
        "values": {"type": "array", "items": {"type": "string"}, "maxItems": 20,
                   "description": "Codes, numbers as decimal strings, booleans as 'true'/'false'."},
        "unit": {"type": "string", "description": "Only for numbers given in a unit other than the attribute's."},
        "sourceText": _SOURCE,
    },
    "required": ["key", "operator", "values", "sourceText"],
}
_B_CONDITIONS = {
    "type": "object",
    "properties": {
        "categories": {**_B_CODES, "description": "Category codes (a category includes its sub-categories)."},
        "colors": {**_B_CODES, "description": "Exact color codes, any of them."},
        "colorFamilies": {**_B_CODES, "description": "Color families (e.g. blue = all blue shades)."},
        "excludeColors": {**_B_CODES, "description": "Color codes that must NOT be the variant's color."},
        "sizes": {"type": "object",
                  "properties": {"system": {"type": "string",
                                            "enum": ["clothing_alpha", "clothing_eu", "kids_eu", "footwear_eu"]},
                                 "labels": {"type": "array", "items": {"type": "string"}, "minItems": 1},
                                 "sourceText": _SOURCE},
                  "required": ["system", "labels", "sourceText"]},
        "price": {"type": "object",
                  "description": "Effective price in ILS (sale price if any). Numbers as decimal strings.",
                  "properties": {"min": {"type": "string"},
                                 "minInclusive": {"type": "boolean", "description": "default true"},
                                 "max": {"type": "string"},
                                 "maxInclusive": {"type": "boolean",
                                                  "description": "true for 'up to' (default), false for 'less "
                                                                 "than'."},
                                 "sourceText": _SOURCE},
                  "required": ["sourceText"]},
        "attributes": {"type": "array", "maxItems": 12, "items": _B_ATTRIBUTE},
        "textRequirements": {"type": "array", "maxItems": 6,
                             "description": "Requirements the catalog has no field for, in the user's words.",
                             "items": {"type": "object",
                                       "properties": {"text": {"type": "string", "maxLength": 240},
                                                      "sourceText": _SOURCE},
                                       "required": ["text", "sourceText"]}},
    },
}
COREFIRST_SEARCH_SCHEMA = {
    "type": "object",
    "properties": {
        **_SEARCH_COMMON,
        "branches": {"type": "array", "maxItems": 2, "items": _B_CONDITIONS,
                     "description": "new only: hard requirements. Usually one object; two objects = OR between "
                                    "them. Inside one object everything is AND and must hold for the same "
                                    "product variant. Empty for refine."},
        "preferences": {**_B_CONDITIONS, "description": "Wishes, not requirements (same shape)."},
        "refine": {
            "type": "object",
            "description": "refine/alternatives only: changes to the active search.",
            "properties": {
                "set": {**_B_CONDITIONS, "description": "Fields given here REPLACE the same fields in the active "
                                                        "search (to add a color, give the full new list)."},
                "removeFields": {"type": "array", "items": {"type": "string"},
                                 "description": "Fields to drop entirely: categories, colors, colorFamilies, "
                                                "excludeColors, sizes, price, textRequirements or "
                                                "attribute.<key>."},
                "sourceText": _SOURCE,
            },
            "required": ["sourceText"],
        },
    },
    "required": ["goal", "contextAction", "branches"],
}
COREFIRST_GET_SCHEMA = {
    "type": "object",
    "properties": {
        "references": {"type": "array", "minItems": 1, "maxItems": 5, "items": _REFERENCE},
        "questionKind": {"type": "string", "enum": QUESTION_KINDS},
        "variant": {"type": "object", "description": "Optional color/size of interest.",
                    "properties": {k: _B_CONDITIONS["properties"][k]
                                   for k in ("colors", "excludeColors", "sizes")}},
        "requestedFields": {"type": "array", "items": {"type": "string"}, "maxItems": 10},
    },
    "required": ["references", "questionKind"],
}

# --- Contract A-lean: SimpleClause with fewer required fields (designed from the calibration failures) --------
# Calibration showed both contracts losing most runs to SHAPE errors, not to misunderstanding: required fields
# the model did not fill (goal, contextAction, branches on refine). A-lean removes them by design instead of
# prompting harder: no `goal` (redundant), and the search/refine split is the tool choice itself
# (search_products = new search, refine_search = change the active one). Every object is closed
# (additionalProperties: false) and the optional-field count stays within strict-tool limits of other
# providers, so the same contract can run in a strict/constrained mode elsewhere.


def _closed(schema: dict) -> dict:
    """Deep copy with additionalProperties: false on every object."""
    if isinstance(schema, dict):
        out = {k: _closed(v) for k, v in schema.items()}
        if out.get("type") == "object":
            out["additionalProperties"] = False
        return out
    if isinstance(schema, list):
        return [_closed(v) for v in schema]
    return schema


_LEAN_COMMON = {k: v for k, v in _SEARCH_COMMON.items() if k not in ("goal", "contextAction")}
LEAN_SEARCH_SCHEMA = _closed({
    "type": "object",
    "properties": {
        "branches": SIMPLE_SEARCH_SCHEMA["properties"]["branches"] | {
            "description": "Alternatives joined by OR (usually one). Each branch's `must` conditions are joined "
                           "by AND and must hold for the same product variant."},
        "preferences": SIMPLE_SEARCH_SCHEMA["properties"]["preferences"],
        **_LEAN_COMMON,
    },
    "required": ["branches"],
})
LEAN_REFINE_SCHEMA = _closed({
    "type": "object",
    "properties": {
        "changes": SIMPLE_SEARCH_SCHEMA["properties"]["changes"] | {
            "description": "Changes to the active search; every condition not mentioned stays as it is. Empty "
                           "only when the customer asks for other options with no change."},
        "alternatives": {"type": "boolean",
                         "description": "true when the customer asks for other/different options than the "
                                        "ones shown (keep the active conditions)."},
        "preferences": SIMPLE_SEARCH_SCHEMA["properties"]["preferences"],
        "removePreferenceFields": SIMPLE_SEARCH_SCHEMA["properties"]["removePreferenceFields"],
        **_LEAN_COMMON,
    },
    "required": ["changes"],
})
# No requestedFields: get_products returns the whole live card; the field had no fixed vocabulary.
LEAN_GET_SCHEMA = _closed({**SIMPLE_GET_SCHEMA, "properties": {
    k: v for k, v in SIMPLE_GET_SCHEMA["properties"].items() if k != "requestedFields"}})
_REFINE_DESCRIPTION = (
    "Change the ACTIVE search shown in the context: send only what the customer changes (add, replace, remove "
    "or expand a condition); everything else stays. For a different kind of product use search_products "
    "instead (a new search inherits nothing)."
)

SCHEMAS: dict[ContractName, dict[str, dict]] = {
    "simple": {"search_products": SIMPLE_SEARCH_SCHEMA, "get_products": SIMPLE_GET_SCHEMA},
    "corefirst": {"search_products": COREFIRST_SEARCH_SCHEMA, "get_products": COREFIRST_GET_SCHEMA},
    "lean": {"search_products": LEAN_SEARCH_SCHEMA, "refine_search": LEAN_REFINE_SCHEMA,
             "get_products": LEAN_GET_SCHEMA},
}
DESCRIPTIONS = {"search_products": _SEARCH_DESCRIPTION, "get_products": _GET_DESCRIPTION,
                "refine_search": _REFINE_DESCRIPTION}

# ---------------------------------------------------------------------------------------------------------------
# Strict shape models (unknown fields rejected) — what the Python adapter would enforce
# ---------------------------------------------------------------------------------------------------------------


class _Strict(BaseModel):
    model_config = ConfigDict(extra="forbid")


class Reference(_Strict):
    kind: Literal["position", "previous_ref"]
    value: str = Field(min_length=1, max_length=40)


class Options(_Strict):
    sortBy: Literal["relevance", "price_asc", "price_desc", "attribute_asc", "attribute_desc"] = "relevance"
    sortAttribute: str | None = None


class _SearchCommon(_Strict):
    goal: Literal["discover", "filter", "refine", "alternatives"]
    contextAction: Literal["new", "refine", "alternatives"]
    semanticQuery: str | None = Field(default=None, max_length=300)
    reference: Reference | None = None
    relativePrice: Literal["cheaper", "more_expensive"] | None = None
    relativePriceSource: str | None = Field(default=None, max_length=240)
    options: Options | None = None


class AClause(_Strict):
    field: str = Field(min_length=1, max_length=60)
    operator: Literal[*MUST_OPS]  # type: ignore[valid-type]
    values: list[str] = Field(min_length=1, max_length=20)
    sourceText: str = Field(min_length=1, max_length=240)
    unit: str | None = None


class APref(_Strict):
    field: str = Field(min_length=1, max_length=60)
    operator: Literal[*PREF_OPS]  # type: ignore[valid-type]
    values: list[str] = Field(default_factory=list, max_length=20)
    sourceText: str = Field(min_length=1, max_length=240)
    unit: str | None = None


class ABranch(_Strict):
    must: list[AClause] = Field(max_length=12)


class ADelta(_Strict):
    operation: Literal["add", "replace", "remove", "expand"]
    field: str
    clauses: list[AClause] = Field(default_factory=list, max_length=6)
    sourceText: str = Field(min_length=1, max_length=240)


class ASearch(_SearchCommon):
    branches: list[ABranch] = Field(max_length=2)
    changes: list[ADelta] = Field(default_factory=list, max_length=12)
    preferences: list[APref] = Field(default_factory=list, max_length=12)
    removePreferenceFields: list[str] = Field(default_factory=list, max_length=12)


class AGet(_Strict):
    references: list[Reference] = Field(min_length=1, max_length=5)
    questionKind: Literal["details", "availability", "compare"]
    variantConstraints: list[AClause] = Field(default_factory=list, max_length=6)
    requestedFields: list[str] = Field(default_factory=list, max_length=10)


class BCodes(_Strict):
    codes: list[str] = Field(min_length=1, max_length=20)
    sourceText: str = Field(min_length=1, max_length=240)


class BSizes(_Strict):
    system: Literal["clothing_alpha", "clothing_eu", "kids_eu", "footwear_eu"]
    labels: list[str] = Field(min_length=1, max_length=20)
    sourceText: str = Field(min_length=1, max_length=240)


class BPrice(_Strict):
    min: str | None = None
    minInclusive: bool = True
    max: str | None = None
    maxInclusive: bool = True
    sourceText: str = Field(min_length=1, max_length=240)


class BAttribute(_Strict):
    key: str = Field(min_length=1, max_length=60)
    operator: Literal[*(MUST_OPS[:-1] + ["lower", "higher"])]  # type: ignore[valid-type]
    values: list[str] = Field(default_factory=list, max_length=20)
    unit: str | None = None
    sourceText: str = Field(min_length=1, max_length=240)


class BText(_Strict):
    text: str = Field(min_length=1, max_length=240)
    sourceText: str = Field(min_length=1, max_length=240)


class BConditions(_Strict):
    categories: BCodes | None = None
    colors: BCodes | None = None
    colorFamilies: BCodes | None = None
    excludeColors: BCodes | None = None
    sizes: BSizes | None = None
    price: BPrice | None = None
    attributes: list[BAttribute] = Field(default_factory=list, max_length=12)
    textRequirements: list[BText] = Field(default_factory=list, max_length=6)


class BRefine(_Strict):
    set: BConditions | None = None
    removeFields: list[str] = Field(default_factory=list, max_length=12)
    sourceText: str = Field(min_length=1, max_length=240)


class BSearch(_SearchCommon):
    branches: list[BConditions] = Field(max_length=2)
    preferences: BConditions | None = None
    refine: BRefine | None = None


class BVariant(_Strict):
    colors: BCodes | None = None
    excludeColors: BCodes | None = None
    sizes: BSizes | None = None


class BGet(_Strict):
    references: list[Reference] = Field(min_length=1, max_length=5)
    questionKind: Literal["details", "availability", "compare"]
    variant: BVariant | None = None
    requestedFields: list[str] = Field(default_factory=list, max_length=10)


class _LeanCommon(_Strict):
    semanticQuery: str | None = Field(default=None, max_length=300)
    reference: Reference | None = None
    relativePrice: Literal["cheaper", "more_expensive"] | None = None
    relativePriceSource: str | None = Field(default=None, max_length=240)
    options: Options | None = None
    preferences: list[APref] = Field(default_factory=list, max_length=12)


class LeanSearch(_LeanCommon):
    branches: list[ABranch] = Field(min_length=1, max_length=2)


class LeanRefine(_LeanCommon):
    changes: list[ADelta] = Field(max_length=12)
    alternatives: bool = False
    removePreferenceFields: list[str] = Field(default_factory=list, max_length=12)


class LeanGet(_Strict):
    references: list[Reference] = Field(min_length=1, max_length=5)
    questionKind: Literal["details", "availability", "compare"]
    variantConstraints: list[AClause] = Field(default_factory=list, max_length=6)


SHAPES: dict[ContractName, dict[str, type[BaseModel]]] = {
    "simple": {"search_products": ASearch, "get_products": AGet},
    "corefirst": {"search_products": BSearch, "get_products": BGet},
    "lean": {"search_products": LeanSearch, "refine_search": LeanRefine, "get_products": LeanGet},
}

# ---------------------------------------------------------------------------------------------------------------
# Canonical form
# ---------------------------------------------------------------------------------------------------------------

Atom = tuple[str, str, frozenset[str]]  # (field, canonical operator, values); text atoms carry the text


@dataclass(frozen=True)
class Change:
    op: str  # add | replace | remove | expand
    field: str
    atoms: tuple[Atom, ...] = ()


@dataclass
class Canonical:
    tool: str
    context_action: str | None = None
    goal: str | None = None
    branches: list[frozenset[Atom]] = field(default_factory=list)
    changes: list[Change] = field(default_factory=list)
    prefs: frozenset[Atom] = frozenset()
    remove_prefs: frozenset[str] = frozenset()
    semantic_query: str | None = None
    sort: str = "relevance"
    reference: tuple[str, str] | None = None
    relative_price: str | None = None
    references: tuple[tuple[str, str], ...] = ()
    variant_atoms: frozenset[Atom] = frozenset()
    must_sources: list[str] = field(default_factory=list)  # sourceText of every hard condition / change
    errors: list[str] = field(default_factory=list)  # Registry validation errors (would be a typed tool error)
    # Values the catalog does not carry (size 47, unknown brand): a business no-match (spec §7.2), not an error.
    not_carried: list[str] = field(default_factory=list)
    aliases: list[str] = field(default_factory=list)  # bare attribute keys accepted as attribute.<key>


class ShapeError(Exception):
    pass


def parse_shape(contract: ContractName, tool: str, args: dict[str, Any]) -> BaseModel:
    model = SHAPES[contract].get(tool)
    if model is None:
        raise ShapeError(f"unknown tool {tool!r}")
    try:
        return model.model_validate(args)
    except ValidationError as ex:
        raise ShapeError("; ".join(f"{'.'.join(map(str, e['loc']))}: {e['type']}" for e in ex.errors()[:5])) from ex


_UNIT_FACTORS = {("kg", "g"): Decimal(1000), ("g", "g"): Decimal(1), ("cm", "cm"): Decimal(1),
                 ("l", "l"): Decimal(1), ("in", "in"): Decimal(1), ("mm", "cm"): Decimal("0.1"),
                 ("ליטר", "l"): Decimal(1), ("ק\"ג", "g"): Decimal(1000), ("קילו", "g"): Decimal(1000),
                 ("גרם", "g"): Decimal(1), ("אינץ'", "in"): Decimal(1), ("inch", "in"): Decimal(1),
                 ("ס\"מ", "cm"): Decimal(1), ("ILS", "ILS"): Decimal(1), ("₪", "ILS"): Decimal(1),
                 ("שקל", "ILS"): Decimal(1)}


class _Canonicalizer:
    """Validates fields/operators/values against the Registry and builds atoms. Never drops a condition:
    anything invalid is kept as written and recorded in `errors`."""

    def __init__(self, registry: Registry, out: Canonical) -> None:
        self.r = registry
        self.out = out

    def _number(self, raw: str, unit: str | None, target_unit: str | None, where: str) -> str:
        try:
            value = Decimal(raw.replace(",", "").strip())
        except InvalidOperation:
            self.out.errors.append(f"{where}: not a number {raw!r}")
            return raw
        if unit and target_unit and unit != target_unit:
            factor = _UNIT_FACTORS.get((unit, target_unit))
            if factor is None:
                self.out.errors.append(f"{where}: unit {unit!r} not convertible to {target_unit!r}")
            else:
                value *= factor
        text = format(value.normalize(), "f")
        return text

    def atom(self, field_name: str, op: str, values: list[str], unit: str | None, *, pref: bool) -> Atom:
        where = f"{field_name} {op}"
        r = self.r

        def codes(valid: set[str] | dict, kind: str) -> frozenset[str]:
            for v in values:
                if v not in valid:
                    self.out.errors.append(f"{where}: unknown {kind} {v!r}")
            return frozenset(values)

        def code_op(allowed_neq: bool = True) -> str:
            if op in ("eq", "in"):
                return "in"
            if op == "neq" and allowed_neq:
                return "not_in"
            self.out.errors.append(f"{where}: operator not allowed")
            return op

        if field_name == "category":
            return ("category", code_op(allowed_neq=False), codes(r.categories, "category"))
        if field_name == "color":
            return ("color", code_op(), codes(r.colors, "color"))
        if field_name == "color_family":
            return ("color_family", code_op(), codes(r.color_families, "color family"))
        if field_name == "size":
            for v in values:
                system = v.split(":", 1)[0]
                if v not in r.sizes:
                    (self.out.not_carried if system in r.size_systems else self.out.errors).append(
                        f"{where}: size {v!r} not in the catalog")
            return ("size", code_op(), frozenset(values))
        if field_name == "effective_price":
            if op in ("lower", "higher") and pref:
                return ("effective_price", op, frozenset())
            if op not in ("lt", "lte", "gt", "gte"):
                self.out.errors.append(f"{where}: operator not allowed")
            if len(values) != 1:
                self.out.errors.append(f"{where}: expected one value")
            return ("effective_price", op, frozenset(self._number(v, unit, "ILS", where) for v in values))
        if field_name == "text":
            if op != "match_text":
                self.out.errors.append(f"{where}: text needs match_text")
            return ("text", "match_text", frozenset(values))
        if "." not in field_name and field_name in r.attributes:
            # A bare Registry key is unambiguous: Registry keys may not collide with reserved fields (spec §7.1).
            self.out.aliases.append(field_name)
            field_name = f"attribute.{field_name}"
        if field_name.startswith("attribute."):
            key = field_name.removeprefix("attribute.")
            definition = r.attributes.get(key)
            if definition is None or not definition["isFilterable"]:
                self.out.errors.append(f"{where}: unknown attribute {key!r}")
                return (field_name, op, frozenset(values))
            kind = definition["dataType"]
            if op in ("lower", "higher"):
                if not pref or kind not in ("integer", "decimal"):
                    self.out.errors.append(f"{where}: lower/higher only for numeric preferences")
                return (field_name, op, frozenset())
            if kind == "enum":
                allowed = {v["value"] for v in definition["allowedValues"]}
                if key == "brand":  # an unknown brand is a known term the store does not carry
                    self.out.not_carried += [f"{where}: brand {v!r}" for v in values if v not in allowed]
                    return (field_name, code_op(), frozenset(values))
                return (field_name, code_op(), codes(allowed, "value"))
            if kind == "enum_list":
                allowed = {v["value"] for v in definition["allowedValues"]}
                vals = codes(allowed, "value")
                if op in ("contains", "contains_any", "in") or (op == "contains_all" and len(vals) == 1):
                    return (field_name, "contains_any", vals)
                if op in ("contains_all", "not_contains"):
                    return (field_name, op, vals)
                self.out.errors.append(f"{where}: operator not allowed for a list attribute")
                return (field_name, op, vals)
            if kind == "boolean":
                if op != "eq" or len(values) != 1 or values[0] not in ("true", "false"):
                    self.out.errors.append(f"{where}: boolean needs eq 'true'/'false'")
                return (field_name, "eq", frozenset(values))
            if kind in ("integer", "decimal"):
                if op not in ("eq", "lt", "lte", "gt", "gte"):
                    self.out.errors.append(f"{where}: operator not allowed for a number")
                return (field_name, op, frozenset(self._number(v, unit, definition["unit"], where) for v in values))
            self.out.errors.append(f"{where}: attribute type {kind} is not filterable")
            return (field_name, op, frozenset(values))
        self.out.errors.append(f"{where}: unknown field")
        return (field_name, op, frozenset(values))


def _a_atoms(c: _Canonicalizer, clauses, *, pref: bool) -> list[Atom]:
    return [c.atom(cl.field, cl.operator, cl.values, cl.unit, pref=pref) for cl in clauses]


def _b_atoms(c: _Canonicalizer, cond: BConditions | None, *, pref: bool) -> list[Atom]:
    if cond is None:
        return []
    atoms: list[Atom] = []
    if cond.categories:
        atoms.append(c.atom("category", "in", cond.categories.codes, None, pref=pref))
    if cond.colors:
        atoms.append(c.atom("color", "in", cond.colors.codes, None, pref=pref))
    if cond.colorFamilies:
        atoms.append(c.atom("color_family", "in", cond.colorFamilies.codes, None, pref=pref))
    if cond.excludeColors:
        atoms.append(c.atom("color", "neq", cond.excludeColors.codes, None, pref=pref))
    if cond.sizes:
        values = [f"{cond.sizes.system}:{label}" for label in cond.sizes.labels]
        atoms.append(c.atom("size", "in", values, None, pref=pref))
    if cond.price:
        p = cond.price
        if p.min is None and p.max is None:
            c.out.errors.append("price: neither min nor max")
        if p.min is not None:
            atoms.append(c.atom("effective_price", "gte" if p.minInclusive else "gt", [p.min], None, pref=pref))
        if p.max is not None:
            atoms.append(c.atom("effective_price", "lte" if p.maxInclusive else "lt", [p.max], None, pref=pref))
    for a in cond.attributes:
        atoms.append(c.atom(f"attribute.{a.key}", a.operator, a.values, a.unit, pref=pref))
    for t in cond.textRequirements:
        atoms.append(("text", "match_text", frozenset([t.text])))
    return atoms


def _b_sources(cond: BConditions | None) -> list[str]:
    if cond is None:
        return []
    out = [x.sourceText for x in (cond.categories, cond.colors, cond.colorFamilies, cond.excludeColors,
                                  cond.sizes, cond.price) if x is not None]
    return out + [a.sourceText for a in cond.attributes] + [t.sourceText for t in cond.textRequirements]


_B_FIELD_NAMES = {"categories": "category", "colors": "color", "colorFamilies": "color_family",
                  "excludeColors": "color", "sizes": "size", "price": "effective_price", "textRequirements": "text"}


def canonicalize(contract: ContractName, tool: str, args: dict[str, Any], registry: Registry) -> Canonical:
    """Raises ShapeError if the arguments do not match the declared wire shape."""
    parsed = parse_shape(contract, tool, args)
    out = Canonical(tool=tool)
    c = _Canonicalizer(registry, out)

    if tool == "get_products":
        out.references = tuple((ref.kind, ref.value) for ref in parsed.references)
        if contract in ("simple", "lean"):
            out.variant_atoms = frozenset(_a_atoms(c, parsed.variantConstraints, pref=False))
        elif parsed.variant:
            v = parsed.variant
            out.variant_atoms = frozenset(_b_atoms(c, BConditions(colors=v.colors, excludeColors=v.excludeColors,
                                                                  sizes=v.sizes), pref=False))
        return out

    if contract == "lean":
        # The tool choice carries the context action; there is no goal field.
        out.tool = "search_products"
        out.context_action = ("new" if tool == "search_products"
                              else "alternatives" if parsed.alternatives else "refine")
        parsed_branches = getattr(parsed, "branches", [])
        parsed_changes = getattr(parsed, "changes", [])
        remove_prefs = getattr(parsed, "removePreferenceFields", [])
    else:
        out.context_action = parsed.contextAction
        out.goal = parsed.goal
    out.semantic_query = parsed.semanticQuery or None
    out.sort = parsed.options.sortBy if parsed.options else "relevance"
    out.reference = (parsed.reference.kind, parsed.reference.value) if parsed.reference else None
    out.relative_price = parsed.relativePrice

    if contract == "simple":
        parsed_branches, parsed_changes = parsed.branches, parsed.changes
        remove_prefs = parsed.removePreferenceFields
    if contract in ("simple", "lean"):
        out.branches = [frozenset(_a_atoms(c, b.must, pref=False)) for b in parsed_branches]
        out.must_sources = [cl.sourceText for b in parsed_branches for cl in b.must]
        out.prefs = frozenset(_a_atoms(c, parsed.preferences, pref=True))
        out.remove_prefs = frozenset(remove_prefs)
        for d in parsed_changes:
            atoms = tuple(_a_atoms(c, d.clauses, pref=False))
            out.changes.append(Change(d.operation, d.field, atoms))
            out.must_sources.append(d.sourceText)
            if d.operation != "remove" and not atoms:
                out.errors.append(f"change {d.operation} {d.field}: no clauses")
    else:
        out.branches = [frozenset(_b_atoms(c, b, pref=False)) for b in parsed.branches]
        out.must_sources = [s for b in parsed.branches for s in _b_sources(b)]
        out.prefs = frozenset(_b_atoms(c, parsed.preferences, pref=True))
        if parsed.refine:
            out.must_sources.append(parsed.refine.sourceText)
            for atom in _b_atoms(c, parsed.refine.set, pref=False):
                out.changes.append(Change("replace", atom[0], (atom,)))
            for name in parsed.refine.removeFields:
                out.changes.append(Change("remove", _B_FIELD_NAMES.get(name, name)))
    return out


# ---------------------------------------------------------------------------------------------------------------
# Applying changes to an active search (single-branch P0 delta, spec §16.2) — for scoring refine turns
# ---------------------------------------------------------------------------------------------------------------

_UPPER, _LOWER = {"lt", "lte"}, {"gt", "gte"}


def _same_slot(a: Atom, b: Atom) -> bool:
    """Same field and, for numbers, the same bound direction (replacing a max must keep a min)."""
    if a[0] != b[0]:
        return False
    if a[1] in _UPPER | _LOWER and b[1] in _UPPER | _LOWER:
        return (a[1] in _UPPER) == (b[1] in _UPPER)
    return True


def apply_changes(active: frozenset[Atom], prefs: frozenset[Atom], changes: list[Change]
                  ) -> tuple[frozenset[Atom], frozenset[Atom]]:
    must, pref = set(active), set(prefs)
    for ch in changes:
        if ch.op == "remove":
            must = {a for a in must if a[0] != ch.field}
            pref = {a for a in pref if a[0] != ch.field}
        elif ch.op == "replace":
            for new in ch.atoms:
                must = {a for a in must if not _same_slot(a, new)}
                pref = {a for a in pref if a[0] != new[0]}
            must |= set(ch.atoms)
        elif ch.op == "add":
            must |= set(ch.atoms)
        elif ch.op == "expand":
            for new in ch.atoms:
                old = next((a for a in must if a[0] == new[0] and a[1] in ("in", "contains_any")), None)
                if old is not None:
                    must.discard(old)
                    must.add((old[0], old[1], old[2] | new[2]))
                else:
                    must.add(new)
    return frozenset(must), frozenset(pref)
