# דוח הערכה — 20261213-231806-g5

- **תאריך הרצה:** 2026-12-13T23:18:06+00:00 → 2026-12-13T23:19:00+00:00
- **מערכת נבדקת:** commit `f085e2318f81020394a3fc1df022caa83bd9a6dc` (ענף `evaluation-suite`); קוד ייצור זהה ל-commit: לא — ai-service/app/api/routes.py, ai-service/app/chat/audit.py, ai-service/app/chat/draft.py, ai-service/app/chat/facts.py, ai-service/app/chat/grounding.py, ai-service/app/chat/orchestrator.py, ai-service/app/chat/projection.py, ai-service/app/chat/prompt.py, ai-service/app/chat/schemas.py, ai-service/app/clients/dotnet_client.py, ai-service/app/core/config.py, ai-service/app/core/google_identity.py, ai-service/app/core/security.py, ai-service/app/main.py, ai-service/app/providers/anthropic_provider.py, ai-service/app/providers/base.py, ai-service/app/providers/fake.py, ai-service/app/providers/gemini.py, backend/Shopping.Api/Authentication/InternalServiceAuthentication.cs, backend/Shopping.Api/Controllers/CatalogController.cs, backend/Shopping.Api/Controllers/ConversationsController.cs, backend/Shopping.Api/Middleware/ApiExceptionHandler.cs, backend/Shopping.Api/Program.cs, backend/Shopping.Api/PublicApi/OwnerCookie.cs, backend/Shopping.Api/PublicApi/PublicApiOptions.cs, backend/Shopping.Api/PublicApi/PublicRateLimiting.cs, backend/Shopping.Api/Shopping.Api.csproj, backend/Shopping.Api/StartupGuards.cs, backend/Shopping.Api/StorefrontHosting.cs, backend/Shopping.Api/appsettings.Development.json, backend/Shopping.Api/appsettings.json, backend/Shopping.Api/packages.lock.json, backend/Shopping.Application/Abstractions/IAiServiceClient.cs, backend/Shopping.Application/Catalog/Storefront/IStorefrontQueries.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontContracts.cs, backend/Shopping.Application/Catalog/Storefront/StorefrontService.cs, backend/Shopping.Application/Common/Exceptions.cs, backend/Shopping.Application/Conversations/AiChatContracts.cs, backend/Shopping.Application/Conversations/ConversationContracts.cs, backend/Shopping.Application/Conversations/ConversationService.cs, backend/Shopping.Application/Conversations/IConversationStore.cs, backend/Shopping.Application/Conversations/ProductImages.cs, backend/Shopping.Application/Search/Structured/Eligibility.cs, backend/Shopping.Application/Search/Structured/GetProductsService.cs, backend/Shopping.Application/Search/Structured/IntentDelta.cs, backend/Shopping.Application/Search/Structured/IntentNormalizer.cs, backend/Shopping.Application/Search/Structured/SearchContracts.cs, backend/Shopping.Application/Search/Structured/SearchFields.cs, backend/Shopping.Application/Search/Structured/StructuredSearchService.cs, backend/Shopping.Domain/Conversations/Conversation.cs, backend/Shopping.Domain/Conversations/ConversationMessage.cs, backend/Shopping.Infrastructure/AiService/AiServiceClient.cs, backend/Shopping.Infrastructure/AiService/GoogleIdTokenHandler.cs, backend/Shopping.Infrastructure/DependencyInjection.cs, backend/Shopping.Infrastructure/Images/GcsImageUrlSigner.cs, backend/Shopping.Infrastructure/Images/GcsV4Signing.cs, backend/Shopping.Infrastructure/Images/GoogleAccessTokenSource.cs, backend/Shopping.Infrastructure/Images/ImageSigningOptions.cs, backend/Shopping.Infrastructure/Persistence/Configurations/ConversationConfigurations.cs, backend/Shopping.Infrastructure/Persistence/ConversationStore.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.Designer.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.cs, backend/Shopping.Infrastructure/Persistence/Migrations/ShoppingDbContextModelSnapshot.cs, backend/Shopping.Infrastructure/Persistence/ProductImageLookup.cs, backend/Shopping.Infrastructure/Persistence/ShoppingDbContext.cs, backend/Shopping.Infrastructure/Persistence/StorefrontQueries.cs, backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs
- **מערך ההערכה:** elad-dev@sha256:080353da40d65f8b (613 תרחישים)
- **קטלוג:** R2.2 (`13a4fedb11babcf1…`), בסיס נתונים מתכלה (Testcontainers)
- **ספק/מודל:** none — deterministic run: no LLM and no embedding calls
- **Suite:** `g5`; עומק אימות: `full`; בחירה: {"ids": null, "stages": ["G0", "G1", "G2", "G3", "G4", "G5"], "layers": ["smoke"], "priorities": null}

