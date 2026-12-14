"""The G4 tool declarations are the lean contract measured in G0, unchanged; they accept the wire fixtures."""

import json
from pathlib import Path

import pytest
from pydantic import ValidationError

from app.chat import contract
from evals.g0_contract.contracts import DESCRIPTIONS, SCHEMAS

_FIXTURES = json.loads(
    (Path(__file__).resolve().parents[2] / "backend" / "contracts" / "search-wire-fixtures.json").read_text(
        encoding="utf-8"
    )
)


def _with_field_vocab(node: object) -> object:
    """The G0 declaration with its field list replaced by the current one (the only allowed difference)."""
    if node == contract.G0_FIELD_VOCAB:
        return contract._FIELD_VOCAB
    if isinstance(node, dict):
        return {k: _with_field_vocab(v) for k, v in node.items()}
    if isinstance(node, list):
        return [_with_field_vocab(v) for v in node]
    return node


def test_declarations_are_the_frozen_g0_lean_contract_except_the_field_list() -> None:
    lean = SCHEMAS["lean"]
    assert contract.SEARCH_SCHEMA == _with_field_vocab(lean["search_products"])
    assert contract.REFINE_SCHEMA == _with_field_vocab(lean["refine_search"])
    assert contract.GET_SCHEMA == _with_field_vocab(lean["get_products"])
    assert {t.name: t.description for t in contract.TOOLS} == {
        name: DESCRIPTIONS[name] for name in ("search_products", "refine_search", "get_products")
    }
    # The G0 list is the frozen one; the current one adds exactly the sale and stock fields (G8 F1).
    assert contract.G0_FIELD_VOCAB in json.dumps(lean["search_products"], ensure_ascii=False)
    for field in ("on_sale (eq", "quantity (eq N: at least N units"):
        assert field in contract._FIELD_VOCAB and field not in contract.G0_FIELD_VOCAB


def test_sale_and_stock_conditions_pass_the_shape_model_with_the_operators_dotnet_accepts() -> None:
    """.NET (SearchFields.CoreFields): on_sale eq true|false, quantity eq N (= stock_quantity >= N)."""
    args = contract.SearchArgs.model_validate(
        {
            "branches": [
                {
                    "must": [
                        {
                            "field": "category",
                            "operator": "eq",
                            "values": ["sneakers"],
                            "sourceText": "סניקרס",
                        },
                        {"field": "on_sale", "operator": "eq", "values": ["true"], "sourceText": "במבצע"},
                        {"field": "quantity", "operator": "eq", "values": ["3"], "sourceText": "3 זוגות"},
                        {"field": "color", "operator": "eq", "values": ["white"], "sourceText": "לבנות"},
                    ]
                }
            ],
            "options": {"sortBy": "price_asc"},
        }
    )
    must = contract.wire(args)["branches"][0]["must"]
    assert [c["field"] for c in must] == ["category", "on_sale", "quantity", "color"]
    with pytest.raises(ValidationError):  # an operator outside the contract is still rejected
        contract.SearchArgs.model_validate(
            {
                "branches": [
                    {
                        "must": [
                            {"field": "quantity", "operator": "at_least", "values": ["3"], "sourceText": "3"}
                        ]
                    }
                ]
            }  # fmt: skip
        )


@pytest.mark.parametrize("fixture", _FIXTURES["valid"], ids=lambda f: f["name"])
def test_valid_wire_fixture_passes_the_shape_model(fixture: dict) -> None:
    args = contract.SearchArgs.model_validate(fixture["arguments"])
    # What goes to .NET: the same arguments, absent stays absent (no invented defaults, no nulls).
    assert contract.wire(args) == fixture["arguments"]


@pytest.mark.parametrize("fixture", _FIXTURES["invalidShape"], ids=lambda f: f["name"])
def test_invalid_wire_fixture_is_rejected(fixture: dict) -> None:
    with pytest.raises(ValidationError):
        contract.SearchArgs.model_validate(fixture["arguments"])
