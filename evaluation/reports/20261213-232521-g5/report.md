# דוח הערכה — 20261213-232521-g5

- **תאריך הרצה:** 2026-12-13T23:25:21+00:00 → 2026-12-13T23:26:22+00:00
- **מערכת נבדקת:** commit `772a4844b2248f8f142c4004d7fc761fcd3fffbe` (ענף `evaluation-suite`); קוד ייצור זהה ל-commit: לא — ai-service/app/api/routes.py, ai-service/app/chat/audit.py, ai-service/app/chat/draft.py, ai-service/app/chat/facts.py, ai-service/app/chat/grounding.py, ai-service/app/chat/orchestrator.py, ai-service/app/chat/projection.py, ai-service/app/chat/prompt.py, ai-service/app/chat/schemas.py, ai-service/app/clients/dotnet_client.py, ai-service/app/core/config.py, ai-service/app/core/google_identity.py, ai-service/app/core/security.py, ai-service/app/main.py, ai-service/app/providers/anthropic_provider.py, ai-service/app/providers/base.py, ai-service/app/providers/fake.py, ai-service/app/providers/gemini.py, backend/Shopping.Api/Authentication/InternalServiceAuthentication.cs, backend/Shopping.Api/Controllers/CatalogController.cs, backend/Shopping.Api/Controllers/ConversationsController.cs, backend/Shopping.Api/Middleware/ApiExceptionHandler.cs, backend/Shopping.Api/Program.cs, backend/Shopping.Api/PublicApi/OwnerCookie.cs, backend/Shopping.Api/PublicApi/PublicApiOptions.cs, backend/Shopping.Api/PublicApi/PublicRateLimiting.cs, backend/Shopping.Api/Shopping.Api.csproj, backend/Shopping.Api/StartupGuards.cs, backend/Shopping.Api/StorefrontHosting.cs, backend/Shopping.Api/appsettings.Development.json, backend/Shopping.Api/appsettings.json, backend/Shopping.Api/packages.lock.json, backend/Shopping.Application/Abstractions/IAiServiceClient.cs, backend/Shopping.Application/Catalog/Storefront/IStorefrontQueries.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontContracts.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontService.cs, backend/Shopping.Application/Common/Exceptions.cs, backend/Shopping.Application/Conversations/AiChatContracts.cs, backend/Shopping.Application/Conversations/ConversationContracts.cs, backend/Shopping.Application/Conversations/ConversationService.cs, backend/Shopping.Application/Conversations/IConversationStore.cs, backend/Shopping.Application/Conversations/ProductImages.cs, backend/Shopping.Application/Search/Structured/Eligibility.cs, backend/Shopping.Application/Search/Structured/GetProductsService.cs, backend/Shopping.Application/Search/Structured/IntentDelta.cs, backend/Shopping.Application/Search/Structured/IntentNormalizer.cs, backend/Shopping.Application/Search/Structured/SearchContracts.cs, backend/Shopping.Application/Search/Structured/SearchFields.cs, backend/Shopping.Application/Search/Structured/StructuredSearchService.cs, backend/Shopping.Domain/Conversations/Conversation.cs, backend/Shopping.Domain/Conversations/ConversationMessage.cs, backend/Shopping.Infrastructure/AiService/AiServiceClient.cs, backend/Shopping.Infrastructure/AiService/GoogleIdTokenHandler.cs, backend/Shopping.Infrastructure/DependencyInjection.cs, backend/Shopping.Infrastructure/Images/GcsImageUrlSigner.cs, backend/Shopping.Infrastructure/Images/GcsV4Signing.cs, backend/Shopping.Infrastructure/Images/GoogleAccessTokenSource.cs, backend/Shopping.Infrastructure/Images/ImageSigningOptions.cs, backend/Shopping.Infrastructure/Persistence/Configurations/ConversationConfigurations.cs, backend/Shopping.Infrastructure/Persistence/ConversationStore.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.Designer.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.cs, backend/Shopping.Infrastructure/Persistence/Migrations/ShoppingDbContextModelSnapshot.cs, backend/Shopping.Infrastructure/Persistence/ProductImageLookup.cs, backend/Shopping.Infrastructure/Persistence/ShoppingDbContext.cs, backend/Shopping.Infrastructure/Persistence/StorefrontQueries.cs, backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs
- **מערך ההערכה:** elad-dev@sha256:080353da40d65f8b (613 תרחישים)
- **קטלוג:** R2.2 (`13a4fedb11babcf1…`), בסיס נתונים מתכלה (Testcontainers)
- **ספק/מודל:** none — deterministic run: no LLM and no embedding calls
- **Suite:** `g5`; עומק אימות: `full`; בחירה: {"ids": ["ATTRIBUTE-173", "ATTRIBUTE-174", "ATTRIBUTE-175", "ATTRIBUTE-176", "ATTRIBUTE-177", "ATTRIBUTE-178", "ATTRIBUTE-179", "ATTRIBUTE-180", "ATTRIBUTE-181", "ATTRIBUTE-182", "ATTRIBUTE-183", "ATTRIBUTE-184", "ATTRIBUTE-185", "ATTRIBUTE-186", "ATTRIBUTE-187", "ATTRIBUTE-188", "ATTRIBUTE-189", "ATTRIBUTE-190", "ATTRIBUTE-191", "ATTRIBUTE-192", "ATTRIBUTE-193", "ATTRIBUTE-194", "ATTRIBUTE-195", "ATTRIBUTE-196", "ATTRIBUTE-197", "ATTRIBUTE-198", "ATTRIBUTE-199", "ATTRIBUTE-200", "ATTRIBUTE-201", "ATTRIBUTE-202", "ATTRIBUTE-203", "ATTRIBUTE-204", "ATTRIBUTE-205", "ATTRIBUTE-206", "ATTRIBUTE-207", "ATTRIBUTE-208", "ATTRIBUTE-209", "ATTRIBUTE-210", "ATTRIBUTE-211", "ATTRIBUTE-212", "ATTRIBUTE-213", "ATTRIBUTE-214", "ATTRIBUTE-215", "ATTRIBUTE-216", "ATTRIBUTE-217", "ATTRIBUTE-218", "ATTRIBUTE-219", "ATTRIBUTE-220", "ATTRIBUTE-221", "ATTRIBUTE-222", "ATTRIBUTE-223", "ATTRIBUTE-224", "ATTRIBUTE-225", "ATTRIBUTE-226", "ATTRIBUTE-227", "ATTRIBUTE-228", "ATTRIBUTE-229", "ATTRIBUTE-230", "ATTRIBUTE-231", "ATTRIBUTE-232", "ATTRIBUTE-233", "ATTRIBUTE-234", "ATTRIBUTE-235", "ATTRIBUTE-236", "ATTRIBUTE-237", "ATTRIBUTE-238", "ATTRIBUTE-239", "ATTRIBUTE-240", "ATTRIBUTE-241", "ATTRIBUTE-242", "ATTRIBUTE-243", "ATTRIBUTE-244", "ATTRIBUTE-245", "ATTRIBUTE-246", "ATTRIBUTE-247", "ATTRIBUTE-248", "ATTRIBUTE-249", "ATTRIBUTE-250", "ATTRIBUTE-251", "ATTRIBUTE-252", "ATTRIBUTE-253", "ATTRIBUTE-254", "ATTRIBUTE-255", "ATTRIBUTE-256", "ATTRIBUTE-257", "ATTRIBUTE-258"], "stages": ["G0", "G1", "G2", "G3", "G4", "G5"], "layers": null, "priorities": null}

