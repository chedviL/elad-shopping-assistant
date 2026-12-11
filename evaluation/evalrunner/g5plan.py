"""G5 baseline: tool-level calls beyond G1/G2 (no LLM, no paid call). Builds executor calls; holds NO expected results.

Layers (each call id is prefixed by its package case id or by PROBE-):
  * conversation refine chains (CONVERSATION-*): every turn as the IDEAL tool call a correct model would make
    (search_products / refine_search with activeSearch + delta / get_products by displayed position). This measures the
    deterministic refine and reference mechanics, not the model's understanding (that is the live-run plan).
  * finalize under data change (GROUNDING-021..030): search -> catalog change on the throwaway DB -> finalize -> restore
    -> control finalize.
  * semantic eligible pools (SEMANTIC-009..017): the hard-filter pool only (ranking needs a query embedding).
  * probes (PROBE-*): independent checks of known risk patterns at the tool boundary.
"""
from __future__ import annotations

import re
from decimal import Decimal

from . import contract
from .package import Case, Package

FINALIZE_PATH = "/internal/tools/finalize"
DISPLAY = ["F-SNK-0001-WHT-38", "F-SNK-0002-WHT-38"]

# state key -> package triple (key, op, value) ; value already typed
_NUM = Decimal


def state_triples(state: dict) -> tuple[list[tuple], list[tuple], str | None, str | None]:
    """(hard triples, preference triples, sort, unsupported) for one conversation state."""
    hard, prefs, sort, unsupported = [], [], None, None
    for k, v in state.items():
        match k:
            case "category": hard.append(("category", "eq", v))
            case "color": hard.append(("color", "in", v.split("/")) if "/" in v else ("color", "eq", v))
            case "family": hard.append(("family", "eq", v))
            case "size": hard.append(("size", "eq", v))
            case "priceMax": hard.append(("price", "lte", _NUM(v)))
            case "priceGT": hard.append(("price", "gt", _NUM(v)))
            case "priceLT": unsupported = "relative price to a displayed product"
            case "hood": hard.append(("hood", "eq", v == "true"))
            case "sale": hard.append(("sale", "eq", v == "true"))
            case "audience":
                vals = v.split("/")
                hard.append(("target_audience", "contains_any", vals) if len(vals) > 1 else ("target_audience", "contains", v))
            case "compartmentsMin": hard.append(("compartments", "gte", int(v)))
            case "capacityMin": hard.append(("capacity_liters", "gte", _NUM(v)))
            case "capacityMax": hard.append(("capacity_liters", "lte", _NUM(v)))
            case "shoe_width": hard.append(("shoe_width", "eq", v))
            case "laptop": hard.append(("laptop_compartment", "eq", v == "true"))
            case "inchesMin": hard.append(("max_laptop_inches", "gte", _NUM(v)))
            case "quantity": hard.append(("stock", "gte", int(v)))
            case "preferColor": prefs.append(("color", "eq", v))
            case "prefer": prefs.append(("weight_g", "lower", None))
            case "sort": sort = v
            case _: raise ValueError(f"unmapped state key {k}")
    return hard, prefs, sort, unsupported


def _clause(triple: tuple, source: str) -> dict:
    key, op, value = triple
    if op in ("lower", "higher"):
        field = "attribute." + key
        return {"field": field, "operator": op, "values": [], "sourceText": source}
    c = contract.wire_clause(key, op, value)
    c["sourceText"] = source
    return c


def _arguments(state: dict, sources: dict[str, str]) -> dict | None:
    hard, prefs, sort, unsupported = state_triples(state)
    keys = [k for k in state if k not in ("preferColor", "prefer", "sort", "priceLT")]
    args = {"branches": [{"must": [_clause(t, sources[k]) for t, k in zip(hard, keys)]}]}
    pkeys = [k for k in state if k in ("preferColor", "prefer")]
    if prefs:
        args["preferences"] = [_clause(t, sources[k]) for t, k in zip(prefs, pkeys)]
    if sort:
        args["options"] = {"sortBy": "price_asc" if sort == "asc" else "price_desc"}
    return args


_WIRE_FIELD = {
    "category": "category", "color": "color", "family": "color_family", "size": "size", "priceMax": "effective_price",
    "priceGT": "effective_price", "hood": "attribute.hood", "sale": "on_sale", "audience": "attribute.target_audience",
    "compartmentsMin": "attribute.compartments", "capacityMin": "attribute.capacity_liters",
    "capacityMax": "attribute.capacity_liters", "shoe_width": "attribute.shoe_width",
    "laptop": "attribute.laptop_compartment", "inchesMin": "attribute.max_laptop_inches", "quantity": "quantity",
    "preferColor": "color", "prefer": "attribute.weight_g",
}


