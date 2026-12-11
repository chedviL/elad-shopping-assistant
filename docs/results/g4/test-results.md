# G4 — test results

Run: 2026-12-11, branch `phase-4-search-g0`. The .NET tests ran in the Linux SDK container (`scripts/dotnet.ps1`)
against real PostgreSQL 17 + pgvector (Testcontainers), with `REQUIRE_R22_CATALOG=1` and `REQUIRE_R22_EMBEDDINGS=1`.
A missing catalog or vector file fails the run instead of skipping it. The integration suite ran in three parts, as in
G3, because of the memory guard. The counts below come from the xUnit TRX reports.

| Suite | Total | Passed | Failed | Not run |
|---|---|---|---|---|
| .NET unit | 248 | 248 | 0 | 0 |
| .NET integration, part 1 (everything except the two G3 classes) | 140 | 140 | 0 | 0 |
| .NET integration, SemanticSearchTests | 7 | 7 | 0 | 0 |
| .NET integration, R22RealEmbeddingTests (real Gemini vectors) | 3 | 3 | 0 | 0 |
| Python `uv run python -m pytest` | 155 | 155 | 0 | 0 |

`ruff check` is clean.

## New or changed tests in G4

- **.NET unit:**
  - `IntentNormalizerTests.A_quote_may_come_from_an_earlier_customer_message_of_the_trusted_context_and_keeps_its_id`
- **.NET integration:**
  - `SearchToolsApiTests`: the refine test now asserts `effectiveArguments`, and checks that re-sending them as a new search returns the same count.
- **Python `tests/test_chat_contract.py`:**
  - The lean schemas and descriptions are identical to the G0 `lean` contract.
  - Shape validation.
  - The wire form.
- **Python `tests/test_chat_orchestrator.py`:**
  - Happy path.
  - Validation repair.
  - .NET and provider failures.
  - Call budgets and the deadline.
  - refine and get.
  - Reference resolution.
  - `contextMessages`.
  - The `allow_tools` sequence.
- **Python `tests/test_anthropic_provider.py`:**
  - An answer-only call keeps the tools declared but sends `tool_choice: none`.

## Real end-to-end runs (real model + R2.2 + real embeddings)

- Final Claude run: `ai-service/evals/g4_chat/results/20261211-081730-claude-final/report.md`.
- Full traces of selected turns: [traces.md](traces.md).
- First Claude run, before the fixes: `ai-service/evals/g4_chat/results/20261211-080418-claude/`.
- Gemini subset: `ai-service/evals/g4_chat/results/20261211-081429-gemini/`.
- PROGRESS.md records the numbers, the misses and the cost.
