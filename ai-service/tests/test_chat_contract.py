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


def test_declarations_are_the_frozen_g0_lean_contract() -> None:
    lean = SCHEMAS["lean"]
    assert contract.SEARCH_SCHEMA == lean["search_products"]
    assert contract.REFINE_SCHEMA == lean["refine_search"]
    assert contract.GET_SCHEMA == lean["get_products"]
    assert {t.name: t.description for t in contract.TOOLS} == {
        name: DESCRIPTIONS[name] for name in ("search_products", "refine_search", "get_products")
    }


@pytest.mark.parametrize("fixture", _FIXTURES["valid"], ids=lambda f: f["name"])
def test_valid_wire_fixture_passes_the_shape_model(fixture: dict) -> None:
    args = contract.SearchArgs.model_validate(fixture["arguments"])
    # What goes to .NET: the same arguments, absent stays absent (no invented defaults, no nulls).
    assert contract.wire(args) == fixture["arguments"]


@pytest.mark.parametrize("fixture", _FIXTURES["invalidShape"], ids=lambda f: f["name"])
def test_invalid_wire_fixture_is_rejected(fixture: dict) -> None:
    with pytest.raises(ValidationError):
        contract.SearchArgs.model_validate(fixture["arguments"])