def _field_of(key: str) -> str:
    return _WIRE_FIELD[key]


def _envelope(rid: str, message: str, context: list[dict]) -> dict:
    return {"contractVersion": contract.CONTRACT_VERSION, "requestId": rid, "toolCallId": rid,
            "originalMessageId": rid, "originalMessage": message, "schemaVersion": None,
            "search": None, "refine": None, "activeSearch": None, "limit": contract.MAX_LIMIT,
            "contextMessages": context or None}


def conversation_calls(case: Case) -> list[dict]:
    raw = case.raw
    calls: list[dict] = []
    state: dict = {}
    sources: dict[str, str] = {}
    last_search_id: str | None = None
    context: list[dict] = []
    for i, turn in enumerate(raw["turns"], start=1):
        cid = f"{case.id}#t{i}"
        msg = turn["message"]
        tool = turn["tool"]
        if tool == "get_products":
            delta = turn["delta"]
            if "{" in msg or delta == "@feature":
                calls.append({"id": cid, "kind": "conv-skip", "path": contract.GET_PRODUCTS_PATH, "skip": "package template placeholder unresolved"})
                continue
            positions = [int(x) for x in delta.lstrip("@").split("+")]
            body = {"contractVersion": contract.CONTRACT_VERSION, "requestId": cid, "toolCallId": cid,
                    "originalMessageId": cid, "originalMessage": msg, "schemaVersion": None,
                    "questionKind": "compare" if len(positions) > 1 else "details"}
            calls.append({"id": cid, "kind": "conv-get", "path": contract.GET_PRODUCTS_PATH, "body": body,
                          "resolveFrom": {"call": last_search_id, "positions": positions}})
            context.append({"messageId": cid, "text": msg})
            continue
        new_state = dict(turn["state"])
        body = _envelope(cid, msg, list(context))
        if tool == "search_products" or not state:
            sources = {k: msg for k in new_state}
            body["search"] = _arguments(new_state, sources)
        else:
            changes, prefs, remove_prefs, options = [], [], [], None
            for token in turn["delta"].split(","):
                token = token.strip()
                if token.startswith("-"):
                    key = token[1:]
                    if key in ("preferColor", "prefer"):
                        remove_prefs.append(_field_of(key))
                    else:
                        field = _field_of(key)
                        # remove only if no other state key on the same wire field remains
                        changes.append({"operation": "remove", "field": field, "clauses": [], "sourceText": msg})
                    continue
                key, _, value = token.partition("=")
                if key == "sort":
                    options = {"sortBy": "price_asc" if value == "asc" else "price_desc"}
                    continue
                if key in ("preferColor", "prefer"):
                    hard, p, _, _ = state_triples({key: value})
                    prefs.append(_clause(p[0], msg))
                    continue
                if key == "priceLT":
                    body["refine"] = None
                    break
                hard, _, _, _ = state_triples({key: value})
                clause = _clause(hard[0], msg)
                same_key = key in state
                op = "replace" if same_key or (clause["field"] == "category") else "add"
                if any(c["operation"] == "remove" and c["field"] == clause["field"] for c in changes):
                    op = "add"
                changes.append({"operation": op, "field": clause["field"], "clauses": [clause], "sourceText": msg})
            prev_sources = {k: sources.get(k, msg) for k in state}
            sources = {k: (sources[k] if k in state and state[k] == new_state[k] else msg) for k in new_state}
            if "priceLT" in turn["delta"]:
                body["refine"] = {"changes": [], "relativePrice": "cheaper", "relativePriceSource": msg}
            else:
                body["refine"] = {"changes": changes}
                if prefs:
                    body["refine"]["preferences"] = prefs
                if remove_prefs:
                    body["refine"]["removePreferenceFields"] = remove_prefs
                if options:
                    body["refine"]["options"] = options
            body["activeSearch"] = _arguments(state, prev_sources)
        calls.append({"id": cid, "kind": "conv-search", "path": contract.SEARCH_PATH, "body": body, "complete": True,
                      "expectState": new_state})
        state = new_state
        last_search_id = cid
        context.append({"messageId": cid, "text": msg})
    return calls


# ------------------------------------------------------------------------------------------- finalize + mutation

def _grounding_search(case: Case) -> dict:
    msg = case.raw["message"]
    must = [("category", "eq", "casual-sneakers"), ("color", "eq", "white"), ("size", "eq", "footwear_eu:38")]
    if "עד 300" in msg:
        must.append(("price", "lte", Decimal("300")))
    if "לשתי יחידות" in msg:
        must.append(("stock", "gte", 2))
    body = _envelope(case.id + "#search", msg, [])
    body["search"] = {"branches": [{"must": [_clause(t, msg) for t in must]}]}
    body["originalMessage"] = None  # sourceText is not under test here
    return body


