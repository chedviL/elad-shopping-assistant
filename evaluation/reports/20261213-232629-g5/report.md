# דוח הערכה — 20261213-232629-g5

- **תאריך הרצה:** 2026-12-13T23:26:29+00:00 → 2026-12-13T23:27:22+00:00
- **מערכת נבדקת:** commit `772a4844b2248f8f142c4004d7fc761fcd3fffbe` (ענף `evaluation-suite`); קוד ייצור זהה ל-commit: לא — ai-service/app/api/routes.py, ai-service/app/chat/audit.py, ai-service/app/chat/draft.py, ai-service/app/chat/facts.py, ai-service/app/chat/grounding.py, ai-service/app/chat/orchestrator.py, ai-service/app/chat/projection.py, ai-service/app/chat/prompt.py, ai-service/app/chat/schemas.py, ai-service/app/clients/dotnet_client.py, ai-service/app/core/config.py, ai-service/app/core/google_identity.py, ai-service/app/core/security.py, ai-service/app/main.py, ai-service/app/providers/anthropic_provider.py, ai-service/app/providers/base.py, ai-service/app/providers/fake.py, ai-service/app/providers/gemini.py, backend/Shopping.Api/Authentication/InternalServiceAuthentication.cs, backend/Shopping.Api/Controllers/CatalogController.cs, backend/Shopping.Api/Controllers/ConversationsController.cs, backend/Shopping.Api/Middleware/ApiExceptionHandler.cs, backend/Shopping.Api/Program.cs, backend/Shopping.Api/PublicApi/OwnerCookie.cs, backend/Shopping.Api/PublicApi/PublicApiOptions.cs, backend/Shopping.Api/PublicApi/PublicRateLimiting.cs, backend/Shopping.Api/Shopping.Api.csproj, backend/Shopping.Api/StartupGuards.cs, backend/Shopping.Api/StorefrontHosting.cs, backend/Shopping.Api/appsettings.Development.json, backend/Shopping.Api/appsettings.json, backend/Shopping.Api/packages.lock.json, backend/Shopping.Application/Abstractions/IAiServiceClient.cs, backend/Shopping.Application/Catalog/Storefront/IStorefrontQueries.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontContracts.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontService.cs, backend/Shopping.Application/Common/Exceptions.cs, backend/Shopping.Application/Conversations/AiChatContracts.cs, backend/Shopping.Application/Conversations/ConversationContracts.cs, backend/Shopping.Application/Conversations/ConversationService.cs, backend/Shopping.Application/Conversations/IConversationStore.cs, backend/Shopping.Application/Conversations/ProductImages.cs, backend/Shopping.Application/Search/Structured/Eligibility.cs, backend/Shopping.Application/Search/Structured/GetProductsService.cs, backend/Shopping.Application/Search/Structured/IntentDelta.cs, backend/Shopping.Application/Search/Structured/IntentNormalizer.cs, backend/Shopping.Application/Search/Structured/SearchContracts.cs, backend/Shopping.Application/Search/Structured/SearchFields.cs, backend/Shopping.Application/Search/Structured/StructuredSearchService.cs, backend/Shopping.Domain/Conversations/Conversation.cs, backend/Shopping.Domain/Conversations/ConversationMessage.cs, backend/Shopping.Infrastructure/AiService/AiServiceClient.cs, backend/Shopping.Infrastructure/AiService/GoogleIdTokenHandler.cs, backend/Shopping.Infrastructure/DependencyInjection.cs, backend/Shopping.Infrastructure/Images/GcsImageUrlSigner.cs, backend/Shopping.Infrastructure/Images/GcsV4Signing.cs, backend/Shopping.Infrastructure/Images/GoogleAccessTokenSource.cs, backend/Shopping.Infrastructure/Images/ImageSigningOptions.cs, backend/Shopping.Infrastructure/Persistence/Configurations/ConversationConfigurations.cs, backend/Shopping.Infrastructure/Persistence/ConversationStore.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.Designer.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.cs, backend/Shopping.Infrastructure/Persistence/Migrations/ShoppingDbContextModelSnapshot.cs, backend/Shopping.Infrastructure/Persistence/ProductImageLookup.cs, backend/Shopping.Infrastructure/Persistence/ShoppingDbContext.cs, backend/Shopping.Infrastructure/Persistence/StorefrontQueries.cs, backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs
- **מערך ההערכה:** elad-dev@sha256:080353da40d65f8b (613 תרחישים)
- **קטלוג:** R2.2 (`13a4fedb11babcf1…`), בסיס נתונים מתכלה (Testcontainers)
- **ספק/מודל:** none — deterministic run: no LLM and no embedding calls
- **Suite:** `g5`; עומק אימות: `full`; בחירה: {"ids": ["ATTRIBUTE-259", "ATTRIBUTE-260", "ATTRIBUTE-261", "ATTRIBUTE-262", "ATTRIBUTE-263", "ATTRIBUTE-264", "ATTRIBUTE-265", "ATTRIBUTE-266", "ATTRIBUTE-267", "ATTRIBUTE-268", "ATTRIBUTE-269", "ATTRIBUTE-270", "ATTRIBUTE-271", "ATTRIBUTE-272", "ATTRIBUTE-273", "ATTRIBUTE-274", "ATTRIBUTE-275", "ATTRIBUTE-276", "ATTRIBUTE-277", "ATTRIBUTE-278", "ATTRIBUTE-279", "ATTRIBUTE-280", "ATTRIBUTE-281", "ATTRIBUTE-282", "ATTRIBUTE-283", "ATTRIBUTE-284", "ATTRIBUTE-285", "ATTRIBUTE-286", "ATTRIBUTE-287", "ATTRIBUTE-288", "ATTRIBUTE-289", "ATTRIBUTE-290", "ATTRIBUTE-291", "ATTRIBUTE-292", "ATTRIBUTE-293", "ATTRIBUTE-294", "ATTRIBUTE-295", "ATTRIBUTE-296", "ATTRIBUTE-297", "ATTRIBUTE-298", "ATTRIBUTE-299", "ATTRIBUTE-300", "ATTRIBUTE-301", "ATTRIBUTE-302", "ATTRIBUTE-303", "ATTRIBUTE-304", "ATTRIBUTE-305", "ATTRIBUTE-306", "ATTRIBUTE-307", "ATTRIBUTE-308", "ATTRIBUTE-309", "ATTRIBUTE-310", "ATTRIBUTE-311", "ATTRIBUTE-312", "ATTRIBUTE-313", "ATTRIBUTE-314", "ATTRIBUTE-315", "ATTRIBUTE-316", "ATTRIBUTE-317", "ATTRIBUTE-318", "ATTRIBUTE-319", "ATTRIBUTE-320", "ATTRIBUTE-321", "ATTRIBUTE-322", "ATTRIBUTE-323", "ATTRIBUTE-324", "ATTRIBUTE-325", "ATTRIBUTE-326", "ATTRIBUTE-327", "ATTRIBUTE-328", "ATTRIBUTE-329", "ATTRIBUTE-330", "ATTRIBUTE-331", "ATTRIBUTE-332", "ATTRIBUTE-333", "ATTRIBUTE-334", "ATTRIBUTE-335", "ATTRIBUTE-336", "ATTRIBUTE-337", "ATTRIBUTE-338", "ATTRIBUTE-339", "ATTRIBUTE-340", "ATTRIBUTE-341", "ATTRIBUTE-342", "ATTRIBUTE-343", "ATTRIBUTE-344"], "stages": ["G0", "G1", "G2", "G3", "G4", "G5"], "layers": null, "priorities": null}

