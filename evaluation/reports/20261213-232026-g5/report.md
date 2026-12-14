# דוח הערכה — 20261213-232026-g5

- **תאריך הרצה:** 2026-12-13T23:20:26+00:00 → 2026-12-13T23:21:27+00:00
- **מערכת נבדקת:** commit `772a4844b2248f8f142c4004d7fc761fcd3fffbe` (ענף `evaluation-suite`); קוד ייצור זהה ל-commit: לא — ai-service/app/api/routes.py, ai-service/app/chat/audit.py, ai-service/app/chat/draft.py, ai-service/app/chat/facts.py, ai-service/app/chat/grounding.py, ai-service/app/chat/orchestrator.py, ai-service/app/chat/projection.py, ai-service/app/chat/prompt.py, ai-service/app/chat/schemas.py, ai-service/app/clients/dotnet_client.py, ai-service/app/core/config.py, ai-service/app/core/google_identity.py, ai-service/app/core/security.py, ai-service/app/main.py, ai-service/app/providers/anthropic_provider.py, ai-service/app/providers/base.py, ai-service/app/providers/fake.py, ai-service/app/providers/gemini.py, backend/Shopping.Api/Authentication/InternalServiceAuthentication.cs, backend/Shopping.Api/Controllers/CatalogController.cs, backend/Shopping.Api/Controllers/ConversationsController.cs, backend/Shopping.Api/Middleware/ApiExceptionHandler.cs, backend/Shopping.Api/Program.cs, backend/Shopping.Api/PublicApi/OwnerCookie.cs, backend/Shopping.Api/PublicApi/PublicApiOptions.cs, backend/Shopping.Api/PublicApi/PublicRateLimiting.cs, backend/Shopping.Api/Shopping.Api.csproj, backend/Shopping.Api/StartupGuards.cs, backend/Shopping.Api/StorefrontHosting.cs, backend/Shopping.Api/appsettings.Development.json, backend/Shopping.Api/appsettings.json, backend/Shopping.Api/packages.lock.json, backend/Shopping.Application/Abstractions/IAiServiceClient.cs, backend/Shopping.Application/Catalog/Storefront/IStorefrontQueries.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontContracts.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontService.cs, backend/Shopping.Application/Common/Exceptions.cs, backend/Shopping.Application/Conversations/AiChatContracts.cs, backend/Shopping.Application/Conversations/ConversationContracts.cs, backend/Shopping.Application/Conversations/ConversationService.cs, backend/Shopping.Application/Conversations/IConversationStore.cs, backend/Shopping.Application/Conversations/ProductImages.cs, backend/Shopping.Application/Search/Structured/Eligibility.cs, backend/Shopping.Application/Search/Structured/GetProductsService.cs, backend/Shopping.Application/Search/Structured/IntentDelta.cs, backend/Shopping.Application/Search/Structured/IntentNormalizer.cs, backend/Shopping.Application/Search/Structured/SearchContracts.cs, backend/Shopping.Application/Search/Structured/SearchFields.cs, backend/Shopping.Application/Search/Structured/StructuredSearchService.cs, backend/Shopping.Domain/Conversations/Conversation.cs, backend/Shopping.Domain/Conversations/ConversationMessage.cs, backend/Shopping.Infrastructure/AiService/AiServiceClient.cs, backend/Shopping.Infrastructure/AiService/GoogleIdTokenHandler.cs, backend/Shopping.Infrastructure/DependencyInjection.cs, backend/Shopping.Infrastructure/Images/GcsImageUrlSigner.cs, backend/Shopping.Infrastructure/Images/GcsV4Signing.cs, backend/Shopping.Infrastructure/Images/GoogleAccessTokenSource.cs, backend/Shopping.Infrastructure/Images/ImageSigningOptions.cs, backend/Shopping.Infrastructure/Persistence/Configurations/ConversationConfigurations.cs, backend/Shopping.Infrastructure/Persistence/ConversationStore.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.Designer.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.cs, backend/Shopping.Infrastructure/Persistence/Migrations/ShoppingDbContextModelSnapshot.cs, backend/Shopping.Infrastructure/Persistence/ProductImageLookup.cs, backend/Shopping.Infrastructure/Persistence/ShoppingDbContext.cs, backend/Shopping.Infrastructure/Persistence/StorefrontQueries.cs, backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs
- **מערך ההערכה:** elad-dev@sha256:080353da40d65f8b (613 תרחישים)
- **קטלוג:** R2.2 (`13a4fedb11babcf1…`), בסיס נתונים מתכלה (Testcontainers)
- **ספק/מודל:** none — deterministic run: no LLM and no embedding calls
- **Suite:** `g5`; עומק אימות: `full`; בחירה: {"ids": null, "stages": ["G0", "G1", "G2", "G3", "G4", "G5"], "layers": ["conversation", "grounding", "semantic-hybrid"], "priorities": null}

## החלטה

**BLOCKED** — מחלקות חוסמות: UNTRIAGED

Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence.