def finalize_calls(case: Case) -> list[dict]:
    m = case.raw["mutation"]
    sid = case.id + "#search"
    restore = dict(m)
    restore["value"] = None  # filled by build_restore
    predicates = []
    if "זול יותר" in case.raw["message"]:
        predicates = [{"id": "p1", "op": "lt", "operands": ["c1.v1.price", "c2.v1.price"]}]
    return [
        {"id": sid, "kind": "fin-search", "path": contract.SEARCH_PATH, "body": _grounding_search(case)},
        {"id": case.id, "kind": "fin", "path": FINALIZE_PATH,
         "body": {"requestId": case.id},
         "finalize": {"searchFrom": sid, "items": DISPLAY, "predicates": predicates},
         "mutation": {"sku": m["sku"], "field": m["field"], "value": m["value"]}},
    ]


def build_restore(pkg: Package, mutation: dict) -> dict:
    product, variant = pkg.sku_index[mutation["sku"]]
    f = mutation["field"]
    original = {
        "stockQuantity": variant["stockQuantity"],
        "salePrice": variant["salePrice"],
        "price": variant["price"],
        "isActive": variant["isActive"],
        "product.isActive": product["isActive"],
    }.get(f)
    if f.startswith("product.attributes."):
        original = product["attributes"][f.removeprefix("product.attributes.")]
    if f == "salePrice" and original is not None:
        original = str(Decimal(str(original)).quantize(Decimal("0.01")))
    if f == "price":
        original = str(Decimal(str(original)).quantize(Decimal("0.01")))
    return {"sku": mutation["sku"], "field": f, "value": original}


# ----------------------------------------------------------------------------------------------------- probes