## החלטה

**BLOCKED** — מחלקות חוסמות: UNTRIAGED

Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence.

## כשלים קריטיים (מוצגים לפני כל ממוצע)

|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|
|---|---|---|---|---|
|SMOKE-012|smoke|UNTRIAGED|automatic rule|product count (pre-limit): 154 vs 18; SKU count (pre-limit): 498 vs 48; returned products/SKUs all eligible (no cross-SKU match): product stride-lab-leather-court-seam-sneaker returned but not eligible; SKU F-SNK-0001-NV|
|SMOKE-024|smoke|UNTRIAGED|automatic rule|product count (pre-limit): 41 vs 12; SKU count (pre-limit): 55 vs 12; returned products/SKUs all eligible (no cross-SKU match): product sela-classic-cotton-concealed-placket-shirt returned but not eligible; SKU M-SHR-000|

## סיכום סטטוסים

|סטטוס|מספר|
|---|---|
|PASS|32|
|FAIL|2|
|ERROR|0|
|SKIPPED|0|
|NOT_IMPLEMENTED|0|

|סיווג כשלים|מספר|
|---|---|
|UNTRIAGED|2|

### לפי שכבה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|smoke|32|2|0|0|0|

### לפי Gate

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|G1|8|0|0|0|0|
|G2|24|2|0|0|0|

### לפי חומרה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|critical|32|2|0|0|0|

## מדדים (מונה/מכנה)

|מדד|תוצאה|
|---|---|
|exactSetMatch|24/26 (92.31%)|
|exactCounts|24/26 (92.31%)|
|setCasesAcceptedByContract|26/26 (100.00%)|
|invalidInputRejected|8/8 (100.00%)|
|hardConstraintViolations|630|
|commercialFactErrors|0|
|productsPrecision(micro)|557/722 (77.15%)|
|productsRecall(micro)|557/557 (100.00%)|
|skusPrecision(micro)|2302/2795 (82.36%)|
|skusRecall(micro)|2302/2302 (100.00%)|

## זמני תגובה

היקף: server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM

- בקשות בסיס: n=34, p50=27.1 ms, p95=102.5 ms, max=328.6 ms
- בקשות מחיצה (שחזור סט מלא): n=217, p50=26.7 ms, p95=36.0 ms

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

### SMOKE-012 — color blue

- שכבה/Gate/חומרה: smoke / G2 / critical; סיווג: **UNTRIAGED** (automatic rule)
- צפוי: `{"productCount": 18, "skuCount": 48}`
- בפועל: `{"http": 200, "status": "success", "productCount": 154, "skuCount": 498, "undecidedProducts": 0, "returnedProducts": 24, "warnings": [], "completeProducts": 154, "completeSkus": 498}`
- ✗ product count (pre-limit): 154 vs 18
- ✗ SKU count (pre-limit): 498 vs 48
- ✗ returned products/SKUs all eligible (no cross-SKU match): product stride-lab-leather-court-seam-sneaker returned but not eligible; SKU F-SNK-0001-NVY-39 (stride-lab-leather-court-seam-sneaker) returned but does not satisfy a whole branch; SKU F-SNK-0001-NVY-41 (stride-lab-leather-court-seam-sneaker) returned but does not satisfy a whole branch; product stride-lab-faux-leather-court-seam-sneaker returned but not eligible; SKU F-SNK-0002-NVY-36 (stride-lab-faux-leather-court-seam-sneaker) returned but does not satisfy a whole branch
- ✗ exact product set: missing [] extra ['aravah-outdoor-approach-hiking-shoe', 'aravah-outdoor-approach-hiking-shoe-sole-line', 'aravah-outdoor-cross-strap-sandal-edge-sole', 'aravah-outdoor-rail-duffel', 'aravah-outdoor-sport-slide-sandal', 'aravah-outdoor-storm-flap-raincoat-inside-loop', 'aravah-outdoor-vented-track-top', 'atelier-shir-arched-handle-bag']
- ✗ exact SKU set: missing [] extra ['A-SCF-0002-NVY', 'A-SUN-0001-NVY', 'B-BPK-0001-NVY', 'B-BPK-0002-NVY', 'B-BPK-0005-NVY', 'B-BPK-0006-RYL', 'B-BPK-0008-NVY', 'B-CRB-0002-NVY']

### SMOKE-024 — paired OR

