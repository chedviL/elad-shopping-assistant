# FORMA — ELAD Shopping Assistant

A Hebrew fashion store with a conversational shopping advisor. A shopper describes what they need in their own words
("white sneakers, size 38, up to 300 ₪", "something warm for a winter hike") and gets real products from the store's
catalog: the exact color and size (one SKU), its live price and stock, and a short explanation. The advisor never
invents a product, price or stock figure. Every card comes from the database in the same turn, and every number in
the text is checked against those cards before the answer is shown.

**Live site:** https://shopping-api-1026545748360.me-west1.run.app

**Demo accounts (shared by all visitors; do not enter personal information):**

| Email | Password |
| --- | --- |
| `demo1@forma.example` | `FormaDemo1!` |
| `demo2@forma.example` | `FormaDemo2!` |

The sign-in screen has a card for each account that fills the form in one click. There is no registration and no
guest mode. The catalog, the advisor and the conversation history are available only after sign-in.

## Architecture

- **Angular 21** (`frontend/`): an RTL store (home, categories, product page with color and size), the advisor panel
  (expand, collapse, mobile sheet), the sign-in screen and "My conversations". It talks only to .NET (`/api`).
- **ASP.NET Core (.NET 10)** (`backend/`): owns the data, the business logic and all business tools (structured
  search, product lookups), the public API, sign-in (ASP.NET Core Identity with server-side sessions), and the
  conversation store. It serves the built store from the same container.
- **Python FastAPI** (`ai-service/`): the AI flow only. The LLM (Claude Sonnet; Gemini as fallback) calls the .NET
  tools over HTTP. A deterministic grounding and audit step then turns the answer into verified text and SKU cards.
  This service never touches the database.
- **PostgreSQL + pgvector**: the catalog (300 products, about 2,000 SKUs, R2.2), semantic search documents (Gemini
  embeddings), users, sessions, conversations, and the Data Protection key ring.
- **Google Cloud Run** (two services, `me-west1`), Cloud SQL, a private Cloud Storage bucket (product photos served
  through short-lived signed URLs), Secret Manager and Cloud Build. Deploys run from the exact Git commit.

## Key engineering decisions

- **The server decides, the model phrases.** Hard constraints (category, color, size, budget, stock) are SQL filters
  on one SKU. The model may only pick from tool results. Product cards are built from live data, never from model
  text. A turn that cannot be verified falls back to a safe answer instead of guessing.
- **The conversation state lives on the server.** The "active list" that gives "the second one" its meaning is stored
  per conversation (`activeListMessageId`). Conversations belong to a user, are restored after reload, and are
  isolated between accounts.
- **Clear service boundaries.** Angular ↔ .NET ↔ Python. Provider quirks stay inside the provider adapter. Changing
  the LLM never changes the embeddings.