## החלטה

**PASSED_FOR_EXECUTED_SCOPE**

Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence.

## כשלים קריטיים (מוצגים לפני כל ממוצע)

|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|
|---|---|---|---|---|
|ATTRIBUTE-271|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-288|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|

## סיכום סטטוסים

|סטטוס|מספר|
|---|---|
|PASS|84|
|FAIL|2|
|ERROR|0|
|SKIPPED|0|
|NOT_IMPLEMENTED|0|

|סיווג כשלים|מספר|
|---|---|
|SPEC_CONFLICT|2|

### לפי שכבה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|attribute|84|2|0|0|0|

### לפי Gate

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|G1|39|0|0|0|0|
|G2|45|2|0|0|0|

### לפי חומרה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|critical|84|2|0|0|0|

## מדדים (מונה/מכנה)

|מדד|תוצאה|
|---|---|
|exactSetMatch|44/44 (100.00%)|
|exactCounts|44/44 (100.00%)|
|setCasesAcceptedByContract|44/46 (95.65%)|
|invalidInputRejected|40/40 (100.00%)|
|hardConstraintViolations|0|
|commercialFactErrors|0|
|productsPrecision(micro)|402/402 (100.00%)|
|productsRecall(micro)|402/402 (100.00%)|
|skusPrecision(micro)|940/940 (100.00%)|
|skusRecall(micro)|940/940 (100.00%)|

