"""The search_products wire fixtures shared with .NET (backend/contracts/search-wire-fixtures.json).

The same file is checked by the .NET normalizer (Shopping.Tests.Unit/Search/WireFixtureTests.cs).
Here the lean Pydantic model must accept every valid fixture and reject every invalid one,
so the two sides of the contract cannot drift apart.
"""

import json
from pathlib import Path

import pytest
from pydantic import ValidationError

from evals.g0_contract.contracts import LeanSearch

_PATH = Path(__file__).resolve().parents[2] / "backend" / "contracts" / "search-wire-fixtures.json"
FIXTURES = json.loads(_PATH.read_text(encoding="utf-8"))


@pytest.mark.parametrize("fixture", FIXTURES["valid"], ids=lambda f: f["name"])
def test_valid_fixture_matches_the_lean_model(fixture: dict) -> None:
    LeanSearch.model_validate(fixture["arguments"])


@pytest.mark.parametrize("fixture", FIXTURES["invalidShape"], ids=lambda f: f["name"])
def test_invalid_fixture_is_rejected_by_the_lean_model(fixture: dict) -> None:
    with pytest.raises(ValidationError):
        LeanSearch.model_validate(fixture["arguments"])