## כשלים קריטיים (מוצגים לפני כל ממוצע)

|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|
|---|---|---|---|---|
|CONVERSATION-001|conversation|UNTRIAGED|automatic rule||
|CONVERSATION-005|conversation|UNTRIAGED|automatic rule||
|CONVERSATION-006|conversation|UNTRIAGED|automatic rule||
|CONVERSATION-020|conversation|UNTRIAGED|automatic rule||

## סיכום סטטוסים

|סטטוס|מספר|
|---|---|
|PASS|38|
|FAIL|4|
|ERROR|0|
|SKIPPED|31|
|NOT_IMPLEMENTED|0|

|סיווג כשלים|מספר|
|---|---|
|UNTRIAGED|4|

### לפי שכבה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|conversation|20|4|0|2|0|
|grounding|9|0|0|21|0|
|semantic-hybrid|9|0|0|8|0|

### לפי Gate

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|G3|9|0|0|8|0|
|G5|29|4|0|23|0|

### לפי חומרה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|critical|29|4|0|23|0|
|major|9|0|0|8|0|

## מדדים (מונה/מכנה)

|מדד|תוצאה|
|---|---|
|exactSetMatch|0/0 (N/A)|
|exactCounts|0/0 (N/A)|
|setCasesAcceptedByContract|0/0 (N/A)|
|invalidInputRejected|0/0 (N/A)|
|hardConstraintViolations|0|
|commercialFactErrors|0|
|productsPrecision(micro)|0/0 (N/A)|
|productsRecall(micro)|0/0 (N/A)|
|skusPrecision(micro)|0/0 (N/A)|
|skusRecall(micro)|0/0 (N/A)|

## זמני תגובה

היקף: server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM

- בקשות בסיס: n=9, p50=28.2 ms, p95=71.3 ms, max=71.3 ms
- בקשות מחיצה (שחזור סט מלא): n=478, p50=22.6 ms, p95=32.6 ms

## קריאות, טוקנים ועלות

- קריאות HTTP לכלים: 602
- קריאות מודל: 0, טוקנים: 0, עלות בפועל: 0 (no paid calls)

## בדיקות תקינות החבילה והנתונים

