# ELAD Shopping Assistant

Hebrew shopping assistant — Angular + ASP.NET Core (.NET 10) + Python AI service (FastAPI, Gemini) + PostgreSQL 17 with pgvector.
Architecture (master document): [docs/ELAD_Shopping_Assistant_Architecture_v0.3.md](docs/ELAD_Shopping_Assistant_Architecture_v0.3.md).

> **Status: Phase 1 — Walking Skeleton.** Proves every communication hop with real calls. The diagnostics page,
> `/api/skeleton/*` and `/internal/*/skeleton/*` routes and the `skeleton_items` table are temporary and are enabled
> only in Development.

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
| `backend/` | `Shopping.Domain`, `Shopping.Application`, `Shopping.Infrastructure`, `Shopping.Api`, unit + integration tests (`Shopping.slnx`) |
| `ai-service/` | FastAPI app: `api/`, `orchestration/`, `providers/` (gemini, fake), `tools/` (allowlist), `clients/` (.NET), tests |
| `frontend/` | Angular 21 app: `core/api` (the only HTTP gateway), `features/skeleton` (temporary diagnostics page) |
| `scripts/` | `init-env.ps1`, `dotnet.ps1`, `run-guarded.ps1`, `smoke.ps1`, `collect-local-ca.ps1` |
| `docker-compose.yml` | postgres, api, ai-service (local development only) |

## Prerequisites

Docker Desktop, Node.js 24 LTS, Python 3.13 + [uv](https://docs.astral.sh/uv/), .NET SDK 10 (optional on the host — see below).

## First-time setup

```powershell
./scripts/init-env.ps1          # creates .env with random local secrets (never committed)
# optional: put a real key in .env -> GEMINI_API_KEY=...   (without it the Fake provider is used)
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

Migrations are applied automatically on API startup in Development (`Database:ApplyMigrationsOnStartup`).

## Tests

On a memory-constrained machine wrap each command with the guard (hard timeout, kills the whole process tree, free-RAM floor), one at a time:

```powershell
./scripts/run-guarded.ps1 -FilePath <exe> -Arguments '<args>' -TimeoutSeconds 300 -MinAvailableMB 400 -WorkingDirectory <dir> [-DockerCleanupLabel 'elad-shopping.dev=1']
```

| Suite | Command (working dir) |
|---|---|
| .NET build | `../scripts/dotnet.ps1 build Shopping.slnx` (`backend/`) |
| .NET unit | `../scripts/dotnet.ps1 test --project Shopping.Tests.Unit --no-build` |
| .NET integration (real PostgreSQL + pgvector via Testcontainers) | `../scripts/dotnet.ps1 test --project Shopping.Tests.Integration --no-build` |
| Python | `uv run pytest` and `uv run ruff check .` (`ai-service/`) |
| Python, live Gemini (needs `GEMINI_API_KEY`) | `uv run pytest -m gemini` |
| Angular | `npm run build` and `npx ng test --watch=false` (`frontend/`) |

**Why `scripts/dotnet.ps1`?** It runs `dotnet` inside the official .NET 10 SDK Linux container. On machines where Windows
Smart App Control blocks locally built DLLs, `dotnet run/test/ef` cannot run on the host. Elsewhere, plain `dotnet` in
`backend/` works the same. EF migrations:
`../scripts/dotnet.ps1 tool run dotnet-ef migrations add <Name> --project Shopping.Infrastructure --startup-project Shopping.Api --output-dir Persistence/Migrations`.

## Configuration

All settings come from environment variables (`.env` for Compose; see `.env.example`). Key ones:

| Variable | Used by | Meaning |
|---|---|---|
| `POSTGRES_*` | postgres, api | Local database credentials |
| `AI_SERVICE_TOKEN` | api → ai-service | Static dev token .NET presents to Python |
| `TOOLS_SERVICE_TOKEN` | ai-service → api | Static dev token Python presents to .NET internal tools |
| `LLM_PROVIDER` | ai-service | `auto` (Gemini if a key exists, else Fake), `gemini`, `fake` |
| `GEMINI_API_KEY`, `GEMINI_MODEL`, `GEMINI_EMBEDDING_MODEL`, `EMBEDDING_DIMENSIONS` | ai-service | Model provider settings |

Static tokens and diagnostics routes are **development only**: the API refuses to start outside Development if either is enabled.
