# דוח הערכה — 20261213-231915-g5

- **תאריך הרצה:** 2026-12-13T23:19:15+00:00 → 2026-12-13T23:20:19+00:00
- **מערכת נבדקת:** commit `f085e2318f81020394a3fc1df022caa83bd9a6dc` (ענף `evaluation-suite`); קוד ייצור זהה ל-commit: לא — ai-service/app/api/routes.py, ai-service/app/chat/audit.py, ai-service/app/chat/draft.py, ai-service/app/chat/facts.py, ai-service/app/chat/grounding.py, ai-service/app/chat/orchestrator.py, ai-service/app/chat/projection.py, ai-service/app/chat/prompt.py, ai-service/app/chat/schemas.py, ai-service/app/clients/dotnet_client.py, ai-service/app/core/config.py, ai-service/app/core/google_identity.py, ai-service/app/core/security.py, ai-service/app/main.py, ai-service/app/providers/anthropic_provider.py, ai-service/app/providers/base.py, ai-service/app/providers/fake.py, ai-service/app/providers/gemini.py, backend/Shopping.Api/Authentication/InternalServiceAuthentication.cs, backend/Shopping.Api/Controllers/CatalogController.cs, backend/Shopping.Api/Controllers/ConversationsController.cs, backend/Shopping.Api/Middleware/ApiExceptionHandler.cs, backend/Shopping.Api/Program.cs, backend/Shopping.Api/PublicApi/OwnerCookie.cs, backend/Shopping.Api/PublicApi/PublicApiOptions.cs, backend/Shopping.Api/PublicApi/PublicRateLimiting.cs, backend/Shopping.Api/Shopping.Api.csproj, backend/Shopping.Api/StartupGuards.cs, backend/Shopping.Api/StorefrontHosting.cs, backend/Shopping.Api/appsettings.Development.json, backend/Shopping.Api/appsettings.json, backend/Shopping.Api/packages.lock.json, backend/Shopping.Application/Abstractions/IAiServiceClient.cs, backend/Shopping.Application/Catalog/Storefront/IStorefrontQueries.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontContracts.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontService.cs, backend/Shopping.Application/Common/Exceptions.cs, backend/Shopping.Application/Conversations/AiChatContracts.cs, backend/Shopping.Application/Conversations/ConversationContracts.cs, backend/Shopping.Application/Conversations/ConversationService.cs, backend/Shopping.Application/Conversations/IConversationStore.cs, backend/Shopping.Application/Conversations/ProductImages.cs, backend/Shopping.Application/Search/Structured/Eligibility.cs, backend/Shopping.Application/Search/Structured/GetProductsService.cs, backend/Shopping.Application/Search/Structured/IntentDelta.cs, backend/Shopping.Application/Search/Structured/IntentNormalizer.cs, backend/Shopping.Application/Search/Structured/SearchContracts.cs, backend/Shopping.Application/Search/Structured/SearchFields.cs, backend/Shopping.Application/Search/Structured/StructuredSearchService.cs, backend/Shopping.Domain/Conversations/Conversation.cs, backend/Shopping.Domain/Conversations/ConversationMessage.cs, backend/Shopping.Infrastructure/AiService/AiServiceClient.cs, backend/Shopping.Infrastructure/AiService/GoogleIdTokenHandler.cs, backend/Shopping.Infrastructure/DependencyInjection.cs, backend/Shopping.Infrastructure/Images/GcsImageUrlSigner.cs, backend/Shopping.Infrastructure/Images/GcsV4Signing.cs, backend/Shopping.Infrastructure/Images/GoogleAccessTokenSource.cs, backend/Shopping.Infrastructure/Images/ImageSigningOptions.cs, backend/Shopping.Infrastructure/Persistence/Configurations/ConversationConfigurations.cs, backend/Shopping.Infrastructure/Persistence/ConversationStore.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.Designer.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.cs, backend/Shopping.Infrastructure/Persistence/Migrations/ShoppingDbContextModelSnapshot.cs, backend/Shopping.Infrastructure/Persistence/ProductImageLookup.cs, backend/Shopping.Infrastructure/Persistence/ShoppingDbContext.cs, backend/Shopping.Infrastructure/Persistence/StorefrontQueries.cs, backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs
- **מערך ההערכה:** elad-dev@sha256:080353da40d65f8b (613 תרחישים)
- **קטלוג:** R2.2 (`13a4fedb11babcf1…`), בסיס נתונים מתכלה (Testcontainers)
- **ספק/מודל:** none — deterministic run: no LLM and no embedding calls
- **Suite:** `g5`; עומק אימות: `full`; בחירה: {"ids": null, "stages": ["G0", "G1", "G2", "G3", "G4", "G5"], "layers": ["structured-search"], "priorities": null}