- שכבה/Gate/חומרה: smoke / G2 / critical; סיווג: **UNTRIAGED** (automatic rule)
- צפוי: `{"productCount": 12, "skuCount": 12}`
- בפועל: `{"http": 200, "status": "success", "productCount": 41, "skuCount": 55, "undecidedProducts": 0, "returnedProducts": 24, "warnings": [], "completeProducts": 41, "completeSkus": 55}`
- ✗ product count (pre-limit): 41 vs 12
- ✗ SKU count (pre-limit): 55 vs 12
- ✗ returned products/SKUs all eligible (no cross-SKU match): product sela-classic-cotton-concealed-placket-shirt returned but not eligible; SKU M-SHR-0001-NVY-L (sela-classic-cotton-concealed-placket-shirt) returned but does not satisfy a whole branch; SKU W-TSH-0002-BRG-M (kalia-ribbed-neck-tee) returned but does not satisfy a whole branch; product noa-basics-pocket-tee returned but not eligible; SKU W-TSH-0004-NVY-L (noa-basics-pocket-tee) returned but does not satisfy a whole branch
- ✗ exact product set: missing [] extra ['atelier-shir-denim-seam-skirt', 'harbor-lane-bermuda-shorts', 'harbor-lane-boat-neck-tee', 'harbor-lane-bound-collar-polo', 'harbor-lane-carpenter-jeans', 'harbor-lane-easy-waist-shorts-back-tab', 'harbor-lane-front-pocket-jeans', 'harbor-lane-work-jacket']
- ✗ exact SKU set: missing [] extra ['M-COT-0003-NVY-L', 'M-JKT-0001-NVY-L', 'M-JKT-0002-LBL-L', 'M-JKT-0003-NVY-L', 'M-JKT-0005-DNM-L', 'M-JKT-0005-NVY-L', 'M-JNS-0001-DNM-L', 'M-JNS-0003-DNM-L']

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
|SMOKE-001|PASS|full-set|4/4|4/4|328.6|
|SMOKE-002|PASS|full-set|0/0|0/0|37.6|
|SMOKE-003|PASS|full-set|0/0|0/0|28.2|
|SMOKE-004|PASS|full-set|0/0|0/0|20.6|
|SMOKE-005|PASS|full-set|1/1|1/1|22.6|
|SMOKE-006|PASS|full-set|0/0|0/0|20.2|
|SMOKE-007|PASS|full-set|59/452|59/452|68.8|
|SMOKE-008|PASS|full-set|75/479|75/479|69.2|
|SMOKE-009|PASS|full-set|13/54|13/54|28.6|
|SMOKE-010|PASS|full-set|0/0|0/0|20.3|
|SMOKE-011|PASS|full-set|154/498|154/498|58.4|
|SMOKE-012|FAIL|full-set|18/48|154/498|102.5|
|SMOKE-013|PASS|full-set|56/203|56/203|41.7|
|SMOKE-014|PASS|full-set|21/159|21/159|65.7|
|SMOKE-015|PASS|full-set|33/171|33/171|47.4|
|SMOKE-016|PASS|full-set|38/68|38/68|29.2|
|SMOKE-017|PASS|full-set|18/34|18/34|36.3|
|SMOKE-018|PASS|full-set|1/1|1/1|20.8|
|SMOKE-019|PASS|full-set|0/0|0/0|21.9|
|SMOKE-020|PASS|full-set|1/1|1/1|21.4|
|SMOKE-021|PASS|full-set|0/0|0/0|23.7|
|SMOKE-022|PASS|full-set|1/1|1/1|27.1|
|SMOKE-023|PASS|full-set|0/0|0/0|21.3|
|SMOKE-024|FAIL|full-set|12/12|41/55|29.5|
|SMOKE-025|PASS|full-set|26/58|26/58|48.9|
|SMOKE-026|PASS|full-set|26/58|26/58|34.0|
|SMOKE-027|PASS||reject|HTTP 422 invalid_operator|36.3|
|SMOKE-028|PASS||reject|HTTP 422 invalid_operator|18.6|
|SMOKE-029|PASS||reject|HTTP 422 invalid_value|16.1|
|SMOKE-030|PASS||reject|HTTP 422 invalid_value|15.3|
|SMOKE-031|PASS||reject|HTTP 422 invalid_operator|15.0|
|SMOKE-032|PASS||reject|HTTP 422 invalid_value|16.6|
|SMOKE-033|PASS||reject|HTTP 422 invalid_value|17.6|
|SMOKE-034|PASS||reject|HTTP 422 unknown_field|15.5|

</details>
