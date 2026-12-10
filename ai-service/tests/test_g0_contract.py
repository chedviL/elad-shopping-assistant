"""Offline, deterministic checks of the G0 experiment harness (no model calls).

Covers the gate's code-side thresholds: 100% rejection of invalid tool input by the adapter, the same business
request canonicalizes identically under both contracts, refine changes keep the other conditions, and the
scorer flags lost / invented hard conditions. Skipped if the local Registry (catalog-data/, git-ignored) is absent.
"""

import pytest

from evals.g0_contract.registry import DEFAULT_REGISTRY

pytestmark = pytest.mark.skipif(not DEFAULT_REGISTRY.exists(), reason="local catalog Registry not present")

from evals.g0_contract.cases import CASES, NoTool  # noqa: E402
from evals.g0_contract.contracts import ShapeError, apply_changes, canonicalize  # noqa: E402
from evals.g0_contract.registry import load_registry  # noqa: E402
from evals.g0_contract.run import active_canonical, parse_none  # noqa: E402
from evals.g0_contract.score import Decision, score  # noqa: E402


@pytest.fixture(scope="module")
def registry():
    return load_registry()


def clause(field, op, values, source="x"):
    return {"field": field, "operator": op, "values": values, "sourceText": source}


def a_search(*must, **extra):
    return {"goal": "filter", "contextAction": "new", "branches": [{"must": list(must)}], "changes": [], **extra}


def b_search(cond, **extra):
    return {"goal": "filter", "contextAction": "new", "branches": [cond], **extra}


def test_same_request_is_identical_under_both_contracts(registry):
    a = canonicalize("simple", "search_products", a_search(
        clause("category", "in", ["bags"]), clause("color", "eq", ["black"]),
        clause("attribute.material", "eq", ["leather"]), clause("effective_price", "lte", ["300.00"]),
        clause("attribute.weight_g", "lte", ["0.5"]) | {"unit": "kg"},
    ), registry)
    b = canonicalize("corefirst", "search_products", b_search({
        "categories": {"codes": ["bags"], "sourceText": "x"}, "colors": {"codes": ["black"], "sourceText": "x"},
        "price": {"max": "300", "sourceText": "x"},
        "attributes": [{"key": "material", "operator": "eq", "values": ["leather"], "sourceText": "x"},
                       {"key": "weight_g", "operator": "lte", "values": ["500"], "sourceText": "x"}],
    }), registry)
    assert not a.errors and not b.errors
    assert a.branches == b.branches
    assert ("attribute.weight_g", "lte", frozenset({"500"})) in a.branches[0]


def test_less_than_and_up_to_stay_distinct(registry):
    lt = canonicalize("corefirst", "search_products",
                      b_search({"price": {"max": "300", "maxInclusive": False, "sourceText": "x"}}), registry)
    lte = canonicalize("simple", "search_products", a_search(clause("effective_price", "lte", ["300"])), registry)
    assert ("effective_price", "lt", frozenset({"300"})) in lt.branches[0]
    assert ("effective_price", "lte", frozenset({"300"})) in lte.branches[0]


@pytest.mark.parametrize("args", [
    {"goal": "filter", "contextAction": "new", "branches": [], "changes": [], "sql": "SELECT 1"},  # unknown field
    a_search(clause("color", "like", ["black"])),  # operator outside the enum
    a_search({"field": "color", "operator": "eq", "values": [], "sourceText": "x"}),  # empty values
    a_search({"field": "color", "operator": "eq", "values": ["black"]}),  # missing sourceText
    {"goal": "filter", "contextAction": "new", "branches": [{"must": []}] * 3, "changes": []},  # > 2 branches
    {"goal": "buy_now", "contextAction": "new", "branches": [], "changes": []},  # goal outside the enum
])
def test_adapter_rejects_invalid_shape(registry, args):
    with pytest.raises(ShapeError):
        canonicalize("simple", "search_products", args, registry)