## זמני תגובה

היקף: server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM

- בקשות בסיס: n=86, p50=111.5 ms, p95=165.3 ms, max=427.7 ms
- בקשות מחיצה (שחזור סט מלא): n=135, p50=35.2 ms, p95=45.3 ms

## קריאות, טוקנים ועלות

- קריאות HTTP לכלים: 238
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

### ATTRIBUTE-271 — depth_cm in [8, 30]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 5}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'depth_cm'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (depth_cm); see ATTRIBUTE-127.

### ATTRIBUTE-288 — length_cm in [162, 174]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 4}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'length_cm'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (length_cm); see ATTRIBUTE-127.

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
|ATTRIBUTE-259|PASS|full-set|22/61|22/61|427.7|
|ATTRIBUTE-260|PASS|full-set|37/96|37/96|136.0|
|ATTRIBUTE-261|PASS|full-set|37/96|37/96|138.6|
|ATTRIBUTE-262|PASS|full-set|19/44|19/44|195.6|
|ATTRIBUTE-263|PASS|full-set|1/2|1/2|127.6|
|ATTRIBUTE-264|PASS|full-set|35/84|35/84|135.9|
|ATTRIBUTE-265|PASS|full-set|15/35|15/35|129.1|
|ATTRIBUTE-266|PASS|full-set|0/0|0/0|137.0|
|ATTRIBUTE-267|PASS|full-set|1/3|1/3|162.8|
|ATTRIBUTE-268|PASS|full-set|1/2|1/2|146.9|
|ATTRIBUTE-269|PASS|full-set|25/55|25/55|158.7|
|ATTRIBUTE-270|PASS|full-set|25/56|25/56|137.6|
|ATTRIBUTE-271|FAIL||2/5|HTTP 422 invalid_operator|31.4|
|ATTRIBUTE-272|PASS|full-set|0/0|0/0|114.3|
|ATTRIBUTE-273|PASS|full-set|13/27|13/27|146.3|
|ATTRIBUTE-274|PASS|full-set|25/56|25/56|163.8|
|ATTRIBUTE-275|PASS|full-set|1/3|1/3|127.6|
|ATTRIBUTE-276|PASS|full-set|14/30|14/30|139.9|
|ATTRIBUTE-277|PASS|full-set|26/58|26/58|166.1|
|ATTRIBUTE-278|PASS|full-set|26/58|26/58|165.3|
|ATTRIBUTE-279|PASS|full-set|13/31|13/31|155.2|
|ATTRIBUTE-280|PASS|full-set|1/2|1/2|152.3|
|ATTRIBUTE-281|PASS|full-set|25/55|25/55|140.7|
|ATTRIBUTE-282|PASS|full-set|12/28|12/28|111.5|
|ATTRIBUTE-283|PASS|full-set|0/0|0/0|132.9|
|ATTRIBUTE-284|PASS|full-set|1/2|1/2|159.0|
|ATTRIBUTE-285|PASS|full-set|1/2|1/2|160.3|
|ATTRIBUTE-286|PASS|full-set|2/4|2/4|176.1|
|ATTRIBUTE-287|PASS|full-set|2/4|2/4|145.2|
|ATTRIBUTE-288|FAIL||2/4|HTTP 422 invalid_operator|19.7|
|ATTRIBUTE-289|PASS|full-set|0/0|0/0|154.7|
|ATTRIBUTE-290|PASS|full-set|1/2|1/2|164.9|
|ATTRIBUTE-291|PASS|full-set|2/4|2/4|151.3|
|ATTRIBUTE-292|PASS|full-set|1/2|1/2|158.4|
|ATTRIBUTE-293|PASS|full-set|2/4|2/4|145.2|
|ATTRIBUTE-294|PASS|full-set|3/6|3/6|144.7|
|ATTRIBUTE-295|PASS|full-set|3/6|3/6|147.0|
|ATTRIBUTE-296|PASS|full-set|2/4|2/4|164.4|
|ATTRIBUTE-297|PASS|full-set|1/2|1/2|150.0|
|ATTRIBUTE-298|PASS|full-set|2/4|2/4|158.8|
|ATTRIBUTE-299|PASS|full-set|1/2|1/2|135.6|
|ATTRIBUTE-300|PASS|full-set|0/0|0/0|147.8|
|ATTRIBUTE-301|PASS|full-set|2/5|2/5|151.2|
|ATTRIBUTE-302|PASS|full-set|0/0|0/0|151.5|
|ATTRIBUTE-303|PASS|full-set|0/0|0/0|130.8|
|ATTRIBUTE-304|PASS|full-set|2/5|2/5|131.2|
|ATTRIBUTE-305|PASS||reject|HTTP 422 unsupported_requirement|18.3|
|ATTRIBUTE-306|PASS||reject|HTTP 422 invalid_operator|17.6|
|ATTRIBUTE-307|PASS||reject|HTTP 422 invalid_operator|19.0|
|ATTRIBUTE-308|PASS||reject|HTTP 422 invalid_operator|17.2|
|ATTRIBUTE-309|PASS||reject|HTTP 422 invalid_operator|15.7|
|ATTRIBUTE-310|PASS||reject|HTTP 422 invalid_operator|16.8|
|ATTRIBUTE-311|PASS||reject|HTTP 422 invalid_operator|15.8|
|ATTRIBUTE-312|PASS||reject|HTTP 422 invalid_operator|15.3|
|ATTRIBUTE-313|PASS||reject|HTTP 422 invalid_operator|17.0|
|ATTRIBUTE-314|PASS||reject|HTTP 422 invalid_operator|16.3|
|ATTRIBUTE-315|PASS||reject|HTTP 422 invalid_operator|16.7|
|ATTRIBUTE-316|PASS||reject|HTTP 422 invalid_operator|15.7|
|ATTRIBUTE-317|PASS||reject|HTTP 422 invalid_operator|16.0|
|ATTRIBUTE-318|PASS||reject|HTTP 422 invalid_operator|15.6|
|ATTRIBUTE-319|PASS||reject|HTTP 422 invalid_operator|14.8|
|ATTRIBUTE-320|PASS||reject|HTTP 422 invalid_operator|12.9|
|ATTRIBUTE-321|PASS||reject|HTTP 422 invalid_operator|15.0|
|ATTRIBUTE-322|PASS||reject|HTTP 422 invalid_operator|15.5|
|ATTRIBUTE-323|PASS||reject|HTTP 422 invalid_operator|13.0|
|ATTRIBUTE-324|PASS||reject|HTTP 422 invalid_operator|15.9|
|ATTRIBUTE-325|PASS||reject|HTTP 422 invalid_operator|15.1|
|ATTRIBUTE-326|PASS||reject|HTTP 422 invalid_operator|15.1|
|ATTRIBUTE-327|PASS||reject|HTTP 422 invalid_operator|13.8|
|ATTRIBUTE-328|PASS||reject|HTTP 422 invalid_operator|14.7|
|ATTRIBUTE-329|PASS||reject|HTTP 422 invalid_operator|15.1|
|ATTRIBUTE-330|PASS||reject|HTTP 422 invalid_operator|15.6|
|ATTRIBUTE-331|PASS||reject|HTTP 422 invalid_operator|14.0|
|ATTRIBUTE-332|PASS||reject|HTTP 422 invalid_operator|13.3|
|ATTRIBUTE-333|PASS||reject|HTTP 422 invalid_operator|15.5|
|ATTRIBUTE-334|PASS||reject|HTTP 422 invalid_operator|14.4|
|ATTRIBUTE-335|PASS||reject|HTTP 422 invalid_operator|16.1|
|ATTRIBUTE-336|PASS||reject|HTTP 422 invalid_operator|15.4|
|ATTRIBUTE-337|PASS||reject|HTTP 422 invalid_operator|19.6|
|ATTRIBUTE-338|PASS||reject|HTTP 422 invalid_operator|17.8|
|ATTRIBUTE-339|PASS||reject|HTTP 422 invalid_operator|15.9|
|ATTRIBUTE-340|PASS||reject|HTTP 422 invalid_operator|17.2|
|ATTRIBUTE-341|PASS||reject|HTTP 422 invalid_operator|15.2|
|ATTRIBUTE-342|PASS||reject|HTTP 422 invalid_operator|14.6|
|ATTRIBUTE-343|PASS||reject|HTTP 422 invalid_operator|17.3|
|ATTRIBUTE-344|PASS||reject|HTTP 422 unsupported_requirement|19.2|

</details>