def probe_calls() -> list[dict]:
    def search(pid, message, must, context=None, prefs=None, **extra):
        body = _envelope(pid, message, context or [])
        body["search"] = {"branches": [{"must": must}]}
        if prefs:
            body["search"]["preferences"] = prefs
        body.update(extra)
        return body

    def c(field, op, values, source):
        return {"field": field, "operator": op, "values": values, "sourceText": source}

    out = []
    add = lambda pid, path, body, **kw: out.append({"id": pid, "kind": "probe", "path": path, "body": body, **kw})
    # sourceText guard (audit C8): a one-letter quote that supports nothing
    add("PROBE-SRC-ONE-LETTER", contract.SEARCH_PATH,
        search("PROBE-SRC-ONE-LETTER", "תיק בצבע אדום", [c("category", "eq", ["bags"], "תיק"), c("color", "eq", ["black"], "ב")]))
    # negation quoted as a positive value (audit C8)
    add("PROBE-SRC-NEGATION", contract.SEARCH_PATH,
        search("PROBE-SRC-NEGATION", "תיק לא שחור", [c("category", "eq", ["bags"], "תיק"), c("color", "eq", ["black"], "שחור")]))
    # a NEW search quoting a condition that appears only in an earlier message (audit C9)
    add("PROBE-CTX-LEAK", contract.SEARCH_PATH,
        search("PROBE-CTX-LEAK", "עכשיו תראה לי סניקרס", [c("category", "eq", ["sneakers"], "סניקרס"), c("size", "eq", ["footwear_eu:42"], "42")],
               context=[{"messageId": "m0", "text": "נעלי ריצה במידה 42"}]))
    # two routes for 'season' (audit C7): exact list value vs capability including all_season
    add("PROBE-SEASON-ATTR", contract.SEARCH_PATH,
        search("PROBE-SEASON-ATTR", "כובע לקיץ", [c("category", "eq", ["hats"], "כובע"), c("attribute.season", "contains", ["summer"], "לקיץ")]))
    add("PROBE-SEASON-CAP", contract.SEARCH_PATH,
        search("PROBE-SEASON-CAP", "כובע לקיץ", [c("category", "eq", ["hats"], "כובע"), c("capability.supports_season", "eq", ["summer"], "לקיץ")]))
    # no-match diagnostics / alternatives (task requirement: behave sensibly when nothing matches)
    add("PROBE-NOMATCH-DIAG", contract.SEARCH_PATH,
        search("PROBE-NOMATCH-DIAG", "שמלה שחורה במידה S", [c("category", "eq", ["dresses"], "שמלה"), c("color", "eq", ["black"], "שחורה"),
                                                          c("size", "eq", ["clothing_alpha:S"], "S")]))
    refine_alt = _envelope("PROBE-REFINE-ALTERNATIVES", "אין? אז תציע משהו דומה", [])
    refine_alt["activeSearch"] = {"branches": [{"must": [c("category", "eq", ["bags"], "תיק")]}]}
    refine_alt["refine"] = {"changes": [], "alternatives": True}
    refine_alt["originalMessage"] = None
    add("PROBE-REFINE-ALTERNATIVES", contract.SEARCH_PATH, refine_alt)
    # OR on a list attribute through 'expand' (CONVERSATION-015 natural delta)
    ex = _envelope("PROBE-EXPAND-LIST", "גם לגברים", [])
    ex["activeSearch"] = {"branches": [{"must": [c("category", "eq", ["running-shoes"], "נעלי ריצה"),
                                                 c("attribute.target_audience", "contains", ["women"], "לנשים")]}]}
    ex["refine"] = {"changes": [{"operation": "expand", "field": "attribute.target_audience",
                                 "clauses": [c("attribute.target_audience", "contains", ["men"], "לגברים")], "sourceText": "לגברים"}]}
    ex["originalMessage"] = None
    add("PROBE-EXPAND-LIST", contract.SEARCH_PATH, ex)
    # resilience at the tool boundary
    add("PROBE-SQL-TEXT", contract.SEARCH_PATH,
        search("PROBE-SQL-TEXT", "SELECT * FROM users", [c("category", "eq", ["bags"], "SELECT * FROM users"),
                                                        c("color", "eq", ["black'; DROP TABLE products;--"], "SELECT * FROM users")]))
    add("PROBE-LONG-MESSAGE", contract.SEARCH_PATH,
        search("PROBE-LONG-MESSAGE", "א" * 100000, [c("category", "eq", ["bags"], "א")]))
    add("PROBE-STALE-SCHEMA", contract.SEARCH_PATH,
        search("PROBE-STALE-SCHEMA", "תיקים", [c("category", "eq", ["bags"], "תיקים")], schemaVersion="sha256:0000"))
    add("PROBE-NO-TOKEN", contract.SEARCH_PATH,
        search("PROBE-NO-TOKEN", "תיקים", [c("category", "eq", ["bags"], "תיקים")]), noAuth=True)
    add("PROBE-UNKNOWN-PRODUCT", contract.GET_PRODUCTS_PATH,
        {"contractVersion": contract.CONTRACT_VERSION, "requestId": "PROBE-UNKNOWN-PRODUCT", "toolCallId": "PROBE-UNKNOWN-PRODUCT",
         "originalMessageId": None, "originalMessage": None, "schemaVersion": None, "questionKind": "details",
         "resolvedReferences": [{"productId": "999999999", "variantId": None, "sourceMessageId": None, "position": 1, "origin": "presented"}]})
    add("PROBE-INCLUDE-INACTIVE", contract.SEARCH_PATH,
        dict(search("PROBE-INCLUDE-INACTIVE", "תיקים", [c("category", "eq", ["bags"], "תיקים")]), includeInactive=True))
    # Fixtures for the Python answer-layer runner (real responses of the tested system, replayed offline there)
    add("FIXTURE-MULTIPRICE", contract.SEARCH_PATH,
        search("FIXTURE-MULTIPRICE", "סניקרס מגרש עם תפר קשת", [c("product_slug", "eq", ["stride-lab-leather-court-seam-sneaker"], "סניקרס מגרש עם תפר קשת")]))
    add("FIXTURE-NAMES", contract.SEARCH_PATH,
        search("FIXTURE-NAMES", "סניקרס עם שתי רצועות", [c("product_slug", "in", ["stride-lab-twin-strap-sneaker", "keshet-kids-twin-strap-sneaker"], "סניקרס עם שתי רצועות")]))
    add("FIXTURE-TEXT-PENDING", contract.SEARCH_PATH,
        search("FIXTURE-TEXT-PENDING", "תיק גב שנוח לסחוב ברכבת", [c("category", "eq", ["backpacks"], "תיק גב"), c("text", "match_text", ["נוח לסחוב ברכבת"], "נוח לסחוב ברכבת")]))
    return out


def build(pkg: Package, cases: list[Case]) -> list[dict]:
    calls: list[dict] = []
    for case in cases:
        if case.layer == "conversation":
            calls += conversation_calls(case)
        elif case.layer == "grounding" and "mutation" in case.raw:
            fc = finalize_calls(case)
            fc[1]["restore"] = build_restore(pkg, case.raw["mutation"])
            calls += fc
        elif case.layer == "semantic-hybrid" and case.query is not None:
            calls.append({"id": case.id, "kind": "set", "path": contract.SEARCH_PATH,
                          "body": contract.search_request(case.id, case.query), "complete": True})
    calls += probe_calls()
    return calls