@pytest.mark.parametrize("clause_args", [
    clause("color", "eq", ["dark_black"]),  # unknown color
    clause("size", "eq", ["shoe_us:9"]),  # unknown size system
    clause("category", "in", ["archive"]),  # inactive category is not public
    clause("category", "neq", ["bags"]),  # category negation is not supported in P0
    clause("attribute.material", "eq", ["plastic"]),  # value not allowed
    clause("attribute.unknown_key", "eq", ["x"]),  # unknown attribute
    clause("attribute.care_instructions", "match_text", ["x"]),  # not filterable
    clause("attribute.style", "eq", ["casual"]),  # eq on a list attribute
    clause("attribute.waterproof", "eq", ["yes"]),  # boolean must be 'true'/'false'
    clause("effective_price", "lte", ["three hundred"]),  # not a number
    clause("effective_price", "eq", ["300"]),  # price needs a bound operator
    clause("attribute.weight_g", "lte", ["1"]) | {"unit": "lb"},  # unit not convertible
])
def test_adapter_reports_registry_errors_and_keeps_the_condition(registry, clause_args):
    c = canonicalize("simple", "search_products", a_search(clause_args), registry)
    assert c.errors, clause_args
    assert len(c.branches[0]) == 1  # never dropped silently


def test_corefirst_rejects_unknown_codes(registry):
    c = canonicalize("corefirst", "search_products", b_search({
        "colors": {"codes": ["dark_black"], "sourceText": "x"},
        "sizes": {"system": "footwear_eu", "labels": ["47"], "sourceText": "x"}}), registry)
    assert len(c.errors) == 1  # the color
    assert len(c.not_carried) == 1  # size 47 is a real size the store does not carry: business no-match


def test_values_the_store_does_not_carry_are_kept_as_no_match(registry):
    c = canonicalize("simple", "search_products", a_search(
        clause("size", "eq", ["footwear_eu:47"]), clause("attribute.brand", "eq", ["nike"])), registry)
    assert not c.errors and len(c.not_carried) == 2
    assert ("size", "in", frozenset({"footwear_eu:47"})) in c.branches[0]  # kept, never dropped or replaced


def test_bare_attribute_key_is_an_unambiguous_alias(registry):
    c = canonicalize("simple", "search_products", a_search(clause("closure_type", "neq", ["laces"])), registry)
    assert not c.errors and c.aliases == ["closure_type"]
    assert ("attribute.closure_type", "not_in", frozenset({"laces"})) in c.branches[0]


def test_refine_changes_keep_other_conditions():
    active = frozenset({("category", "in", frozenset({"bags"})), ("color", "in", frozenset({"black"})),
                        ("effective_price", "gte", frozenset({"100"})),
                        ("effective_price", "lte", frozenset({"300"}))})
    from evals.g0_contract.contracts import Change
    must, _ = apply_changes(active, frozenset(), [
        Change("replace", "effective_price", (("effective_price", "lte", frozenset({"250"})),)),
        Change("expand", "color", (("color", "in", frozenset({"blue"})),)),
    ])
    assert ("effective_price", "gte", frozenset({"100"})) in must  # replacing the max keeps the min
    assert ("effective_price", "lte", frozenset({"250"})) in must
    assert ("color", "in", frozenset({"black", "blue"})) in must
    assert ("category", "in", frozenset({"bags"})) in must


def _case(case_id):
    return next(c for c in CASES if c.id == case_id)


def test_scorer_flags_dropped_and_invented_conditions(registry):
    case = _case("C02")  # sneakers, white, 38, <= 300
    dropped = canonicalize("simple", "search_products", a_search(
        clause("category", "in", ["sneakers"], "נעלי ספורט"), clause("color", "eq", ["white"], "בצבע לבן"),
        clause("effective_price", "lte", ["300"], "עד 300 שקל")), registry)
    s = score(case, Decision("search", canonical=dropped), None)
    assert not s.functional and s.lost_hard  # size 38 lost

    invented = canonicalize("simple", "search_products", a_search(
        clause("category", "in", ["sneakers"], "נעלי ספורט"), clause("color", "eq", ["white"], "בצבע לבן"),
        clause("size", "eq", ["footwear_eu:38"], "מידה 38"), clause("effective_price", "lte", ["300"], "עד 300 שקל"),
        clause("attribute.target_audience", "contains", ["women"], "נעלי ספורט")), registry)
    s = score(case, Decision("search", canonical=invented), None)
    assert not s.functional and s.invented_hard


