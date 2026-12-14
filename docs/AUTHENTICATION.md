# Authentication and conversation history

Branch `phase-6-auth-conversation-history`. Sign-in is mandatory: there is no guest mode, no self-registration, no
password reset, no external login, no roles and no admin. Two public demo accounts exist for visitors. Every user sees
and manages only their own conversations.

The search engine, embeddings, prompts, tools, verification, ranking, prices and the Python orchestration are unchanged.
Python never sees users: it still receives only the conversation state from .NET over the internal service channel.

## 1. Architecture

```
Browser (Angular)                             .NET API                                    PostgreSQL
  /login ── POST /api/auth/login ─────────►  Identity (PBKDF2) + lockout ──────────────► users
           (X-XSRF-TOKEN header)              new auth_sessions row (forma_sid claim) ──► auth_sessions
  ◄── Set-Cookie __Host-forma_session (HttpOnly, Secure, SameSite=Strict, Path=/)
  every /api call ── cookie ─────────────►   cookie handler ── OnValidatePrincipal:
                                              SecurityStamp + auth_sessions row active? ─► auth_sessions
                                              FallbackPolicy: authenticated user required
                                              conversation queries filtered by user_id ──► conversations
                                              Data Protection key ring (cookie encryption) ► data_protection_keys
```

- Library: ASP.NET Core Identity (`IdentityUserContext<AppUser, Guid>`, no roles), `AddIdentityCore` +
  `AddSignInManager` + Identity application cookie. No hand-made hashing, crypto or tokens.
- Code: `backend/Shopping.Api/Authentication/` (registration, CSRF filter), `Controllers/AuthController.cs`,
  `Shopping.Infrastructure/Identity/` (user, session store, demo seeding), `Persistence/Configurations/IdentityConfigurations.cs`.
- Frontend: `frontend/src/app/core/auth/` (state, guards, interceptor), `login/`, `advisor/history-*.ts`.

## 2. Passwords

- Identity `PasswordHasher` v3: PBKDF2-HMAC-SHA512, 128-bit random salt per password, **210,000 iterations**
  (`PasswordHasherOptions.IterationCount`). A test checks the hash header (format v3, PRF, iteration count, salt size).
- Emails are normalized by Identity (`NormalizedEmail`, `NormalizedUserName`) and unique (`ux_users_normalized_email`).
- No hash, stamp, lockout field or Identity object is ever returned. The API returns only the email (`CurrentUserDto`).
- Passwords are never logged. A test signs in with a marker password and scans every log line for it. Successful and
  failed sign-ins log the user id or the error code only.

## 3. Sessions and cookies

| Cookie | Content | Flags |
|---|---|---|
| `__Host-forma_session` | encrypted auth ticket (user id, security stamp, `forma_sid`) | HttpOnly, Secure, SameSite=Strict, Path=/, no Domain |
| `__Host-forma_af` | anti-forgery cookie token | HttpOnly, Secure, SameSite=Strict, Path=/ |
| `XSRF-TOKEN` | anti-forgery request token (Angular copies it into `X-XSRF-TOKEN`) | readable by JS by design, Secure, SameSite=Strict |

Locally, with `PublicApi:SecureCookie=false` (HTTP), the names are `forma_session` / `forma_af`. `StartupGuards`
refuses to start outside Development unless `SecureCookie=true`.

- **Expiry:** sliding idle timeout of 12 hours. The absolute lifetime of one sign-in is 7 days, enforced by the
  server-side session record.
- **Server-side revocation:** every sign-in creates a row in `auth_sessions`. Its id is the `forma_sid` claim inside
  the cookie, and the row is checked on every request (`OnValidatePrincipal`, after the security-stamp check). Logout
  deletes the row, so a copied or replayed old cookie is rejected (tested). Expired rows are swept on each new sign-in.
- **Session fixation:** sign-in always revokes the current session, creates a new session id and issues a new cookie.
  Re-login therefore never reuses the old session (tested). `ITicketStore` was not used, because its `RenewAsync`
  would keep the old key across a re-login.