|סטטוס|בדיקה|פרט|
|---|---|---|
|PASS|package files match package-manifest.json|20 files, source sha256 080353da40d65f8ba4c1d99b19eb4f94de636f85558dd8788e31be7774eede3a|
|PASS|case, schema, id and truth-set counts|613 cases {'attribute': 344, 'conversation': 26, 'grounding': 30, 'intent-tool': 46, 'performance': 12, 'resilience-security': 25, 'semantic-hybrid': 17, 'smoke': 34, 'structured-search': 62, 'ui-acce|
|PASS|reference oracle is standalone (stdlib only, no application imports, no eval/exec)|imports=['decimal', 'hashlib', 'json', 'pathlib', 'sys'] risky_calls=[]|
|PASS|package verify.py|PASS 613 cases 401 snapshot checks (exit 0)|
|PASS|package reference-oracle.py|Verified 401 sets; 1716 eligible rows (exit 0)|
|PASS|R2.2 products file matches its MANIFEST|catalog-products-r2.2.json sha256 13a4fedb11babcf1db76cbf364232a3f0196fa97b625f77a64b40a2822a4279e|
|PASS|package catalog.json == R2.2 byte-for-byte (after LF->CRLF)|package sha256 ea2d4b4a977266ac67d780ab782484408a89eb68ef3d8bb0040087ff5ec11672 / R2.2-as-CRLF sha256 ea2d4b4a977266ac67d780ab782484408a89eb68ef3d8bb0040087ff5ec11672 / registry.json declares ea2d4b4a|
|PASS|package catalog.json == R2.2 as parsed JSON|content equality of the parsed documents|
|PASS|package registry.json == real Registry contract 2.1 (tree, colour families, attribute types)|53 categories, 40 colours, 39 attribute types; inactive in the real Registry: ['archive']|
|PASS|independent cross-check of all truth sets (real R2.2 file + real Registry, separate code)|1716 eligible SKU rows; differing sets: none|

## צפוי מול בפועל — כל הכשלים

### CONVERSATION-001 — תיקים ← בעצם כחול

- שכבה/Gate/חומרה: conversation / G5 / critical; סיווג: **UNTRIAGED** (automatic rule)
- צפוי: `null`
- בפועל: `null`

### CONVERSATION-005 — נעלי ריצה ← הלבן חובה

- שכבה/Gate/חומרה: conversation / G5 / critical; סיווג: **UNTRIAGED** (automatic rule)
- צפוי: `null`
- בפועל: `null`

### CONVERSATION-006 — תיק שחור ← משהו זול יותר מהראשון

- שכבה/Gate/חומרה: conversation / G5 / critical; סיווג: **UNTRIAGED** (automatic rule)
- צפוי: `null`
- בפועל: `null`

### CONVERSATION-020 — מעילים ← אפשר שחור או כחול

- שכבה/Gate/חומרה: conversation / G5 / critical; סיווג: **UNTRIAGED** (automatic rule)
- צפוי: `null`
- בפועל: `null`

## לא הורצו (ואינם נספרים כהצלחה)

|סטטוס|סיבה|מספר|
|---|---|---|
|SKIPPED|turns [2] not executable (unresolved package template); the other turns passed|1|
|SKIPPED|turns [2, 3] not executable (unresolved package template); the other turns passed|1|
|SKIPPED|conversation/grounding: covered by the refine-chain and grounding runners or the live-run plan|20|
|SKIPPED|material claim: finalize rechecks items, prices, stock and typed comparisons only; an attribute claim in prose is checked only by the LLM critic (live-run plan). Finalize output recorded.|1|
|SKIPPED|semantic ranking needs a query embedding (Gemini call); eligible pools are checked by the semantic-pool runner|8|

## מגבלות ידועות

- Suite 'deterministic' executes G1/G2 only. Suite 'g5' adds, without any LLM or embedding call: conversation refine mechanics (ideal tool calls translated from the package's expected state), finalize under data change (catalog mutation + restore + control), the hard-filter pool of semantic cases, and contract/security probes. G0 intent, semantic ranking, LLM tool choice and natural-answer quality need a live (paid) run and are reported as SKIPPED; G6 is NOT_IMPLEMENTED.
- The system is driven at the tool contract (POST /internal/tools/*) with the package query fed directly; natural-language messages (end-to-end) are not used in this run.
- Conversation turns written as unresolved package templates are SKIPPED, and a conversation with any skipped turn is SKIPPED as a whole (never PASS).
- Latency is measured in-process (TestServer + PostgreSQL in a container) on a developer machine: not production latency.
- Complete sets beyond the tool limits (24 products, 6 SKUs per product) are reconstructed with catalog-derived partition requests; partitions are verified to add up to the system's own pre-limit counts.
- The package truth sets were computed by the external oracle and re-derived by an independent cross-check; the semantic relevance labels (G3) are first-pass judgments, not double-blind reviewed.
- Ambiguous natural-language intents (e.g. 'white sneakers' vs 'white women's sneakers') are a G0/G4 concern and are not decided by this run; G2 cases state their constraints explicitly.

<details><summary>כל התרחישים שהורצו</summary>

|מזהה|סטטוס|אימות|צפוי|בפועל|ms|
|---|---|---|---|---|---|
|CONVERSATION-001|FAIL||reject|||
|CONVERSATION-002|PASS||reject|||
|CONVERSATION-003|PASS||reject|||
|CONVERSATION-004|PASS||reject|||
|CONVERSATION-005|FAIL||reject|||
|CONVERSATION-006|FAIL||reject|||
|CONVERSATION-007|PASS||reject|||
|CONVERSATION-008|PASS||reject|||
|CONVERSATION-009|PASS||reject|||
|CONVERSATION-010|PASS||reject|||
|CONVERSATION-011|PASS||reject|||
|CONVERSATION-013|PASS||reject|||
|CONVERSATION-014|PASS||reject|||
|CONVERSATION-015|PASS||reject|||
|CONVERSATION-016|PASS||reject|||
|CONVERSATION-017|PASS||reject|||
|CONVERSATION-018|PASS||reject|||
|CONVERSATION-019|PASS||reject|||
|CONVERSATION-020|FAIL||reject|||
|CONVERSATION-021|PASS||reject|||
|CONVERSATION-022|PASS||reject|||
|CONVERSATION-023|PASS||reject|||
|CONVERSATION-024|PASS||reject|||
|CONVERSATION-025|PASS||reject|||
|GROUNDING-021|PASS||reject|HTTP 200 ||
|GROUNDING-022|PASS||reject|HTTP 200 ||
|GROUNDING-023|PASS||reject|HTTP 200 ||
|GROUNDING-024|PASS||reject|HTTP 200 ||
|GROUNDING-025|PASS||reject|HTTP 200 ||
|GROUNDING-026|PASS||reject|HTTP 200 ||
|GROUNDING-027|PASS||reject|HTTP 200 ||
|GROUNDING-029|PASS||reject|HTTP 200 ||
|GROUNDING-030|PASS||reject|HTTP 200 ||
|SEMANTIC-009|PASS|full-set|7/15|7/15|19.8|
|SEMANTIC-010|PASS|full-set|7/15|7/15|18.2|
|SEMANTIC-011|PASS|full-set|26/58|26/58|28.2|
|SEMANTIC-012|PASS|full-set|26/58|26/58|27.0|
|SEMANTIC-013|PASS|full-set|59/452|59/452|60.4|
|SEMANTIC-014|PASS|full-set|59/452|59/452|71.3|
|SEMANTIC-015|PASS|full-set|26/58|26/58|23.2|
|SEMANTIC-016|PASS|full-set|26/58|26/58|28.2|
|SEMANTIC-017|PASS|full-set|26/58|26/58|34.4|

</details>
