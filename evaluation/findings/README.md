# Findings for the development session

Written for: the main development session (Claude Code on `phase-4-search-g0`), which owns every fix.
The evaluation suite never changes system code. Each finding: scenario id, minimal reproduction, expected vs actual,
severity, component, classification, and how to re-check after a fix.

Template:

```
## F-<n>: <one line>
- Scenario(s): <ids>          Classification: PRODUCT_BUG | SPEC_CONFLICT | ...     Severity: critical | major | minor
- Component: <file / class>   Tested commit: <sha>     Run: evaluation/reports/<run-id>/
- Reproduce: POST /internal/tools/search with <minimal body>
- Expected: <truth + source (spec section / package truth set)>
- Actual: <HTTP status, code, path / counts>
- Re-check: uv run python -m evalrunner run --id <id>
```

Index: see `F-*.md` in this folder.