## החלטה

**PASSED_FOR_EXECUTED_SCOPE**

Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence.

## כשלים קריטיים (מוצגים לפני כל ממוצע)

|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|
|---|---|---|---|---|
|STRUCTURED-060|structured-search|TEST_DEFECT|triage.json|expected HTTP 200: got HTTP 422 contradiction|

## סיכום סטטוסים

|סטטוס|מספר|
|---|---|
|PASS|61|
|FAIL|1|
|ERROR|0|
|SKIPPED|0|
|NOT_IMPLEMENTED|0|

|סיווג כשלים|מספר|
|---|---|
|TEST_DEFECT|1|

### לפי שכבה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|structured-search|61|1|0|0|0|

### לפי Gate

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|G2|61|1|0|0|0|

### לפי חומרה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|critical|61|1|0|0|0|

## מדדים (מונה/מכנה)

|מדד|תוצאה|
|---|---|
|exactSetMatch|61/61 (100.00%)|
|exactCounts|61/61 (100.00%)|
|setCasesAcceptedByContract|61/62 (98.39%)|
|invalidInputRejected|0/0 (N/A)|
|hardConstraintViolations|0|
|commercialFactErrors|0|
|productsPrecision(micro)|1843/1843 (100.00%)|
|productsRecall(micro)|1843/1843 (100.00%)|
|skusPrecision(micro)|10107/10107 (100.00%)|
|skusRecall(micro)|10107/10107 (100.00%)|

## זמני תגובה

היקף: server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM

- בקשות בסיס: n=62, p50=32.5 ms, p95=119.9 ms, max=401.0 ms
- בקשות מחיצה (שחזור סט מלא): n=554, p50=26.1 ms, p95=41.8 ms

## קריאות, טוקנים ועלות

- קריאות HTTP לכלים: 633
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

### STRUCTURED-060 — conflict

- שכבה/Gate/חומרה: structured-search / G2 / critical; סיווג: **TEST_DEFECT** (triage.json)
- צפוי: `{"productCount": 0, "skuCount": 0}`
- בפועל: `{"http": 422, "errorCode": "contradiction", "errorPath": "search.branches[0]", "errorDetail": "'color_family' cannot equal {\"kind\":\"code\",\"value\":\"black\"} and {\"kind\":\"code\",\"value\":\"white\"} at once."}`
- ✗ expected HTTP 200: got HTTP 422 contradiction
- נימוק הסיווג: The case puts color eq black AND color eq white in one branch and expects an empty set. Search spec v1.1 §7.2 requires: 'Known contradiction (… two different eq on the same scalar in AND …): return contradiction/clarify; do not convert to OR'. The system answers HTTP 422 code=contradiction path=search.branches[0], which is the specified behaviour. Proposed fix (needs owner approval, not applied): expected outcome = rejection with code contradiction; original case kept unchanged in the package.

## לא הורצו (ואינם נספרים כהצלחה)