## החלטה

**PASSED_FOR_EXECUTED_SCOPE**

Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence.

## כשלים קריטיים (מוצגים לפני כל ממוצע)

|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|
|---|---|---|---|---|
|ATTRIBUTE-178|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-195|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-216|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-237|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-254|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|

## סיכום סטטוסים

|סטטוס|מספר|
|---|---|
|PASS|81|
|FAIL|5|
|ERROR|0|
|SKIPPED|0|
|NOT_IMPLEMENTED|0|

|סיווג כשלים|מספר|
|---|---|
|SPEC_CONFLICT|5|

### לפי שכבה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|attribute|81|5|0|0|0|

### לפי Gate

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|G2|81|5|0|0|0|

### לפי חומרה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|critical|81|5|0|0|0|

## מדדים (מונה/מכנה)

|מדד|תוצאה|
|---|---|
|exactSetMatch|81/81 (100.00%)|
|exactCounts|81/81 (100.00%)|
|setCasesAcceptedByContract|81/86 (94.19%)|
|invalidInputRejected|0/0 (N/A)|
|hardConstraintViolations|0|
|commercialFactErrors|0|
|productsPrecision(micro)|770/770 (100.00%)|
|productsRecall(micro)|770/770 (100.00%)|
|skusPrecision(micro)|1774/1774 (100.00%)|
|skusRecall(micro)|1774/1774 (100.00%)|