- **Multiple sessions** of the same account (two browsers, or many visitors on a shared demo account) are independent.
  Logging out of one does not end the others (tested).
- **Browser storage:** no token or password is ever kept in localStorage or sessionStorage. The only value stored is the
  id of the user's last conversation, under the key `forma.conversationId:<email>`. It grants nothing, because the
  server checks the owner, and it is removed on logout and on a user switch.

## 4. Data Protection key ring

Cookies and anti-forgery tokens are encrypted with ASP.NET Core Data Protection.

- `SetApplicationName("forma-shopping")`. Keys are persisted in PostgreSQL (`data_protection_keys`) through
  `PersistKeysToDbContext`, so every Cloud Run instance and every restart uses the same ring (tested with two
  application instances on one database, and across a restart).
- **At rest:** outside Development the keys are encrypted with an X.509 certificate (`ProtectKeysWithCertificate`).
  The certificate is configuration `DataProtection:KeyCertificate`: a base64 PFX taken from Secret Manager. It is
  never in Git or in the image. Startup refuses to run outside Development without it. A test checks that the stored
  key XML is encrypted (`EncryptedXml`) and unreadable without the certificate.
- **Separation:** production and development use different databases, and therefore different key rings, and
  production alone has the certificate.

## 5. Protection against attacks

| Threat | Protection |
|---|---|
| Brute force | login rate limit per client IP (`PublicApi:RateLimits:LoginsPerMinute`, default 10/min) + Identity lockout: 10 failures → **1 minute**. A short lockout is deliberate, so nobody can lock the shared demo accounts for long. |
| User enumeration | one answer for an unknown email, a wrong password and a locked account: 401 `invalid_credentials`, "פרטי ההתחברות אינם נכונים.". For an unknown email the server still verifies against a dummy hash, so timing does not reveal it. |
| CSRF | Antiforgery (`[ValidateCsrf]`) on login, logout, create, send, delete and delete-all. The token is bound to the user and renewed on login/logout. On top of that, SameSite=Strict. A missing or foreign token → 400 `csrf_failed`. |
| IDOR / BOLA | every conversation query filters by `user_id` from the session. The client never sends a user id. A foreign or missing conversation → the same 404 body (tested byte for byte). |
| XSS | Angular escapes all text (no `innerHTML` with user or model text). The session cookie is HttpOnly. |
| SQL injection | EF Core parameterized queries only. Keyset paging uses `EF.Functions.LessThan` on value tuples, with no raw SQL. |
| Header spoofing for rate limits | the client IP comes from `X-Forwarded-For` only when `PublicApi:TrustForwardedHeaders=true` (Cloud Run front end). Limits are keyed by IP, not by account or session, so switching accounts or cookies does not reset them (tested). |

**Rate limits are per instance.** The API runs on up to 3 Cloud Run instances (`--max-instances=3`), and each
instance counts on its own, so the effective ceiling can be up to 3× the configured value. The lockout counter is in
the database, so it is global.

## 6. Authorization

- `FallbackPolicy` = authenticated user. Every endpoint without an explicit exception requires a session. This
  includes `/api/catalog/*` (categories, products, variants, image URLs) and all `/api/conversations*` operations.
- Anonymous by design: `POST /api/auth/login`, `GET /api/auth/me`, `GET /api/auth/demo-accounts`,
  `POST /api/auth/logout`, `/health/*`, the app shell and static files (the Angular store), and OpenAPI in
  Development.
- Unknown `/api/*` and static paths return 404 before authentication (`UseUnmatchedNotFound`), so a missing file
  is not reported as 401.
- API failures are JSON ProblemDetails, never HTML or redirects: 401 `not_authenticated`, 403 `forbidden`.
- `/internal/*` (the AI service's tools) keeps its separate service authentication (Google ID token / static token in
  development). A user cookie grants nothing there (tested).
