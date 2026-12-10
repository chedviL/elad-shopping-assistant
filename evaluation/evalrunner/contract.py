"""Adapter: package case format -> the real lean wire contract (contract 1.0 at the tested commit).

Field mapping (package -> wire), documented in evaluation/CONTRACT-MAPPING.md:
    category -> category            product -> product_slug       sku    -> sku
    color    -> color               family  -> color_family       size   -> size ("system:label")
    price    -> effective_price     sale    -> on_sale            stock gte N -> quantity eq N
    <registry attribute key> -> attribute.<key>
Values travel as strings (wire rule §6.2): booleans "true"/"false", numbers as plain decimal strings.

The adapter NEVER rewrites an operator or drops a clause to make a request acceptable: a case whose operator is outside
the contract is sent unchanged and the system is expected to reject it (the mismatch is then classified, not hidden).
"""
from __future__ import annotations

from decimal import Decimal

CONTRACT_VERSION = "1.0"
SEARCH_PATH = "/internal/tools/search"
GET_PRODUCTS_PATH = "/internal/tools/get-products"
MAX_LIMIT = 24             # StructuredSearchService.MaxLimit at the tested commit
MAX_VARIANTS_SHOWN = 6     # StructuredSearchService.MaxVariantsPerCandidate
MAX_VALUES = 20            # IntentNormalizer.MaxValues

CORE = {"category": "category", "product": "product_slug", "sku": "sku", "color": "color", "family": "color_family",
        "size": "size", "price": "effective_price", "sale": "on_sale"}

# Hard-requirement operators the search specification v1.1 allows (§6.2, §7.2, §9.1). Used only to explain a rejection
# (classification), never to filter what is sent.
SPEC_CORE_OPERATORS = {
    "category": {"eq", "in"}, "color": {"eq", "in", "neq"}, "color_family": {"eq", "in", "neq"},
    "size": {"eq", "in", "neq"},  # §7.2: "ב-P0 צבע/מידה negation כאשר קיים קוד"
    "effective_price": {"eq", "lt", "lte", "gt", "gte"}, "on_sale": {"eq"}, "quantity": {"eq"},
    "sku": {"eq", "in"}, "product_slug": {"eq", "in"},
}
SPEC_ATTRIBUTE_OPERATORS = {
    "boolean": {"eq", "neq"}, "integer": {"eq", "neq", "lt", "lte", "gt", "gte"}, "decimal": {"eq", "neq", "lt", "lte", "gt", "gte"},
    "enum": {"eq", "neq", "in"}, "enum_list": {"contains", "not_contains", "contains_any", "contains_all"}, "text": set(),
}


def wire_value(x) -> str:
    if isinstance(x, bool):
        return "true" if x else "false"
    if isinstance(x, (int, Decimal)):
        return str(x)
    if isinstance(x, float):
        return format(Decimal(str(x)), "f")
    return str(x)


def wire_clause(key: str, op: str, value) -> dict:
    """One package triple -> one wire clause (sourceText is a neutral marker; no originalMessage is sent)."""
    if key == "stock" and op == "gte":
        field, op = "quantity", "eq"   # eval plan §3: "stock gte N represents quantity=N"
    elif key in CORE:
        field = CORE[key]
    else:
        field = "attribute." + key
    values = [wire_value(v) for v in value] if isinstance(value, list) else [wire_value(value)]
    return {"field": field, "operator": op, "values": values, "sourceText": f"eval {key} {op}"}


def input_clause(inp: dict) -> dict:
    """A G1 'input' (field/operator/values in package naming) -> wire clause, unknown names passed through literally."""
    key, op = inp["field"], inp["operator"]
    values = inp.get("values", [inp["value"]] if "value" in inp else [])
    if key in CORE:
        field = CORE[key]
    elif key in {"stock", "quantity", "sql", "text"}:
        field = "quantity" if key == "stock" else key
    else:
        field = "attribute." + key
    return {"field": field, "operator": op, "values": [str(v) for v in values], "sourceText": f"eval {key} {op}"}


def classify_operator(field: str, op: str, types: dict[str, str]) -> str | None:
    """Why the specification would refuse this hard clause, or None when the spec allows it."""
    if field.startswith("attribute."):
        dtype = types.get(field.removeprefix("attribute."), "").split(",")[0].strip()
        if dtype not in SPEC_ATTRIBUTE_OPERATORS:
            return "unknown_attribute"
        return None if op in SPEC_ATTRIBUTE_OPERATORS[dtype] else f"operator '{op}' not allowed for {dtype} (spec §9.1)"
    if field not in SPEC_CORE_OPERATORS:
        return f"field '{field}' is not in the wire vocabulary (spec §6.2)"
    return None if op in SPEC_CORE_OPERATORS[field] else f"operator '{op}' not allowed on {field} (spec §6.2/§7.2)"


def envelope(request_id: str, search: dict, limit: int = MAX_LIMIT) -> dict:
    return {"contractVersion": CONTRACT_VERSION, "requestId": request_id, "toolCallId": request_id,
            "originalMessageId": None, "originalMessage": None, "schemaVersion": None,
            "search": search, "refine": None, "activeSearch": None, "limit": limit}


def search_request(case_id: str, query: dict) -> dict:
    search: dict = {"branches": [{"must": [wire_clause(*c) for c in branch]} for branch in query["branches"]]}
    if "sort" in query:
        search["options"] = {"sortBy": "price_asc" if query["sort"] == "asc" else "price_desc"}
    return envelope(case_id, search)


def input_request(case_id: str, inp: dict) -> dict:
    return envelope(case_id, {"branches": [{"must": [input_clause(inp)]}]})
