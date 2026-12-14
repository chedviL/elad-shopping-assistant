# דוח הערכה — 20261213-232343-g5

- **תאריך הרצה:** 2026-12-13T23:23:43+00:00 → 2026-12-13T23:25:15+00:00
- **מערכת נבדקת:** commit `772a4844b2248f8f142c4004d7fc761fcd3fffbe` (ענף `evaluation-suite`); קוד ייצור זהה ל-commit: לא — ai-service/app/api/routes.py, ai-service/app/chat/audit.py, ai-service/app/chat/draft.py, ai-service/app/chat/facts.py, ai-service/app/chat/grounding.py, ai-service/app/chat/orchestrator.py, ai-service/app/chat/projection.py, ai-service/app/chat/prompt.py, ai-service/app/chat/schemas.py, ai-service/app/clients/dotnet_client.py, ai-service/app/core/config.py, ai-service/app/core/google_identity.py, ai-service/app/core/security.py, ai-service/app/main.py, ai-service/app/providers/anthropic_provider.py, ai-service/app/providers/base.py, ai-service/app/providers/fake.py, ai-service/app/providers/gemini.py, backend/Shopping.Api/Authentication/InternalServiceAuthentication.cs, backend/Shopping.Api/Controllers/CatalogController.cs, backend/Shopping.Api/Controllers/ConversationsController.cs, backend/Shopping.Api/Middleware/ApiExceptionHandler.cs, backend/Shopping.Api/Program.cs, backend/Shopping.Api/PublicApi/OwnerCookie.cs, backend/Shopping.Api/PublicApi/PublicApiOptions.cs, backend/Shopping.Api/PublicApi/PublicRateLimiting.cs, backend/Shopping.Api/Shopping.Api.csproj, backend/Shopping.Api/StartupGuards.cs, backend/Shopping.Api/StorefrontHosting.cs, backend/Shopping.Api/appsettings.Development.json, backend/Shopping.Api/appsettings.json, backend/Shopping.Api/packages.lock.json, backend/Shopping.Application/Abstractions/IAiServiceClient.cs, backend/Shopping.Application/Catalog/Storefront/IStorefrontQueries.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontContracts.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontService.cs, backend/Shopping.Application/Common/Exceptions.cs, backend/Shopping.Application/Conversations/AiChatContracts.cs, backend/Shopping.Application/Conversations/ConversationContracts.cs, backend/Shopping.Application/Conversations/ConversationService.cs, backend/Shopping.Application/Conversations/IConversationStore.cs, backend/Shopping.Application/Conversations/ProductImages.cs, backend/Shopping.Application/Search/Structured/Eligibility.cs, backend/Shopping.Application/Search/Structured/GetProductsService.cs, backend/Shopping.Application/Search/Structured/IntentDelta.cs, backend/Shopping.Application/Search/Structured/IntentNormalizer.cs, backend/Shopping.Application/Search/Structured/SearchContracts.cs, backend/Shopping.Application/Search/Structured/SearchFields.cs, backend/Shopping.Application/Search/Structured/StructuredSearchService.cs, backend/Shopping.Domain/Conversations/Conversation.cs, backend/Shopping.Domain/Conversations/ConversationMessage.cs, backend/Shopping.Infrastructure/AiService/AiServiceClient.cs, backend/Shopping.Infrastructure/AiService/GoogleIdTokenHandler.cs, backend/Shopping.Infrastructure/DependencyInjection.cs, backend/Shopping.Infrastructure/Images/GcsImageUrlSigner.cs, backend/Shopping.Infrastructure/Images/GcsV4Signing.cs, backend/Shopping.Infrastructure/Images/GoogleAccessTokenSource.cs, backend/Shopping.Infrastructure/Images/ImageSigningOptions.cs, backend/Shopping.Infrastructure/Persistence/Configurations/ConversationConfigurations.cs, backend/Shopping.Infrastructure/Persistence/ConversationStore.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.Designer.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.cs, backend/Shopping.Infrastructure/Persistence/Migrations/ShoppingDbContextModelSnapshot.cs, backend/Shopping.Infrastructure/Persistence/ProductImageLookup.cs, backend/Shopping.Infrastructure/Persistence/ShoppingDbContext.cs, backend/Shopping.Infrastructure/Persistence/StorefrontQueries.cs, backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs
- **מערך ההערכה:** elad-dev@sha256:080353da40d65f8b (613 תרחישים)
- **קטלוג:** R2.2 (`13a4fedb11babcf1…`), בסיס נתונים מתכלה (Testcontainers)
- **ספק/מודל:** none — deterministic run: no LLM and no embedding calls
- **Suite:** `g5`; עומק אימות: `full`; בחירה: {"ids": ["ATTRIBUTE-087", "ATTRIBUTE-088", "ATTRIBUTE-089", "ATTRIBUTE-090", "ATTRIBUTE-091", "ATTRIBUTE-092", "ATTRIBUTE-093", "ATTRIBUTE-094", "ATTRIBUTE-095", "ATTRIBUTE-096", "ATTRIBUTE-097", "ATTRIBUTE-098", "ATTRIBUTE-099", "ATTRIBUTE-100", "ATTRIBUTE-101", "ATTRIBUTE-102", "ATTRIBUTE-103", "ATTRIBUTE-104", "ATTRIBUTE-105", "ATTRIBUTE-106", "ATTRIBUTE-107", "ATTRIBUTE-108", "ATTRIBUTE-109", "ATTRIBUTE-110", "ATTRIBUTE-111", "ATTRIBUTE-112", "ATTRIBUTE-113", "ATTRIBUTE-114", "ATTRIBUTE-115", "ATTRIBUTE-116", "ATTRIBUTE-117", "ATTRIBUTE-118", "ATTRIBUTE-119", "ATTRIBUTE-120", "ATTRIBUTE-121", "ATTRIBUTE-122", "ATTRIBUTE-123", "ATTRIBUTE-124", "ATTRIBUTE-125", "ATTRIBUTE-126", "ATTRIBUTE-127", "ATTRIBUTE-128", "ATTRIBUTE-129", "ATTRIBUTE-130", "ATTRIBUTE-131", "ATTRIBUTE-132", "ATTRIBUTE-133", "ATTRIBUTE-134", "ATTRIBUTE-135", "ATTRIBUTE-136", "ATTRIBUTE-137", "ATTRIBUTE-138", "ATTRIBUTE-139", "ATTRIBUTE-140", "ATTRIBUTE-141", "ATTRIBUTE-142", "ATTRIBUTE-143", "ATTRIBUTE-144", "ATTRIBUTE-145", "ATTRIBUTE-146", "ATTRIBUTE-147", "ATTRIBUTE-148", "ATTRIBUTE-149", "ATTRIBUTE-150", "ATTRIBUTE-151", "ATTRIBUTE-152", "ATTRIBUTE-153", "ATTRIBUTE-154", "ATTRIBUTE-155", "ATTRIBUTE-156", "ATTRIBUTE-157", "ATTRIBUTE-158", "ATTRIBUTE-159", "ATTRIBUTE-160", "ATTRIBUTE-161", "ATTRIBUTE-162", "ATTRIBUTE-163", "ATTRIBUTE-164", "ATTRIBUTE-165", "ATTRIBUTE-166", "ATTRIBUTE-167", "ATTRIBUTE-168", "ATTRIBUTE-169", "ATTRIBUTE-170", "ATTRIBUTE-171", "ATTRIBUTE-172"], "stages": ["G0", "G1", "G2", "G3", "G4", "G5"], "layers": null, "priorities": null}