- The Phase 5 anonymous owner cookie (`elad_owner`) is gone. A forged or old one grants nothing (tested).
- Product image URLs are V4 signed GCS URLs, returned only to signed-in users. A URL itself works without the
  session until it expires (`Images:UrlLifetimeMinutes`, 60). That is how signed URLs work, and they are refreshed
  when a conversation is reopened.

## 7. Data model and migration

Migration `20261214040902_UserAccountsAndConversationHistory` (non-destructive):

- New tables: `users`, `user_claims`, `user_logins`, `user_tokens` (Identity, no roles), `auth_sessions`,
  `data_protection_keys`.
- `conversations`:
  - new nullable `user_id` (FK → `users`, `ON DELETE CASCADE`) and `title` (max 80);
  - `owner_id` (the Phase 5 cookie owner) becomes nullable;
  - check `ck_conversations_one_owner`: exactly one of `user_id` / `owner_id` is set;
  - index `(user_id, updated_at DESC, id DESC)` for the history list.
- No catalog, image, price, stock or embedding table is touched. A migration test upgrades a Phase 5 database
  holding catalog data and legacy conversations, and checks that the catalog fingerprint is identical and the legacy
  rows still exist.
- `Down` deletes only user-owned conversations, which cannot exist before this migration, and then reverts.

**Legacy conversations** (Phase 5, `owner_id` set, `user_id` NULL) are kept unchanged and are not reachable by any
user. They are never assigned to an account automatically, and they are not deleted by "delete all" (tested).
Removing them is a separate, explicit operator decision.

## 8. API contract

All personal responses carry `Cache-Control: no-store`.