|סטטוס|סיבה|מספר|
|---|---|---|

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
|STRUCTURED-001|PASS|full-set|179/1150|179/1150|401.0|
|STRUCTURED-002|PASS|full-set|26/167|26/167|62.2|
|STRUCTURED-003|PASS|full-set|23/143|23/143|35.6|
|STRUCTURED-004|PASS|full-set|12/79|12/79|30.7|
|STRUCTURED-005|PASS|full-set|14/90|14/90|33.4|
|STRUCTURED-006|PASS|full-set|46/291|46/291|45.0|
|STRUCTURED-007|PASS|full-set|17/111|17/111|31.8|
|STRUCTURED-008|PASS|full-set|13/77|13/77|28.9|
|STRUCTURED-009|PASS|full-set|7/42|7/42|28.4|
|STRUCTURED-010|PASS|full-set|9/61|9/61|26.2|
|STRUCTURED-011|PASS|full-set|16/107|16/107|31.3|
|STRUCTURED-012|PASS|full-set|25/163|25/163|32.5|
|STRUCTURED-013|PASS|full-set|8/51|8/51|30.8|
|STRUCTURED-014|PASS|full-set|12/80|12/80|34.9|
|STRUCTURED-015|PASS|full-set|8/51|8/51|29.3|
|STRUCTURED-016|PASS|full-set|13/83|13/83|30.6|
|STRUCTURED-017|PASS|full-set|4/27|4/27|25.0|
|STRUCTURED-018|PASS|full-set|27/215|27/215|40.7|
|STRUCTURED-019|PASS|full-set|15/123|15/123|33.2|
|STRUCTURED-020|PASS|full-set|7/57|7/57|38.5|
|STRUCTURED-021|PASS|full-set|5/35|5/35|38.8|
|STRUCTURED-022|PASS|full-set|8/62|8/62|31.0|
|STRUCTURED-023|PASS|full-set|4/29|4/29|28.7|
|STRUCTURED-024|PASS|full-set|4/33|4/33|29.7|
|STRUCTURED-025|PASS|full-set|9/66|9/66|29.0|
|STRUCTURED-026|PASS|full-set|4/30|4/30|25.3|
|STRUCTURED-027|PASS|full-set|12/87|12/87|36.6|
|STRUCTURED-028|PASS|full-set|4/28|4/28|25.6|
|STRUCTURED-029|PASS|full-set|4/33|4/33|28.8|
|STRUCTURED-030|PASS|full-set|4/26|4/26|28.3|
|STRUCTURED-031|PASS|full-set|26/58|26/58|30.6|
|STRUCTURED-032|PASS|full-set|8/18|8/18|32.1|
|STRUCTURED-033|PASS|full-set|5/7|5/7|36.5|
|STRUCTURED-034|PASS|full-set|4/11|4/11|36.7|
|STRUCTURED-035|PASS|full-set|5/13|5/13|32.9|
|STRUCTURED-036|PASS|full-set|4/10|4/10|30.4|
|STRUCTURED-037|PASS|full-set|7/15|7/15|32.6|
|STRUCTURED-038|PASS|full-set|18/56|18/56|39.2|
|STRUCTURED-039|PASS|full-set|3/10|3/10|31.2|
|STRUCTURED-040|PASS|full-set|3/6|3/6|31.3|
|STRUCTURED-041|PASS|full-set|4/23|4/23|30.8|
|STRUCTURED-042|PASS|full-set|4/9|4/9|33.2|
|STRUCTURED-043|PASS|full-set|1/1|1/1|27.4|
|STRUCTURED-044|PASS|full-set|3/7|3/7|29.3|
|STRUCTURED-045|PASS|full-set|50/279|50/279|70.9|
|STRUCTURED-046|PASS|full-set|16/109|16/109|55.5|
|STRUCTURED-047|PASS|full-set|13/81|13/81|42.2|
|STRUCTURED-048|PASS|full-set|12/61|12/61|54.4|
|STRUCTURED-049|PASS|full-set|0/0|0/0|25.6|
|STRUCTURED-050|PASS|full-set|18/33|18/33|34.3|
|STRUCTURED-051|PASS|full-set|1/2|1/2|32.6|
|STRUCTURED-052|PASS|full-set|77/155|77/155|44.0|
|STRUCTURED-053|PASS|full-set|1/3|1/3|34.8|
|STRUCTURED-054|PASS|full-set|281/1654|281/1654|166.1|
|STRUCTURED-055|PASS|full-set|244/1566|244/1566|119.9|
|STRUCTURED-056|PASS|full-set|122/334|122/334|48.0|
|STRUCTURED-057|PASS|full-set|281/1574|281/1574|155.0|
|STRUCTURED-058|PASS|full-set|0/0|0/0|24.3|
|STRUCTURED-059|PASS|full-set|1/7|1/7|22.3|
|STRUCTURED-060|FAIL||0/0|HTTP 422 contradiction|36.3|
|STRUCTURED-061|PASS|full-set|66/350|66/350|55.3|
|STRUCTURED-062|PASS|full-set|26/58|26/58|26.3|

</details>
