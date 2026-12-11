# Evaluation suite (independent of the implementation)

Written for: whoever runs or extends the evaluation (development session, reviewer, interviewer).

An independent, reproducible evaluation of the ELAD Shopping Assistant. The truth comes from an external package
(613 development scenarios, a standalone reference oracle, precomputed truth sets) and is **never** computed with the
search engine under test. The final acceptance set is kept outside this repository.

```
evaluation/
  package/              the extracted external package, byte-for-byte (catalog.json is git-ignored; see below)
  package-manifest.json SHA-256 of the source file and of every extracted file
  tools/extract_package.py   safe extractor (no path escape, no silent overwrite, read-back hashes)
  evalrunner/           CLI: verify, list, run, score, compare  (stdlib + jsonschema, no application imports)
  tests/                self-tests of the scorer (it must be able to fail)
  run-system.ps1        executes prepared requests against the real system through the project's guards
  CONTRACT-MAPPING.md   package format ↔ real tool contracts, semantics compared, known gaps
  triage.json           human classification of failures (overrides automatic rules; with rationale)
  findings/             bug reports for the development session
  experiments/          planned experiments: EMB-01 embedding comparison (plan + draft query set; not run)
  suites/regression.txt case ids of the regression suite
  reports/<run-id>/     results.json (structured, comparable) + report.md (readable)
  runs/<run-id>/        raw requests/responses (git-ignored)
```

## Setup (once per clone)

```powershell
# from the repo root; the package file itself is not in Git
python -I evaluation/tools/extract_package.py <path-to>/elad-dev.txt
cd evaluation
$env:SSL_CERT_FILE = "<repo>\certs\local-ca-bundle.crt"   # only on a TLS-inspecting network
uv sync
```

`catalog.json` is the R2.2 catalog with CRLF line endings; it stays out of Git like all catalog data. `verify` proves it
equals `catalog-data/releases/r2.2/catalog-products-r2.2.json` byte-for-byte after LF→CRLF.

## Commands (from `evaluation/`)

| Purpose | Command |
|---|---|
| Package integrity, data version, oracle re-run, independent cross-check | `uv run python -m evalrunner verify` |
| Scorer self-tests | `uv run python -m unittest discover -s tests -t .` |
| One case | `uv run python -m evalrunner run --id SMOKE-001` |
| Smoke | `uv run python -m evalrunner run --suite smoke` |
| All deterministic G1/G2 (no LLM, no cost) | `uv run python -m evalrunner run --suite deterministic` |
| By gate / layer | `... run --stage G2` · `... run --layer attribute` |
| Regression | `... run --suite regression` |
| G5 baseline (G1/G2 + conversation refine, finalize under data change, semantic hard-filter pools, contract/security probes; no LLM, no cost) | `... run --suite g5`, then see [baseline-g5/README.md](baseline-g5/README.md) |
| Full (all 613; non-runnable layers get SKIPPED / NOT_IMPLEMENTED with reasons) | `... run --suite full` |
| Real LLM / end-to-end / performance | `... run --suite llm\|e2e\|performance` — not runnable yet; prints why (and a call estimate for LLM) and makes no call |
| Embedding model comparison EMB-01 (planned; prints plan and call volume, makes no call) | `... run --suite embeddings` |
| Fast mode (one request per case, counts + visible subset only) | add `--depth counts` |
| Re-score after triage | `uv run python -m evalrunner score --run <run-id>` |
| Compare two runs | `uv run python -m evalrunner compare <run-a> <run-b>` (exit 1 on a PASS → non-PASS regression) |

Add `--skip-build` when the backend was just built. Each run writes `reports/<run-id>/results.json` and `report.md`.

## How the system is exercised (G1/G2)

`run-system.ps1` builds the backend and runs only `Shopping.Tests.Integration/Evaluation/EvaluationExecutor` — an
executor without assertions or expected data — via `scripts/run-guarded.ps1` and `scripts/dotnet.ps1`. It imports R2.2
through the normal `CatalogImportService` into a throwaway Testcontainers database and sends each prepared request
through the real HTTP pipeline (service token, binding, validation, controller, service, SQL). Isolation from a
parallel development session: own build-output volume (`elad-shopping-eval-dotnet-artifacts`), own SDK container label
(`elad-shopping.eval=1`, the only label the guard cleans up), catalog mounted read-only; `shopping_demo` and
`shopping_images` are never touched.

Memory policy (this machine is memory-constrained): `run-system.ps1` refuses to start while any development test
container (`elad-shopping.dev=1`) runs or when less than 900 MB is free, and its guard floor (650 MB) sits above the
development session's usual floor (400 MB), so under pressure the evaluation run is the one that stops. Do not run
other analyses while an evaluation run executes. A first full run (2026-12-10) ignored this and very likely pushed a
parallel development test run into its own memory guard; the pre-flight check exists because of that.

Complete sets: the tool returns ≤ 24 products and ≤ 6 SKUs per product with exact pre-limit counts. When a response is
incomplete, the executor re-sends the request with one extra partition clause (product_slug over all catalog products in
chunks of 20, then sku chunks of 6 for a truncated product). Partitions come from the catalog, never from the truth sets,
and the scorer checks that they add up to the system's own counts.

## Statuses, classification, independence

- Status: PASS · FAIL · ERROR (no evidence) · SKIPPED (not run, reason) · NOT_IMPLEMENTED (component absent in the
  tested commit). Nothing that did not run is ever PASS.
- A FAIL is classified BUG · TEST_DEFECT · SPEC_CONFLICT · NOT_IMPLEMENTED · DATA_VERSION_MISMATCH · UNTRIAGED; manual
  decisions live in `triage.json` with rationale and evidence. Critical failures are listed before any average.
- Truth sets are never edited. A corrected test keeps the original and the reason under `overrides/`.
- Real-LLM runs (later): explicit `--provider` and `--allow-paid`, a call/cost estimate first, the same truth for every
  provider; a fake provider is labelled as such and never reported as model quality. No paid calls exist today.
