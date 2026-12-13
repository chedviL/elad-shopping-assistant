# Claude Code — project context

ELAD Shopping Assistant (Fullstack & AI take-home). **Master document:** `docs/ELAD_Shopping_Assistant_Architecture_v0.3.md`
— local only (git-ignored, never published; it contains personal content). Read the relevant section before changing anything.
Current state: **Phase 4 (search engine) is finished. Development and review are closed:** G0–G6 approved (typed contracts and normalization, structured + semantic search on PostgreSQL/pgvector, the LLM on the real search tools, the verified natural answer, the public conversation API with server-side conversation storage); the independent engineering review and the repeated evaluation (after-G6 on `abc5a66`) and the final focused evaluation (`evaluation-suite` `26872c0` on `87d0a8f`: **PASS WITH LIMITATIONS**, ready for integration acceptance) are done, and the post-evaluation fixes are in. **The search-engine architecture and core components are frozen:** no rewrites, no model, embedding or ranking changes and no new capabilities without the owner's explicit approval; only local bug fixes with regression tests. The remaining product limitations are listed in [docs/FINDINGS_STATUS.md](docs/FINDINGS_STATUS.md) (branch `phase-4-search-g0`; code in `backend/Shopping.Application/Search` and `ai-service/app/indexing`, `app/search`, `app/chat`, R2.2 tests in `Shopping.Tests.Integration/Search`): contract experiment in `ai-service/evals/g0_contract/`; wire contract `lean`; primary LLM Claude Sonnet (`LLM_PROVIDER=anthropic`), Gemini = fallback LLM and the embedding provider; the search specification `docs/SEARCH_ENGINE_SPECIFICATION_*.md` is local only (git-ignored). Phase 3A is approved and merged (tag `v0.3-catalog-import`; R2.2 is the final demo catalog). Not in the engine (known, documented): verified alternatives and controlled relaxation, relativePrice, a sale filter, query expansion/rerank. **Phase 5 (storefront + shopping advisor in Angular, branch `phase-5-storefront`) is built and awaiting the owner's review**: read-only catalog API (`/api/catalog/*`), `listUpdate`/`activeListMessageId` in the chat contract (server decides the active list), UI in `frontend/src/app/{advisor,store,core/layout}`; .NET serves the built store from `wwwroot` (one container); product images are V4 signed URLs via IAM signBlob (`Shopping.Infrastructure/Images`, off locally by default). **Deployed to Cloud Run** for external testing: [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md) (`deploy/gcp/`: setup, seed, deploy builds in Cloud Build from the commit, verify runs live checks from inside Google); tester guide [docs/TESTING_GUIDE.md](docs/TESTING_GUIDE.md). The catalog tool writes only to the separate `shopping_demo` DB (current release R2.2); `catalog-data/` stays out of Git, the catalog contract `docs/CATALOG_GENERATION_REVIEW.md` is in Git (the generator and its tests depend on it). README.md has run commands; [docs/PROGRESS.md](docs/PROGRESS.md) has decisions and results; schema in [docs/DATABASE.md](docs/DATABASE.md). Everything under `Skeleton` names is TEMPORARY (removed in Phase 3).

## Standing rules
- Work phase by phase; never start the next phase without the owner's approval.
- Do not change an architectural decision from the master document without explicit approval.
- Never claim something works before running it. Report failures with the real output.
- No secrets in the repo: `.env` is local (create with `scripts/init-env.ps1`), `.env.example` holds names only.
- Never commit the master document, PDFs, local paths or personal details. CLAUDE.md's ToolBox block is stripped at commit
  time by the `strip-local-toolbox` git filter (see `.gitattributes`); keep that filter configured.
- Diagnostics/test routes (`[DiagnosticsOnly]`, `/internal/*`) must stay protected; `StartupGuards` refuses non-Development startup with diagnostics on, a static service token, startup migrations or the dev catalog seed.
- Catalog writes go through the Application services (one transaction + catalog advisory lock); cross-row rules live there, not in triggers. Never write catalog data with raw SQL; seed/import is insert-only and idempotent.
- Pin exact versions; keep lock files (`packages.lock.json`, `uv.lock`, `package-lock.json`) committed.
- Prefer clear, testable code over abstractions; no over-engineering.

## Service boundaries (binding)
- **Angular** (`frontend/`) talks **only** to .NET (relative `/api`, `/health`; dev proxy in `proxy.conf.json`).
- **.NET** (`backend/`, Domain ← Application ← Infrastructure, Api composes) owns data, business logic and **all business tools**.
- **Python** (`ai-service/`) owns the AI flow and model providers (Gemini / Fake). It **never** touches the DB; it calls .NET tools over HTTP with a service token.
- `AI_PROVIDER` is explicit (`gemini` | `fake`), never inferred; no silent fallback to Fake. `LLM_PROVIDER` / `EMBEDDING_PROVIDER` override it per role; changing the LLM must never change embeddings or force a reindex. Keep the business tool contract provider-neutral; provider quirks belong in the provider adapter. Key failover/retry stays inside the provider layer (`gemini_keys.py`); never switch keys to get around a quota. Never log key values.
- PostgreSQL 17 + pgvector is reachable only by .NET. Python is not published on the host.

## Tests and how to run them (memory-constrained Windows machine)
- **Always** run heavy commands through `scripts/run-guarded.ps1` (hard timeout + process-tree kill + free-RAM floor). One run at a time, never in parallel.
- .NET run/test/ef execute in the Linux SDK container via `scripts/dotnet.ps1` (Windows Smart App Control blocks locally built DLLs on the host). Build first, then `test --no-build`.
- Integration tests use real PostgreSQL+pgvector via Testcontainers (never EF InMemory). Containers carry label `elad-shopping.dev=1`.
- Python: `uv run python -m pytest` (pytest-timeout 30s per test; SAC may block the `pytest.exe` launcher). Live Gemini tests: `-m gemini`, skipped unless `AI_PROVIDER=gemini` + `GEMINI_API_KEY1`.
- Angular: `npm run build`, `npx ng test --watch=false` (rollup is overridden to `@rollup/wasm-node` for the same SAC reason).
- Do not skip or weaken tests to get green. Every network call has an explicit timeout.