## זמני תגובה

היקף: server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM

- בקשות בסיס: n=86, p50=145.8 ms, p95=206.9 ms, max=361.4 ms
- בקשות מחיצה (שחזור סט מלא): n=165, p50=32.6 ms, p95=41.0 ms

## קריאות, טוקנים ועלות

- קריאות HTTP לכלים: 268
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

### ATTRIBUTE-178 — compartments in [1, 3]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 18, "skuCount": 40}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for integer attribute 'compartments'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (compartments); see ATTRIBUTE-127.

### ATTRIBUTE-195 — card_slots in [6, 12]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 5}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for integer attribute 'card_slots'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (card_slots); see ATTRIBUTE-127.

### ATTRIBUTE-216 — max_laptop_inches in [14, 16]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 5, "skuCount": 10}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'max_laptop_inches'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (max_laptop_inches); see ATTRIBUTE-127.

### ATTRIBUTE-237 — height_cm in [10, 46]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 7, "skuCount": 15}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'height_cm'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (height_cm); see ATTRIBUTE-127.

### ATTRIBUTE-254 — width_cm in ["3.0", 56]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 3, "skuCount": 14}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'width_cm'. Allowed: eq, neq, lt, lte, gt, gte. For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (width_cm); see ATTRIBUTE-127.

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
|ATTRIBUTE-173|PASS|full-set|0/0|0/0|361.4|
|ATTRIBUTE-174|PASS|full-set|9/21|9/21|150.9|
|ATTRIBUTE-175|PASS|full-set|9/19|9/19|127.3|
|ATTRIBUTE-176|PASS|full-set|21/46|21/46|139.4|
|ATTRIBUTE-177|PASS|full-set|21/48|21/48|147.7|
|ATTRIBUTE-178|FAIL||18/40|HTTP 422 invalid_operator|39.9|
|ATTRIBUTE-179|PASS|full-set|0/0|0/0|134.3|
|ATTRIBUTE-180|PASS|full-set|9/21|9/21|143.8|
|ATTRIBUTE-181|PASS|full-set|21/48|21/48|172.0|
|ATTRIBUTE-182|PASS|full-set|9/21|9/21|137.9|
|ATTRIBUTE-183|PASS|full-set|21/48|21/48|172.4|
|ATTRIBUTE-184|PASS|full-set|30/67|30/67|150.4|
|ATTRIBUTE-185|PASS|full-set|30/67|30/67|155.0|
|ATTRIBUTE-186|PASS|full-set|21/46|21/46|138.9|
|ATTRIBUTE-187|PASS|full-set|9/19|9/19|140.7|
|ATTRIBUTE-188|PASS|full-set|21/46|21/46|148.8|
|ATTRIBUTE-189|PASS|full-set|9/19|9/19|142.0|
|ATTRIBUTE-190|PASS|full-set|0/0|0/0|174.3|
|ATTRIBUTE-191|PASS|full-set|1/2|1/2|170.6|
|ATTRIBUTE-192|PASS|full-set|1/3|1/3|160.3|
|ATTRIBUTE-193|PASS|full-set|3/7|3/7|147.2|
|ATTRIBUTE-194|PASS|full-set|3/6|3/6|137.4|
|ATTRIBUTE-195|FAIL||2/5|HTTP 422 invalid_operator|25.2|
|ATTRIBUTE-196|PASS|full-set|0/0|0/0|157.8|
|ATTRIBUTE-197|PASS|full-set|1/2|1/2|136.4|
|ATTRIBUTE-198|PASS|full-set|3/6|3/6|138.7|
|ATTRIBUTE-199|PASS|full-set|1/2|1/2|148.7|
|ATTRIBUTE-200|PASS|full-set|3/6|3/6|140.4|
|ATTRIBUTE-201|PASS|full-set|4/9|4/9|139.5|
|ATTRIBUTE-202|PASS|full-set|4/9|4/9|164.4|
|ATTRIBUTE-203|PASS|full-set|3/7|3/7|144.9|
|ATTRIBUTE-204|PASS|full-set|1/3|1/3|139.7|
|ATTRIBUTE-205|PASS|full-set|3/7|3/7|145.8|
|ATTRIBUTE-206|PASS|full-set|1/3|1/3|156.7|
|ATTRIBUTE-207|PASS|full-set|0/0|0/0|150.1|
|ATTRIBUTE-208|PASS|full-set|7/15|7/15|150.0|
|ATTRIBUTE-209|PASS|full-set|3/7|3/7|131.9|
|ATTRIBUTE-210|PASS|full-set|3/7|3/7|131.0|
|ATTRIBUTE-211|PASS|full-set|7/15|7/15|186.7|
|ATTRIBUTE-212|PASS|full-set|1/2|1/2|144.1|
|ATTRIBUTE-213|PASS|full-set|4/8|4/8|176.3|
|ATTRIBUTE-214|PASS|full-set|6/13|6/13|192.1|
|ATTRIBUTE-215|PASS|full-set|3/7|3/7|166.3|
|ATTRIBUTE-216|FAIL||5/10|HTTP 422 invalid_operator|20.5|
|ATTRIBUTE-217|PASS|full-set|0/0|0/0|160.8|
|ATTRIBUTE-218|PASS|full-set|1/2|1/2|201.3|
|ATTRIBUTE-219|PASS|full-set|3/7|3/7|206.9|
|ATTRIBUTE-220|PASS|full-set|1/2|1/2|176.9|
|ATTRIBUTE-221|PASS|full-set|3/7|3/7|163.0|
|ATTRIBUTE-222|PASS|full-set|7/15|7/15|153.8|
|ATTRIBUTE-223|PASS|full-set|7/15|7/15|154.7|
|ATTRIBUTE-224|PASS|full-set|6/13|6/13|165.6|
|ATTRIBUTE-225|PASS|full-set|4/8|4/8|155.2|
|ATTRIBUTE-226|PASS|full-set|6/13|6/13|142.3|
|ATTRIBUTE-227|PASS|full-set|4/8|4/8|158.2|
|ATTRIBUTE-228|PASS|full-set|0/0|0/0|158.5|
|ATTRIBUTE-229|PASS|full-set|18/43|18/43|137.1|
|ATTRIBUTE-230|PASS|full-set|8/15|8/15|139.1|
|ATTRIBUTE-231|PASS|full-set|8/15|8/15|149.8|
|ATTRIBUTE-232|PASS|full-set|18/43|18/43|148.5|
|ATTRIBUTE-233|PASS|full-set|4/9|4/9|133.6|
|ATTRIBUTE-234|PASS|full-set|3/6|3/6|137.1|
|ATTRIBUTE-235|PASS|full-set|26/58|26/58|137.9|
|ATTRIBUTE-236|PASS|full-set|27/61|27/61|208.7|
|ATTRIBUTE-237|FAIL||7/15|HTTP 422 invalid_operator|15.7|
|ATTRIBUTE-238|PASS|full-set|0/0|0/0|134.5|
|ATTRIBUTE-239|PASS|full-set|16/34|16/34|146.5|
|ATTRIBUTE-240|PASS|full-set|27/61|27/61|225.1|
|ATTRIBUTE-241|PASS|full-set|4/9|4/9|141.5|
|ATTRIBUTE-242|PASS|full-set|18/39|18/39|135.8|
|ATTRIBUTE-243|PASS|full-set|30/67|30/67|153.6|
|ATTRIBUTE-244|PASS|full-set|30/67|30/67|140.1|
|ATTRIBUTE-245|PASS|full-set|14/33|14/33|273.9|
|ATTRIBUTE-246|PASS|full-set|3/6|3/6|172.5|
|ATTRIBUTE-247|PASS|full-set|26/58|26/58|141.1|
|ATTRIBUTE-248|PASS|full-set|12/28|12/28|122.0|
|ATTRIBUTE-249|PASS|full-set|0/0|0/0|137.9|
|ATTRIBUTE-250|PASS|full-set|2/12|2/12|148.6|
|ATTRIBUTE-251|PASS|full-set|1/2|1/2|133.6|
|ATTRIBUTE-252|PASS|full-set|35/84|35/84|138.1|
|ATTRIBUTE-253|PASS|full-set|36/94|36/94|130.6|
|ATTRIBUTE-254|FAIL||3/14|HTTP 422 invalid_operator|15.5|
|ATTRIBUTE-255|PASS|full-set|0/0|0/0|118.4|
|ATTRIBUTE-256|PASS|full-set|18/52|18/52|121.8|
|ATTRIBUTE-257|PASS|full-set|36/94|36/94|120.1|
|ATTRIBUTE-258|PASS|full-set|2/12|2/12|147.0|

</details>