| Method and path | Auth | CSRF | Success | Errors |
|---|---|---|---|---|
| `GET /api/auth/me` | anonymous | – | `{authenticated, user: {email} \| null}` and a fresh `XSRF-TOKEN` | – |
| `GET /api/auth/demo-accounts` | anonymous | – | `[{label, email, password}]` (empty when disabled) | – |
| `POST /api/auth/login` `{email, password}` | anonymous | yes | 200 session | 400 `invalid_login_request`, 401 `invalid_credentials`, 429 |
| `POST /api/auth/logout` | – | yes | 204 | – |
| `GET /api/conversations?cursor=&limit=` | user | – | `{items: [{id, title, createdAt, updatedAt, messageCount}], nextCursor}` newest activity first; limit 1–50, default 20 | 400 `invalid_limit` / `invalid_cursor` |
| `POST /api/conversations` | user | yes | 201 conversation | 429 |
| `GET /api/conversations/{id}` | user | – | conversation (messages, recommendations, fresh signed image URLs, `title`) | 404 |
| `POST /api/conversations/{id}/messages` | user | yes | turn (unchanged contract) | 404, 409, 429, … |
| `DELETE /api/conversations/{id}` | user | yes | 204 | 404 (missing or foreign, the same body) |
| `DELETE /api/conversations` | user | yes | `{deleted: n}` (only this user's) | – |

- **Title:** set by the server from the first user message of the first completed turn. Whitespace is collapsed and the
  text is cut to 80 characters at a word boundary with "…". It is deterministic, and no model is involved.
- **Paging:** keyset on `(updated_at, id)`. The cursor is opaque base64url. There are no N+1 queries: one query per
  page, with message counts computed in SQL.
- **Delete during a running turn:** the delete wins. A turn that finishes after the delete finds no conversation and
  returns 404; it never re-creates it (tested for delete-one and delete-all).

## 9. Demo accounts

| Email | Password |
|---|---|
| `demo1@forma.example` | `FormaDemo1!` |
| `demo2@forma.example` | `FormaDemo2!` |

- The credentials are public on purpose. The sign-in screen shows them with a "מילוי" (fill) button that only types
  them into the form, plus the notice "חשבונות ההדגמה משותפים למבקרים. אין להזין מידע אישי או רגיש.".
- Seeding (`DemoAccountSeeder`) runs at startup only when `DemoAccounts:Enabled=true` (true in
  `appsettings.Development.json`, false by default). It goes through `UserManager`, is insert-only and idempotent,
  never resets a password, never duplicates an account and never deletes conversations (tested).
- **Known limitations of shared accounts:** every visitor of `demo1` sees and can delete the same history. Anyone can
  trigger the 1-minute lockout with 10 wrong passwords. Visitors must not enter personal information, which is why the
  notice is shown.

## 10. Angular

- The session is checked (`GET /api/auth/me`) in an app initializer before the first render, so the store never
  flashes before the sign-in screen.
- Guards: `requireSignedIn` for the store (redirects to `/login?next=<path>`), `requireSignedOut` for `/login`. `next`
  accepts only in-app paths (`safeNext`).
- Interceptor:
  - a 401 from any non-auth API call ends the session locally, with the notice "החיבור הסתיים. יש להתחבר שוב.";
  - a 400 `csrf_failed` renews the token and retries the request once.
- Logout clears every user-scoped store at once (conversation, history, category cache) through the `SESSION_SCOPED`
  providers, then calls the server. Stale answers are dropped by an epoch counter or cancelled.
- Multiple tabs: a `BroadcastChannel('forma-auth')` makes the other tabs re-check the session after a sign-in or
  sign-out. A tab that finds another user, or none, resets everything.
- "השיחות שלי" is a view inside the advisor panel (no third panel). It offers a new conversation, a list with the
  active one marked, open, delete (confirmation "האם למחוק את השיחה? לא ניתן לשחזר אותה לאחר המחיקה."), "מחיקת כל
  השיחות שלי" (confirmation "פעולה זו תמחק את כל השיחות בחשבון הנוכחי. לא ניתן לבטל אותה." with a cancel button),
  paging, and empty, loading and error states.

## 11. Tests

- .NET integration tests (real PostgreSQL + pgvector via Testcontainers, no LLM calls):
  - `AuthApiTests`: cookies, CSRF on every mutation, revocation, fixation, expiry, lockout, rate limit, hashing,
    seeding, key ring, logs;
  - `ConversationApiTests`: ownership, history, paging, delete, legacy, races;
  - `Catalog/AuthMigrationTests`: Phase 5 → latest;
  - updated schema, storefront, skeleton and deployment-safety tests.
- Angular unit tests (`core/auth/auth.spec.ts`, `login/login-page.spec.ts`, `advisor/history-view.spec.ts`, and
  additions to `conversation.store.spec.ts`): guards, login, demo fill, validation, logout, 401, CSRF retry, user
  switch, history open, delete and delete-all, and stale answers.

## 12. Deploying (done 2026-12-14, see docs/DEPLOYMENT.md, release `release/elad-final`)

Deployed with these steps, plus one fix found on the candidate: behind Cloud Run the app must trust
`X-Forwarded-Proto` (TLS ends at Google's front end; the Secure anti-forgery cookie refuses plain HTTP).
The original plan follows.

The public Cloud Run service was **not** changed, and no migration was run on Cloud SQL. Before deploying this branch:

1. Create a certificate for the key ring (self-signed is fine, used only for key encryption) and store its PFX
   base64 in Secret Manager, e.g. `shopping-dp-key-certificate`. Grant `shopping-api` access to it.
2. In `deploy/gcp/cloudbuild-deploy.yaml` (API service):
   - add `DataProtection__KeyCertificate=shopping-dp-key-certificate:latest` to `--set-secrets`;
   - remove `PublicApi__OwnerCookieKey=shopping-owner-cookie-key:latest`, which is no longer read;
   - add `DemoAccounts__Enabled=true` to `--set-env-vars`.
3. Apply the migration through the existing owner/seed step (`deploy/gcp/seed-database.ps1`, never at startup). It
   is non-destructive and keeps the Phase 5 conversations as unreachable legacy rows.
4. The first start of the API seeds the two demo accounts. Then verify: anonymous `/api/catalog/categories` → 401,
   sign-in with a demo account → 200, history, logout.

Without step 1 the API refuses to start in Production (`StartupGuards`), so a partial deploy cannot run with an
unprotected key ring.
