# Deployment (Google Cloud Run)

Two Cloud Run services in `me-west1`, one Cloud SQL database, images in Artifact Registry, secrets in Secret Manager.
Scripts: [deploy/gcp/](../deploy/gcp/). Everything runs from a developer machine with `gcloud` signed in as a project
owner; the deploy itself runs inside Cloud Build as the dedicated `shopping-build` service account.

```
Browser ──HTTPS──► shopping-api (public)  ── .NET API + the Angular store (wwwroot), one container
                      │  ▲      └── Cloud SQL connector (unix socket) ──► Cloud SQL `shopping` (PostgreSQL + pgvector)
       Google ID token│  │Google ID token (audience = API URL, caller must be shopping-ai)
                      ▼  │
                  shopping-ai (private: run.invoker = shopping-api only) ──► Anthropic (LLM), Gemini (query embeddings)
```

| Identity | Holds | Why |
|---|---|---|
| `shopping-api` | `cloudsql.client` (project); `iam.serviceAccountTokenCreator` on **its own** account; secret accessor on `shopping-db-connection`, `shopping-owner-cookie-key`; `run.invoker` on `shopping-ai` | DB, signing image URLs (IAM `signBlob`, no keys), calling the AI service |
| `shopping-ai` | secret accessor on `gemini-api-key-1`, `anthropic-api-key` | model providers |
| `shopping-build` | `run.admin`, `logging.logWriter`, `cloudsql.client` (project); `iam.serviceAccountUser` on the two runtime accounts; `artifactregistry.writer` on the one repository; secret accessor on the two DB passwords | builds and deploys, one-off seed, live checks |

No service-account keys exist; the product-image bucket stays private (signed V4 URLs, 60 minutes). The running API
connects as `shopping_app` (table read/write only); `shopping_owner` is used by the seed only.

## Order

```powershell
./deploy/gcp/setup.ps1            # once, idempotent: APIs, IAM above, secrets (random values generated in place), database + owner user
./deploy/gcp/seed-database.ps1    # once: copies the local shopping_demo catalog (R2.2, images, embeddings) to Cloud SQL
./deploy/gcp/deploy.ps1           # every release: Cloud Build builds both images from the commit, pushes, deploys, smoke checks
./deploy/gcp/verify.ps1           # live checks from inside Google as an anonymous visitor (see below)
```

- `seed-database.ps1` is insert-only: if the cloud database already holds the catalog it skips the restore and only
  refreshes the `shopping_app` role. It never re-imports from `catalog-data/` and never re-embeds. Conversations are not copied.
- `deploy.ps1` ships `git archive HEAD` as a few-MB "source image" to Artifact Registry; Cloud Build unpacks it, builds
  both images (public package sources, no local CA), pushes them tagged with the commit and deploys. So the deployed
  code is exactly the commit, and nothing heavy runs on the developer machine. (Why not `gcloud builds submit` with a
  source upload: the local network blocks Cloud Storage uploads and large layer pushes.) A dirty tree is refused.
- `verify.ps1` runs `verify/verify_live.py` (health, security headers, closed internal/AI routes, every category count,
  all 291 product pages, every signed image downloaded from the private bucket, unsigned access refused) and
  `verify/browser.mjs` (a fresh Chromium, desktop + mobile, store + ~5 real advisor turns) in Cloud Build, checks that
  both services run the current commit, and copies screenshots to `.local/verify/<time>/`.
- Secrets never appear on a command line or in logs: values go through a temporary file in `.local/deploy/` (git-ignored)
  and are deleted right after; Cloud Run reads them from Secret Manager (`--set-secrets`).
- Behind a TLS-inspecting network `config.ps1` points `gcloud` at `certs/local-ca-bundle.crt`. Images built in the
  cloud never contain the local CA; for local compose builds it is a build argument (`INCLUDE_LOCAL_CA`,
  `RUNTIME_LOCAL_CA`).

## Runtime configuration (set by `cloudbuild-deploy.yaml`)

| Service | Settings |
|---|---|
| shopping-api | `ASPNETCORE_ENVIRONMENT=Production`, `AiService__AuthMode=google` (+ `BaseUrl`/`Audience` = AI URL), `InternalAuth__Mode=google` (audience = API URL, caller = `shopping-ai`), `PublicApi__TrustForwardedHeaders=true`, `Images__Signer=gcs` (metadata credentials); secrets `ConnectionStrings__Shopping`, `PublicApi__OwnerCookieKey`. 1 vCPU / 512 MiB, 0–3 instances, 120 s timeout. |
| shopping-ai | `AI_PROVIDER=gemini`, `LLM_PROVIDER=anthropic`, `SERVICE_AUTH_MODE=google` (audience = AI URL, caller = `shopping-api`), `DOTNET_BASE_URL` = API URL; secrets `GEMINI_API_KEY1`, `ANTHROPIC_API_KEY`. 1 vCPU / 1 GiB, 0–2 instances. Models and embedding settings are the code defaults (same as the index: `gemini-embedding-2`, 768). |

`StartupGuards` refuses to start the API in Production with diagnostics, static tokens, startup migrations, the dev
seed, or developer image credentials. Both services scale to zero; the first request after idle takes a few seconds.

## Scaling, abuse limits and cost

- Cloud Run: API 0–3 instances (concurrency 40, 120 s timeout), AI 0–2 instances (concurrency 20). Both scale to zero,
  so idle costs nothing; the instance caps bound both the compute bill and the model spend under load.