## החלטה

**PASSED_FOR_EXECUTED_SCOPE**

Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence.

## כשלים קריטיים (מוצגים לפני כל ממוצע)

|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|
|---|---|---|---|---|
|ATTRIBUTE-127|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-144|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-161|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|

## סיכום סטטוסים

|סטטוס|מספר|
|---|---|
|PASS|83|
|FAIL|3|
|ERROR|0|
|SKIPPED|0|
|NOT_IMPLEMENTED|0|

|סיווג כשלים|מספר|
|---|---|
|SPEC_CONFLICT|3|

### לפי שכבה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|attribute|83|3|0|0|0|

### לפי Gate

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|G2|83|3|0|0|0|

### לפי חומרה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|critical|83|3|0|0|0|

## מדדים (מונה/מכנה)

|מדד|תוצאה|
|---|---|
|exactSetMatch|83/83 (100.00%)|
|exactCounts|83/83 (100.00%)|
|setCasesAcceptedByContract|83/86 (96.51%)|
|invalidInputRejected|0/0 (N/A)|
|hardConstraintViolations|0|
|commercialFactErrors|0|
|productsPrecision(micro)|2339/2339 (100.00%)|
|productsRecall(micro)|2339/2339 (100.00%)|
|skusPrecision(micro)|15348/15348 (100.00%)|
|skusRecall(micro)|15348/15348 (100.00%)|