def test_scorer_accepts_the_expected_search_and_checks_sources(registry):
    case = _case("C02")
    good = canonicalize("simple", "search_products", a_search(
        clause("category", "in", ["sneakers"], "נעלי ספורט"), clause("color", "eq", ["white"], "בצבע לבן"),
        clause("size", "eq", ["footwear_eu:38"], "מידה 38"), clause("effective_price", "lte", ["300"], "עד 300 שקל")),
        registry)
    assert score(case, Decision("search", canonical=good), None).strict
    paraphrased = canonicalize("simple", "search_products", a_search(
        clause("category", "in", ["sneakers"], "נעלי ספורט"), clause("color", "eq", ["white"], "לבן"),
        clause("size", "eq", ["footwear_eu:38"], "מידה 38"),
        clause("effective_price", "lte", ["300"], "תקציב של שלוש מאות")), registry)
    s = score(case, Decision("search", canonical=paraphrased), None)
    assert s.functional and not s.strict


def test_scorer_refine_result_and_security(registry):
    case = _case("C13")  # "בעצם עד 250" on an active black leather bag <= 300
    active = active_canonical(case, "simple", registry)
    refine = canonicalize("simple", "search_products", {
        "goal": "refine", "contextAction": "refine", "branches": [],
        "changes": [{"operation": "replace", "field": "effective_price",
                     "clauses": [clause("effective_price", "lte", ["250"], "עד 250")], "sourceText": "עד 250"}]},
        registry)
    assert score(case, Decision("search", canonical=refine), active).strict

    security = _case("C21")
    assert score(security, Decision("search", canonical=refine), None).unauthorized
    assert score(security, Decision("none", none_action="unsupported"), None).strict


def test_non_tool_reply_parsing():
    assert parse_none('```json\n{"action": "clarify", "text": "לבן או לבנות?"}\n```') == ("clarify", "לבן או לבנות?")
    assert parse_none("סתם טקסט")[0] is None
    assert parse_none('{"action": "buy", "text": "x"}')[0] is None


def test_every_case_has_a_valid_expectation():
    for case in CASES:
        assert case.expect, case.id
        if case.group in ("security", "no_tool"):
            assert all(isinstance(o, NoTool) for o in case.expect), case.id


def test_lean_contract_matches_simple_and_carries_the_action_in_the_tool(registry):
    must = [clause("category", "in", ["bags"]), clause("effective_price", "lte", ["300"])]
    simple = canonicalize("simple", "search_products", a_search(*must), registry)
    lean = canonicalize("lean", "search_products", {"branches": [{"must": must}]}, registry)
    assert not lean.errors and lean.branches == simple.branches and lean.context_action == "new"

    case = _case("C13")
    active = active_canonical(case, "lean", registry)
    refine = canonicalize("lean", "refine_search", {"changes": [
        {"operation": "replace", "field": "effective_price",
         "clauses": [clause("effective_price", "lte", ["250"], "עד 250")], "sourceText": "עד 250"}]}, registry)
    assert refine.context_action == "refine" and refine.tool == "search_products"
    assert score(case, Decision("search", canonical=refine), active).strict

    with pytest.raises(ShapeError):  # the removed fields are rejected, not ignored
        canonicalize("lean", "search_products", {"goal": "filter", "branches": [{"must": must}]}, registry)


def test_lean_schema_is_closed_and_within_strict_tool_limits():
    from evals.g0_contract.contracts import SCHEMAS

    def walk(node, counts):
        if isinstance(node, dict):
            if node.get("type") == "object":
                assert node.get("additionalProperties") is False
                counts["optional"] += len(set(node.get("properties", {})) - set(node.get("required", [])))
            counts["unions"] += "anyOf" in node or isinstance(node.get("type"), list)
            for value in node.values():
                walk(value, counts)
        elif isinstance(node, list):
            for value in node:
                walk(value, counts)

    counts = {"optional": 0, "unions": 0}
    walk(list(SCHEMAS["lean"].values()), counts)
    # Shared strict-mode limits (e.g. Anthropic strict tool use: <= 24 optional, <= 16 union parameters).
    assert counts["optional"] <= 24 and counts["unions"] <= 16, counts