- Rate limits (API, in memory per instance): 120 requests/min per client IP on `/api`; 10 advisor messages/min per
  conversation owner (per IP before the cookie exists); 10 new conversations/min per IP. The client IP is the rightmost
  `X-Forwarded-For` hop added by Google's front end, so it cannot be spoofed with a header.
- Recommended account-level caps (owner action): a monthly spend limit in the Anthropic console and a billing budget
  alert on the project.

Cloud Run scales to zero. The dominant cost is the Cloud SQL instance `shopping-db`, which was created before this
deployment as **Enterprise Plus, `db-perf-optimized-N-8` (8 vCPU), 100 GB**. The demo database is a few MB and the
load is a handful of testers: an Enterprise edition `db-custom-1-3840` (or smaller) is enough. Changing the tier is
an owner decision (it restarts the instance) and is not done by these scripts. Each advisor turn costs roughly one
cent in model calls.

## Rollback

Every deploy is a new Cloud Run revision. `deploy.ps1` creates the API revision **without traffic** (tag
`candidate`, URL `https://candidate---shopping-api-1026545748360.me-west1.run.app`) and smoke-checks it there. After
the checks pass, `./promote.ps1` moves 100% to it. To roll back: `./promote.ps1 -Revision <previous-revision>`
(or `gcloud run services update-traffic shopping-api --to-revisions=<previous-revision>=100 --region=me-west1 --async`;
on the filtered office network add `--async`, because the wait call is blocked).

### Release `release/elad-final` (sign-in, 2026-12-14)

| | Before | After |
| --- | --- | --- |
| Commit | `447688b` (tag `rollback/pre-elad-final-447688b`) | `release/elad-final` |
| API revision | `shopping-api-00008-mjt` | `shopping-api-00012-lob` (image of `7c30e14`, per-IP limit 300) |
| AI revision | `shopping-ai-00008-6p2` | `shopping-ai-00011-rbt` (same AI code) |
| DB schema | 4 migrations | + `20261214040902_UserAccountsAndConversationHistory` |

Steps that were run: `setup-auth.ps1` (secret `shopping-dp-key-certificate`, readable only by `shopping-api`), then
`migrate-database.ps1`, then `deploy.ps1`, then live checks on the candidate, then `promote.ps1`.

**Backup:** the free-trial Cloud SQL instance refuses managed backups, so `migrate-database.ps1` first takes a full
`pg_dump -Fc` inside Cloud Build. It pushes the dump as the private image
`shopping-containers/shopping-dbbackup:20261214-124428` (`/backup/shopping.dump`, `toc.txt`, `fingerprint.txt`), and
only then applies the migration. The catalog fingerprint (row counts and md5 of products, variants and images) was
identical before and after. All 67 Phase 5 conversations were kept.

**Rollback, including the schema:**
1. Traffic: `./promote.ps1 -Revision shopping-api-00008-mjt`. The old revision runs on the migrated schema. It was
   checked live after the migration (health and catalog 200; its conversation writes were not exercised): the columns it uses are unchanged, the new `user_id`/`title` columns are
   nullable, and its rows still satisfy `ck_conversations_one_owner`. The secret `shopping-owner-cookie-key` it reads
   is kept (only unbound from new revisions).
2. The schema does not need to be reverted for that. If it must be: run the EF `Down` of the migration (it drops only
   the new tables and user-owned conversations), or, as a last resort and only on the owner's decision, restore the
   dump: `pg_restore --clean --if-exists --no-owner -d shopping /backup/shopping.dump` from the backup image, through
   the Cloud SQL proxy as `shopping_owner`. This discards everything written after the backup.

### Stabilization release (2026-12-14, `fix/elad-final-stabilization`)

| | Before | After |
| --- | --- | --- |
| Commit | `894054d` (tag `rollback/pre-stabilization-894054d`) | image `2c1466d`; docs-only commits after it |
| API revision | `shopping-api-00012-lob` (digest `af1ee4a…`) | `shopping-api-00014-dof` (digest `ec45f57…`) |
| AI revision | `shopping-ai-00011-rbt` | `shopping-ai-00012-27m` (image `shopping-ai:2c1466d5abc9`) |
| DB schema | unchanged | unchanged (no migration, no data written except new test conversations) |

Fixes: findings 01 (a shown SKU no longer stands for the whole product in `get_products`) and 05 (an explicit sign-in
opens the store clean) — see [FINDINGS_STATUS.md](FINDINGS_STATUS.md). The AI service has no candidate step and went
live with the deploy; its change is backward compatible with the previous API. The candidate URL is blocked by the
office network filter, so the candidate was checked only by the in-build smoke step. The variant fix was then checked
live after promotion (the AI calls tools on the main URL). `verify.ps1` on `2c1466d`: **PASS**.

Rollback: `./promote.ps1 -Revision shopping-api-00012-lob`, and
`gcloud run services update-traffic shopping-ai --to-revisions=shopping-ai-00011-rbt=100 --region=me-west1 --async`.

Follow-up the same day (the submitted version, tag `submission-2026-12-14`): four advisor starting examples instead of
six, merged to `main` as `c846c8f` → `shopping-api-00016-zoz` / `shopping-ai-00013-r6z` (100%), `verify.ps1`: **PASS**.
Rollback: `./promote.ps1 -Revision shopping-api-00014-dof`.

Windows PowerShell 5.1: when running `deploy.ps1` / `verify.ps1`, never set `$OutputEncoding` to
`[Text.Encoding]::UTF8` (it writes a BOM in front of the access token piped to `docker login`, which then fails with
"docker login failed"). Use `New-Object System.Text.UTF8Encoding $false`, or leave it unset.