- **Security:** cookie sessions (`__Host-`, HttpOnly, Secure, SameSite=Strict) backed by a server-side session row,
  so logout revokes a copied cookie. Anti-forgery tokens on every state change. Generic login errors, lockout and
  rate limits. Owner checks on every conversation route (another user's conversation returns 404). The key ring is
  encrypted with a certificate from Secret Manager. Diagnostics routes are refused outside Development.
- **Safe deploys:** the API is first deployed as a no-traffic candidate (tag `candidate`) and checked, then promoted.
  Migrations run as a separate step after a full database dump, never at startup.

## AI and tools used

- In the product: Claude Sonnet (Anthropic API) for the conversation and tool calls, Gemini for embeddings (and as
  a fallback LLM).
- In development: Claude Code was used as a pair programmer for implementation, tests, reviews and deployment
  scripts. Decisions, scope and acceptance stayed with the owner. Docs: [docs/PROGRESS.md](docs/PROGRESS.md).

## Tests actually run for this release (2026-12-14)

- Angular: production build, plus 89/89 unit tests (14 files).
- .NET: 271/271 unit tests; integration tests on real PostgreSQL+pgvector (Testcontainers) for sign-in, the
  migration, the contracts, conversations, the storefront and deployment safety: 104/104, then 66/66 after the
  forwarded-proto fix. The full suite (459 + R2.2 search 157) and Python (289) ran on the source branches before
  this integration. Search-engine code was not changed in this release.
- Live, against the deployed candidate and then the public URL (from inside Google Cloud):
  - security: 24/24 (anonymous access refused, both sign-ins, catalog and signed images, CSRF, cross-user
    read/post/delete refused, delete, refresh, logout revokes the old cookie);
  - the whole catalog: 291 products, 51 category counts, 725/725 signed images, bucket private;
  - 12 real advisor turns. Every product card was checked against the live product page (same SKU, color, size,
    price, in stock). The turns covered hard filters, need-based search, color and size with budget, no matches, a
    new request after no matches, a budget change, follow-up colors, the cheapest of the shown products, a
    comparison, a refused request to invent a price or stock figure, and a fresh conversation with no leaked context;
  - a browser pass (Chromium, desktop and mobile): sign-in, store, category, product, advisor, cancel, reload,
    history, logout, and switching users with nothing of the previous user left on screen.

## Known limitations

- No verified alternatives or controlled relaxation: when nothing matches, the advisor says so and asks. It does not
  offer a near miss on its own (for example, a unisex raincoat for "women's coats up to 400 ₪").
- Color matching follows the catalog's color names. "Blue" can return light blue and navy shirts.
- Some turns return a safe fallback instead of a full answer, by design. Comparisons are basic.
- The demo accounts are shared, so their history is visible to every visitor who uses them.
- Limits are per IP and per instance (abuse and cost guard, not a global quota).
- Cloud SQL is a free-trial instance with no managed backups. Backups are logical dumps kept as private images
  (see [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md)).
- More detail: [docs/FINDINGS_STATUS.md](docs/FINDINGS_STATUS.md), [docs/AUTHENTICATION.md](docs/AUTHENTICATION.md),
  [docs/UX_PRODUCT_POLISH.md](docs/UX_PRODUCT_POLISH.md).

## Architecture in one picture

```
Browser ── Angular (frontend/) ──/api, /health──► .NET API (backend/) ──EF Core──► PostgreSQL 17 + pgvector
                                                     │   ▲
                         Bearer AI_SERVICE_TOKEN     │   │  Bearer TOOLS_SERVICE_TOKEN
                                                     ▼   │  (/internal/tools/*, /internal/index/*)
                                                Python AI service (ai-service/) ──► Gemini (or Fake provider)
```

- Angular talks only to .NET. .NET owns data, business logic and the tools. Python owns the AI flow and model providers and never touches the DB.
- The Python service is not published on the host; only .NET reaches it on the Compose network.

## Repository layout

| Path | Contents |
|---|---|
| `backend/` | `Shopping.Domain`, `Shopping.Application`, `Shopping.Infrastructure`, `Shopping.Api`, `Shopping.CatalogTool`, unit + integration tests (`Shopping.slnx`) |
| `ai-service/` | FastAPI app: `api/`, `orchestration/`, `providers/` (gemini, fake), `tools/` (allowlist), `clients/` (.NET), tests |
| `frontend/` | Angular 21 storefront + shopping advisor: `core/api` (the only HTTP gateway), `core/layout`, `advisor/` (conversation store, panel, composer), `store/` (home, category, product pages), `shared/`, `features/skeleton` (temporary diagnostics page) |
| `scripts/` | `init-env.ps1`, `dotnet.ps1`, `run-guarded.ps1`, `smoke.ps1`, `collect-local-ca.ps1`, `demo-db.ps1`, `catalog-tool.ps1`, `catalog/` (registry generator) |
| `catalog-data/` | Catalog releases and generated registry — local only, git-ignored |
| `docker-compose.yml` | postgres, api, ai-service (local development); `demo` profile: api-demo + ai-service-demo over `shopping_demo` |
| `deploy/gcp/` | Cloud Run deployment: `setup.ps1`, `seed-database.ps1`, `deploy.ps1` (see [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md)) |

## Prerequisites

Docker Desktop, Node.js 24 LTS, Python 3.13 + [uv](https://docs.astral.sh/uv/), .NET SDK 10 (optional on the host — see below).

## First-time setup

```powershell
./scripts/init-env.ps1          # creates .env with random local secrets (never committed)
# then choose the provider explicitly in .env:
#   AI_PROVIDER=gemini + GEMINI_API_KEY1 (primary) [+ GEMINI_API_KEY2..5 backups]   or   AI_PROVIDER=fake (offline)
cd frontend; npm ci; cd ..
cd ai-service; uv sync; cd ..
```

TLS-inspecting network (antivirus / filtering proxy)? Run `./scripts/collect-local-ca.ps1` once; containers then trust `certs/local-ca-bundle.crt` (git-ignored).

## Run

```powershell
docker compose up -d --build                    # postgres + api (http://localhost:5080) + ai-service (internal only)
cd frontend; npm start                          # http://localhost:4200 (proxies /api and /health to .NET)
./scripts/smoke.ps1                             # end-to-end check of every hop
./scripts/smoke.ps1 -FrontendUrl http://localhost:4200
docker compose down                             # add -v to also delete the database volume
```

Migrations are applied automatically on API startup in Development (`Database:ApplyMigrationsOnStartup`), followed by
the idempotent development catalog seed (`Database:SeedDevelopmentCatalog`; existing entries are skipped, never
overwritten). Outside Development the API refuses to start with either setting enabled.

**Storefront on the real catalog (R2.2).** The development database holds only the small seed. To browse the demo
catalog, run the read-only demo API and point the dev server at it:

```powershell
docker compose --profile demo up -d --build api-demo   # http://localhost:5081, over shopping_demo
cd frontend; npm run start:demo                        # http://localhost:4200, proxies /api and /health to 5081
```

The advisor needs the AI service and spends real model calls; UI tests mock the conversation API instead.

**Product images (signed URLs).** Images are off by default (`Images:Signer=none`, the UI shows placeholders). In the
cloud the API signs URLs with its own identity (`Images:Credentials=metadata`). To see the real images locally you need
a developer login with `iam.serviceAccountTokenCreator` on the `shopping-api` account (granted per developer, removed
afterwards): run `./scripts/images-dev-token.ps1` (writes a 1-hour token to `.local/`, never printed; rerun when it
expires), then add the overlay:
`docker compose -f docker-compose.yml -f docker-compose.images-local.yml --profile demo up -d --build api-demo`.
The demo API also serves the built store at http://localhost:5081; the advisor there needs `ai-service-demo` (same
profile; spends real model calls).

To browse the database read-only (DBeaver or `psql`, no credentials on the command line) see
[docs/DATABASE.md §10](docs/DATABASE.md#10-צפייה-ב-db-לקריאה-בלבד-dbeaver--psql).

## Catalog demo database

The catalog tool never writes to the development database. Full flow and rules: [docs/CATALOG_IMPORT.md](docs/CATALOG_IMPORT.md).

```powershell
./scripts/demo-db.ps1                                         # create shopping_demo only if missing
./scripts/catalog-tool.ps1 -Database shopping_demo migrate
./scripts/catalog-tool.ps1 validate --registry /data/registry/contract-2.1 --release /data/releases/r2.1 --report /reports/validate.json
./scripts/catalog-tool.ps1 -Database shopping_demo import --registry /data/registry/contract-2.1 --release /data/releases/r2.1 --dry-run
./scripts/catalog-tool.ps1 -Database shopping_demo update-descriptions --registry /data/registry/contract-2.1 --release /data/releases/r2.2 --dry-run
python -I scripts/catalog/generate_registry.py --contract docs/CATALOG_GENERATION_REVIEW.md --out catalog-data/registry/contract-2.1 [--check]
```

## Semantic index (G3)

The index lives in `product_search_documents` (one deterministic document per product; vector of the configured space
`Search:Embedding` = model/dimensions/profile, default `gemini-embedding-2/768/task-prefix-v1`). Indexing is an explicit
job, never part of a chat request; it writes only derived vectors, never catalog data.

```powershell
docker compose --profile demo up -d --build api-demo        # API over shopping_demo on http://localhost:5081 (no migrations, no seed, no diagnostics)
cd ai-service
uv run python -m app.indexing coverage --base-url http://localhost:5081
uv run python -m app.indexing index    --base-url http://localhost:5081 [--include-failed] [--export ../catalog-data/embeddings/r2.2-documents.gemini-embedding-2.768.task-prefix-v1.json]
uv run python -m app.indexing embed-queries --input ../backend/contracts/g3-semantic-eval.json --output ../catalog-data/embeddings/r2.2-queries.gemini-embedding-2.768.task-prefix-v1.json
uv run python -m evals.g3_semantic.run --base-url http://localhost:5081   # retrieval baseline + latency (real Gemini query embeddings)
```

The exported vector files (local, git-ignored) let the .NET tests replay the real index offline; each vector is bound to
its product slug, content hash and builder version and is rejected if the document changed.

## Chat orchestrator (G4) and verified answer (G5)

`POST /internal/ai/chat` on the AI service (internal, service token) runs one bounded turn: LLM → real .NET tool(s) →
draft → checks → `finalize` → audit → verified answer, with a full trace (tool arguments, model view of the results, timings, token cost). Set
`LLM_PROVIDER=anthropic` (primary) or `gemini` (fallback); embeddings stay on Gemini.

```powershell
docker compose --profile demo up -d --build api-demo        # tools over shopping_demo (R2.2) on http://localhost:5081
cd ai-service
uv run python -m evals.g4_chat.run --base-url http://localhost:5081 --llm anthropic --max-cost-usd 1   # real model, billed; [--cases E1,H1,...]
uv run python -m evals.g4_chat.h1_variants --base-url http://localhost:5081                           # H1 variants straight to .NET (no LLM)
uv run python -m evals.g4_chat.traces evals/g4_chat/results/<run> ../docs/results/g4/traces.md E1.1,H1.1   # readable traces of chosen turns
uv run python -m evals.g0b_response.mutations --base-url http://localhost:5081 --max-cost-usd 0.5   # G0B: 19 broken/valid drafts on a real result, billed
uv run python -m evals.g0b_response.live --base-url http://localhost:5081 --max-cost-usd 1.2        # G5: real questions + held-out, billed; [--cases E1,HO1,...]
```

## Tests

On a memory-constrained machine wrap each command with the guard (hard timeout, kills the whole process tree, free-RAM floor), one at a time:

```powershell
./scripts/run-guarded.ps1 -FilePath <exe> -Arguments '<args>' -TimeoutSeconds 300 -MinAvailableMB 400 -WorkingDirectory <dir>
```

When the guard aborts a run it also removes that run's containers (the `dotnet.ps1` / `catalog-tool.ps1` container and its
Testcontainers databases), found by a per-run label `elad-shopping.run=<id>`; containers of other runs are never touched.

| Suite | Command (working dir) |
|---|---|
| .NET build | `../scripts/dotnet.ps1 build Shopping.slnx` (`backend/`) |
| .NET unit | `../scripts/dotnet.ps1 test --project Shopping.Tests.Unit --no-build` |
| .NET integration (real PostgreSQL + pgvector via Testcontainers) | `../scripts/dotnet.ps1 test --project Shopping.Tests.Integration --no-build` |
| Search engine on the real R2.2 catalog (part of integration; needs the local `catalog-data/`, mounted read-only — skipped with a reason otherwise) | `../scripts/dotnet.ps1 test --project Shopping.Tests.Integration --no-build --filter-namespace Shopping.Tests.Integration.Search` (examples → `backend/TestResults/search-examples.txt`) |
| G3 semantic tests (each R2.2 database is heavy: on a small machine run these classes one at a time, and the rest with `--filter-not-class`) | `... --filter-class Shopping.Tests.Integration.Search.SemanticSearchTests` (synthetic vectors) and `... --filter-class Shopping.Tests.Integration.Search.R22RealEmbeddingTests` (real Gemini vectors from `catalog-data/embeddings/`; required when the file exists; examples → `backend/TestResults/semantic-examples.txt`) |
| Python | `uv run python -m pytest` and `uv run ruff check .` (`ai-service/`) |
| Python, live Gemini (needs `AI_PROVIDER=gemini` + `GEMINI_API_KEY1`) | `uv run python -m pytest -m gemini` (includes a real failover check) |
| G0 contract experiment (real Gemini calls, uses quota) | `uv run python -m evals.g0_contract.run --set heldout --contracts simple,lean --reps 2` (`ai-service/`; results under `evals/g0_contract/results/`) |
| Angular | `npm run build` and `npx ng test --watch=false` (`frontend/`) |
| Catalog scripts (registry generator, description patch) | `python -I scripts/catalog/test_generate_registry.py` and `python -I scripts/catalog/test_apply_description_patch.py` (repo root; fail if the contract is missing) |

**Why `scripts/dotnet.ps1`?** It runs `dotnet` inside the official .NET 10 SDK Linux container. On machines where Windows
Smart App Control blocks locally built DLLs, `dotnet run/test/ef` cannot run on the host. Elsewhere, plain `dotnet` in
`backend/` works the same. EF migrations:
`../scripts/dotnet.ps1 tool run dotnet-ef migrations add <Name> --project Shopping.Infrastructure --startup-project Shopping.Api --output-dir Persistence/Migrations`.
For the same reason Python tests run as `python -m pytest`: Smart App Control may block the `pytest.exe` launcher that `uv` creates.

## Configuration

All settings come from environment variables (`.env` for Compose; see `.env.example`). Key ones:

| Variable | Used by | Meaning |
|---|---|---|
| `POSTGRES_*` | postgres, api | Local database credentials |
| `AI_SERVICE_TOKEN` | api → ai-service | Static dev token .NET presents to Python |
| `TOOLS_SERVICE_TOKEN` | ai-service → api | Static dev token Python presents to .NET internal tools |
| `AI_PROVIDER` | ai-service | **Required**: `gemini` or `fake`. No default, no silent fallback (see below) |
| `ANTHROPIC_API_KEY`, `ANTHROPIC_MODEL`, `ANTHROPIC_EFFORT` | ai-service | Only with `LLM_PROVIDER=anthropic` (defaults: `claude-sonnet-5-5`, `low`); strict tool use on `search_products` + structured final reply (`ANTHROPIC_STRICT_TOOLS`). Set the key with `scripts/set-anthropic-key.ps1` (hidden input) |
| `LLM_PROVIDER`, `EMBEDDING_PROVIDER` | ai-service | Optional per-role overrides (default: `AI_PROVIDER`). Changing only the LLM never changes the embedding space, so it never requires a reindex |
| `GEMINI_API_KEY1` … `GEMINI_API_KEY5` | ai-service | Key 1 = primary, 2–5 = backups (one Google Cloud project each) |
| `GEMINI_MODEL`, `GEMINI_EMBEDDING_MODEL`, `EMBEDDING_DIMENSIONS` | ai-service | Model IDs (defaults: `gemini-3.5-flash-lite`, `gemini-embedding-2`, 768) |
| `GEMINI_TIMEOUT_SECONDS`, `GEMINI_MAX_ATTEMPTS`, `GEMINI_RETRY_BUDGET_SECONDS` | ai-service | Per-attempt timeout (15 s), attempts per key (3), total retry budget (20 s) |

Static tokens and diagnostics routes are **development only**: the API refuses to start outside Development if either is enabled.

### AI provider and keys

- `AI_PROVIDER` is chosen explicitly. With `gemini`, the service refuses to start without `GEMINI_API_KEY1`, and a failing
  Gemini returns an error code (`llm_auth_failed`, `llm_quota_exceeded`, `llm_unavailable`, `llm_bad_request`); it is
  **never** answered by the Fake provider. `fake` is for tests and offline local runs only.
- Key handling lives entirely in `ai-service/app/providers/gemini_keys.py` (the orchestrator never sees keys):

| Failure | Retry same key | Use next key | Result code |
|---|---|---|---|
| Key/project rejected (401, 403, invalid key) | no | **yes** | `auth_failed` if all keys are rejected |
| Quota / rate limit (429) | only if Google's own retry delay fits the budget | **never** | `quota_exceeded` |
| Overload / server error (408, 5xx), network timeout | yes, exponential backoff 0.5 s → 1 s → 2 s (cap 4 s, jitter) | no (provider-wide) | `unavailable` |
| Invalid request (other 4xx), TLS verification failure | no | no | `bad_request` |

- A rejected key is skipped for 10 minutes, then tried again. The SDK's own retries are disabled so attempts never multiply.
- Logs name keys only by position (`key=key2`), with the correlation id; key values are never logged, and configuration
  errors never echo values.
