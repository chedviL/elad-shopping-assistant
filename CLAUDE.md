# Claude Code — project context

ELAD Shopping Assistant (Fullstack & AI take-home). **Master document:** `docs/ELAD_Shopping_Assistant_Architecture_v0.3.md`
— local only (git-ignored, never published; it contains personal content). Read the relevant section before changing anything.
Current state: **Phase 1 — Walking Skeleton, approved** (README.md has run commands; [docs/PROGRESS.md](docs/PROGRESS.md) has decisions and results). Everything under `Skeleton` names is TEMPORARY.

## Standing rules
- Work phase by phase; never start the next phase without the owner's approval.
- Do not change an architectural decision from the master document without explicit approval.
- Never claim something works before running it. Report failures with the real output.
- No secrets in the repo: `.env` is local (create with `scripts/init-env.ps1`), `.env.example` holds names only.
- Never commit the master document, PDFs, local paths or personal details. CLAUDE.md's ToolBox block is stripped at commit
  time by the `strip-local-toolbox` git filter (see `.gitattributes`); keep that filter configured.
- Diagnostics/test routes (`[DiagnosticsOnly]`, `/internal/*`) must stay protected; `StartupGuards` refuses non-Development startup with diagnostics on or a static service token.
- Pin exact versions; keep lock files (`packages.lock.json`, `uv.lock`, `package-lock.json`) committed.
- Prefer clear, testable code over abstractions; no over-engineering.

## Service boundaries (binding)
- **Angular** (`frontend/`) talks **only** to .NET (relative `/api`, `/health`; dev proxy in `proxy.conf.json`).
- **.NET** (`backend/`, Domain ← Application ← Infrastructure, Api composes) owns data, business logic and **all business tools**.
- **Python** (`ai-service/`) owns the AI flow and model providers (Gemini / Fake). It **never** touches the DB; it calls .NET tools over HTTP with a service token.
- `AI_PROVIDER` is explicit (`gemini` | `fake`), never inferred; no silent fallback to Fake. Key failover/retry stays inside the provider layer (`gemini_keys.py`); never switch keys to get around a quota. Never log key values.
- PostgreSQL 17 + pgvector is reachable only by .NET. Python is not published on the host.

## Tests and how to run them (memory-constrained Windows machine)
- **Always** run heavy commands through `scripts/run-guarded.ps1` (hard timeout + process-tree kill + free-RAM floor). One run at a time, never in parallel.
- .NET run/test/ef execute in the Linux SDK container via `scripts/dotnet.ps1` (Windows Smart App Control blocks locally built DLLs on the host). Build first, then `test --no-build`.
- Integration tests use real PostgreSQL+pgvector via Testcontainers (never EF InMemory). Containers carry label `elad-shopping.dev=1`.
- Python: `uv run pytest` (pytest-timeout 30s per test). Live Gemini tests: `-m gemini`, skipped unless `AI_PROVIDER=gemini` + `GEMINI_API_KEY1`.
- Angular: `npm run build`, `npx ng test --watch=false` (rollup is overridden to `@rollup/wasm-node` for the same SAC reason).
- Do not skip or weaken tests to get green. Every network call has an explicit timeout.