## זמני תגובה

היקף: server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM

- בקשות בסיס: n=86, p50=127.9 ms, p95=171.1 ms, max=483.5 ms
- בקשות מחיצה (שחזור סט מלא): n=1266, p50=26.8 ms, p95=39.4 ms

## קריאות, טוקנים ועלות

- קריאות HTTP לכלים: 1369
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

### ATTRIBUTE-127 — heel_height_cm in [0, 7]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 48, "skuCount": 372}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'heel_height_cm'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (heel_height_cm in [0,7]). Spec §9.1 allows eq, neq, lt, lte, gt, gte for integer/decimal; the package expects a set for an operator the spec excludes. The system's 422 invalid_operator is correct. Same for the nine cases below.

### ATTRIBUTE-144 — weight_g in [117, 826]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 10}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for integer attribute 'weight_g'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (weight_g); see ATTRIBUTE-127.

### ATTRIBUTE-161 — capacity_liters in ["18.5", "43.1"]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 5}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'capacity_liters'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (capacity_liters); see ATTRIBUTE-127.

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
|ATTRIBUTE-087|PASS|full-set|45/256|45/256|483.5|
|ATTRIBUTE-088|PASS|full-set|45/256|45/256|168.7|
|ATTRIBUTE-089|PASS|full-set|15/92|15/92|164.8|
|ATTRIBUTE-090|PASS|full-set|7/42|7/42|141.0|
|ATTRIBUTE-091|PASS|full-set|38/214|38/214|193.8|
|ATTRIBUTE-092|PASS|full-set|38/214|38/214|148.9|
|ATTRIBUTE-093|PASS|full-set|7/42|7/42|117.3|
|ATTRIBUTE-094|PASS|full-set|13/80|13/80|102.2|
|ATTRIBUTE-095|PASS|full-set|35/137|35/137|91.0|
|ATTRIBUTE-096|PASS|full-set|103/621|103/621|132.5|
|ATTRIBUTE-097|PASS|full-set|81/564|81/564|164.3|
|ATTRIBUTE-098|PASS|full-set|48/217|48/217|114.6|
|ATTRIBUTE-099|PASS|full-set|16/118|16/118|171.1|
|ATTRIBUTE-100|PASS|full-set|8/54|8/54|160.8|
|ATTRIBUTE-101|PASS|full-set|8/54|8/54|139.2|
|ATTRIBUTE-102|PASS|full-set|16/118|16/118|136.6|
|ATTRIBUTE-103|PASS|full-set|3/27|3/27|119.2|
|ATTRIBUTE-104|PASS|full-set|4/33|4/33|113.8|
|ATTRIBUTE-105|PASS|full-set|56/425|56/425|149.2|
|ATTRIBUTE-106|PASS|full-set|55/419|55/419|123.7|
|ATTRIBUTE-107|PASS|full-set|7/60|7/60|146.4|
|ATTRIBUTE-108|PASS|full-set|12/100|12/100|102.0|
|ATTRIBUTE-109|PASS|full-set|40/300|40/300|127.2|
|ATTRIBUTE-110|PASS|full-set|47/352|47/352|149.0|
|ATTRIBUTE-111|PASS|full-set|19/152|19/152|174.1|
|ATTRIBUTE-112|PASS|full-set|52/400|52/400|122.7|
|ATTRIBUTE-113|PASS|full-set|5/35|5/35|99.6|
|ATTRIBUTE-114|PASS|full-set|8/63|8/63|110.7|
|ATTRIBUTE-115|PASS|full-set|54/417|54/417|140.4|
|ATTRIBUTE-116|PASS|full-set|51/389|51/389|153.4|
|ATTRIBUTE-117|PASS|full-set|13/98|13/98|96.4|
|ATTRIBUTE-118|PASS|full-set|1/9|1/9|113.4|
|ATTRIBUTE-119|PASS|full-set|23/166|23/166|116.2|
|ATTRIBUTE-120|PASS|full-set|58/443|58/443|137.2|
|ATTRIBUTE-121|PASS|full-set|36/286|36/286|113.5|
|ATTRIBUTE-122|PASS|full-set|24/175|24/175|107.9|
|ATTRIBUTE-123|PASS|full-set|47/364|47/364|133.5|
|ATTRIBUTE-124|PASS|full-set|1/8|1/8|137.2|
|ATTRIBUTE-125|PASS|full-set|12/88|12/88|113.2|
|ATTRIBUTE-126|PASS|full-set|58/444|58/444|176.6|
|ATTRIBUTE-127|FAIL||48/372|HTTP 422 invalid_operator|27.1|
|ATTRIBUTE-128|PASS|full-set|0/0|0/0|123.2|
|ATTRIBUTE-129|PASS|full-set|54/411|54/411|166.3|
|ATTRIBUTE-130|PASS|full-set|58/444|58/444|121.5|
|ATTRIBUTE-131|PASS|full-set|47/364|47/364|141.7|
|ATTRIBUTE-132|PASS|full-set|56/430|56/430|146.8|
|ATTRIBUTE-133|PASS|full-set|59/452|59/452|139.3|
|ATTRIBUTE-134|PASS|full-set|59/452|59/452|117.8|
|ATTRIBUTE-135|PASS|full-set|5/41|5/41|101.1|
|ATTRIBUTE-136|PASS|full-set|1/8|1/8|93.6|
|ATTRIBUTE-137|PASS|full-set|12/88|12/88|98.3|
|ATTRIBUTE-138|PASS|full-set|3/22|3/22|120.2|
|ATTRIBUTE-139|PASS|full-set|0/0|0/0|115.5|
|ATTRIBUTE-140|PASS|full-set|1/8|1/8|110.7|
|ATTRIBUTE-141|PASS|full-set|1/2|1/2|96.1|
|ATTRIBUTE-142|PASS|full-set|84/502|84/502|152.4|
|ATTRIBUTE-143|PASS|full-set|84/508|84/508|154.3|
|ATTRIBUTE-144|FAIL||2/10|HTTP 422 invalid_operator|15.0|
|ATTRIBUTE-145|PASS|full-set|0/0|0/0|99.9|
|ATTRIBUTE-146|PASS|full-set|42/313|42/313|140.3|
|ATTRIBUTE-147|PASS|full-set|84/508|84/508|137.6|
|ATTRIBUTE-148|PASS|full-set|1/8|1/8|104.8|
|ATTRIBUTE-149|PASS|full-set|44/329|44/329|136.3|
|ATTRIBUTE-150|PASS|full-set|85/510|85/510|143.0|
|ATTRIBUTE-151|PASS|full-set|85/510|85/510|151.9|
|ATTRIBUTE-152|PASS|full-set|43/197|43/197|104.5|
|ATTRIBUTE-153|PASS|full-set|1/2|1/2|95.8|
|ATTRIBUTE-154|PASS|full-set|84/502|84/502|144.8|
|ATTRIBUTE-155|PASS|full-set|41/181|41/181|123.2|
|ATTRIBUTE-156|PASS|full-set|0/0|0/0|84.7|
|ATTRIBUTE-157|PASS|full-set|1/3|1/3|120.2|
|ATTRIBUTE-158|PASS|full-set|1/2|1/2|123.9|
|ATTRIBUTE-159|PASS|full-set|11/25|11/25|149.7|
|ATTRIBUTE-160|PASS|full-set|11/26|11/26|138.1|
|ATTRIBUTE-161|FAIL||2/5|HTTP 422 invalid_operator|19.4|
|ATTRIBUTE-162|PASS|full-set|0/0|0/0|136.1|
|ATTRIBUTE-163|PASS|full-set|5/11|5/11|127.9|
|ATTRIBUTE-164|PASS|full-set|11/26|11/26|129.2|
|ATTRIBUTE-165|PASS|full-set|1/3|1/3|126.5|
|ATTRIBUTE-166|PASS|full-set|6/13|6/13|159.1|
|ATTRIBUTE-167|PASS|full-set|12/28|12/28|124.5|
|ATTRIBUTE-168|PASS|full-set|12/28|12/28|136.5|
|ATTRIBUTE-169|PASS|full-set|7/17|7/17|150.7|
|ATTRIBUTE-170|PASS|full-set|1/2|1/2|126.7|
|ATTRIBUTE-171|PASS|full-set|11/25|11/25|157.8|
|ATTRIBUTE-172|PASS|full-set|6/15|6/15|155.6|

</details>
