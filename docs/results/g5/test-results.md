# G0B / G5 — test results

Run: 2026-12-11, branch `phase-4-search-g0`. The .NET tests ran in the Linux SDK container (`scripts/dotnet.ps1`)
against real PostgreSQL 17 + pgvector (Testcontainers), with `REQUIRE_R22_CATALOG=1` and `REQUIRE_R22_EMBEDDINGS=1`.
The integration suite ran in three parts because of the memory guard. The counts below come from the xUnit TRX reports.

| Suite | Total | Passed | Failed | Not run |
|---|---|---|---|---|
| .NET unit | 248 | 248 | 0 | 0 |
| .NET integration, part 1 (everything except the two G3 classes) | 142 | 142 | 0 | 0 |
| .NET integration, SemanticSearchTests | 7 | 7 | 0 | 0 |
| .NET integration, R22RealEmbeddingTests (real Gemini vectors) | 3 | 3 | 0 | 0 |
| Python `uv run python -m pytest` | 173 | 173 | 0 | 0 |

`ruff check` is clean.

The first run of integration part 1 failed 2 of 142: the two new finalize tests got HTTP 400. `FinalizeRequest.SchemaVersion`
was a required string, while the other tool requests take it as optional (`string?`). The contract was aligned with
them. The tests were not changed. Python always sends `schemaVersion`, so the live path was not affected.

## New tests

- **.NET integration (`SearchToolsApiTests`):**
  - `Finalize_rechecks_the_exact_skus_on_live_rows_and_formats_and_compares_values_in_dotnet`:
    - An eligible SKU stays eligible, an ineligible one (price above the budget) is reported ineligible, and a missing size is reported unavailable.
    - Prices are formatted by .NET ("279.90 ₪").
    - A value that differs from what the model saw is reported `changed` with the live value.
    - The predicates `lt` / `gt` / `value` evaluate as expected.
  - `Finalize_rejects_unknown_operations_refs_and_fields_and_search_candidates_carry_the_description`:
    - Returns `unsupported_operation`, `unknown_ref` and `invalid_value` (a non-public field such as `cost_price`).
    - Search candidates carry `descriptionHe` and the product attributes.
- **Python `tests/test_grounding.py` (18 offline tests):**
  - verified
  - changed live price
  - raw price in the text
  - unknown placeholder
  - fact of another product (`wrong_subject`)
  - failed predicate
  - ineligible recommendation
  - audit unavailable
  - paragraph deletion
  - dependent paragraph
  - opening paragraph removed
  - non-blocking finding
  - conversational turn
  - frame errors
  - finalize unavailable
  - no-match fallback
  - duplicate currency
  - empty claim
- **Python `tests/test_chat_orchestrator.py`:** updated to the draft contract (draft → checks → audit → finalize).

## Real-model evaluations (`ai-service/evals/g0b_response`, Claude Sonnet 5.5, R2.2)

| Run | What | Result | Cost |
|---|---|---|---|
| `20261211-092612-mutations` | 19 drafts on a real S2 result: 14 broken on purpose, 5 valid | 14/14 blocked, 0 leaks, 5/5 valid drafts published | $0.21 |
| `20261211-093031-live-final` | 23 turns: the G4 scenarios plus 5 held-out questions | 19 verified, 1 not_required, 3 fallback; 0 parse failures | $0.76 |

Published answers with their verification: [traces.md](traces.md).
