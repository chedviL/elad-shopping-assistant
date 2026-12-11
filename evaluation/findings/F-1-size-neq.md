# F-1: `size neq` is rejected although the search specification allows size negation in P0

- Scenario: STRUCTURED-055  Classification: PRODUCT_BUG (or SPEC_CONFLICT if the owner narrows the spec)  Severity: major
  (package marks it critical; impact assessed as major: a supported customer request "not size 38" is refused, no wrong
  data is returned)
- Component: `backend/Shopping.Application/Search/Structured/SearchFields.cs` — `CoreFields`, `Size` allows `eq, in`;
  `IntentNormalizer` / `EligibilityEvaluator` / SQL compiler would need `neq` for size.
- Tested commit: `5a27e0d`  Run: `evaluation/reports/20261210-135026-deterministic/`
- Reproduce: `POST /internal/tools/search` (service token)

```json
{"contractVersion":"1.0","requestId":"r1","toolCallId":"r1","search":{"branches":[{"must":[
  {"field":"size","operator":"neq","values":["footwear_eu:38"],"sourceText":"לא 38"}]}]},"limit":24}
```

- Expected (spec v1.1 §7.2, line 544: "ב-P0 צבע/מידה negation כאשר קיים קוד, לא על null"): HTTP 200; eligible = active,
  in-stock SKUs that HAVE a size and whose size is not footwear_eu:38; unsized SKUs are Unknown (excluded). Package truth
  set `expected-results.json#/STRUCTURED-055`, re-derived independently by `evalrunner verify` (cross-check).
- Actual: HTTP 422 `invalid_operator`, path `search.branches[0].must[0].operator`, "'neq' is not allowed for size.
  Allowed: eq, in."
- Note: colour negation (`color neq`) is implemented and passes (STRUCTURED cases with color neq).
- Re-check: `uv run python -m evalrunner run --id STRUCTURED-055` (from `evaluation/`).
