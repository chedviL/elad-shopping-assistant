# דוח הערכה — 20261212-220459-g5

- **תאריך הרצה:** 2026-12-12T22:04:59+00:00 → 2026-12-12T22:06:28+00:00
- **מערכת נבדקת:** commit `9b5ba3a79e09e78c598c1b1d1171d431aef6de1d` (ענף `evaluation-suite`); קוד ייצור זהה ל-commit: לא — ai-service/app/api/routes.py, ai-service/app/chat/audit.py, ai-service/app/chat/draft.py, ai-service/app/chat/facts.py, ai-service/app/chat/grounding.py, ai-service/app/chat/orchestrator.py, ai-service/app/chat/projection.py, ai-service/app/chat/prompt.py, ai-service/app/chat/schemas.py, ai-service/app/clients/dotnet_client.py, ai-service/app/core/config.py, ai-service/app/core/google_identity.py, ai-service/app/core/security.py, ai-service/app/main.py, backend/Shopping.Api/Authentication/InternalServiceAuthentication.cs, backend/Shopping.Api/Controllers/ConversationsController.cs, backend/Shopping.Api/Program.cs, backend/Shopping.Api/PublicApi/OwnerCookie.cs, backend/Shopping.Api/PublicApi/PublicApiOptions.cs, backend/Shopping.Api/PublicApi/PublicRateLimiting.cs, backend/Shopping.Api/Shopping.Api.csproj, backend/Shopping.Api/StartupGuards.cs, backend/Shopping.Api/appsettings.Development.json, backend/Shopping.Api/appsettings.json, backend/Shopping.Api/packages.lock.json, backend/Shopping.Application/Abstractions/IAiServiceClient.cs, backend/Shopping.Application/Conversations/AiChatContracts.cs, backend/Shopping.Application/Conversations/ConversationContracts.cs, backend/Shopping.Application/Conversations/ConversationService.cs, backend/Shopping.Application/Conversations/IConversationStore.cs, backend/Shopping.Application/Conversations/ProductImages.cs, backend/Shopping.Application/Search/Structured/Eligibility.cs, backend/Shopping.Application/Search/Structured/IntentDelta.cs, backend/Shopping.Application/Search/Structured/IntentNormalizer.cs, backend/Shopping.Application/Search/Structured/SearchFields.cs, backend/Shopping.Domain/Conversations/Conversation.cs, backend/Shopping.Domain/Conversations/ConversationMessage.cs, backend/Shopping.Infrastructure/AiService/AiServiceClient.cs, backend/Shopping.Infrastructure/AiService/GoogleIdTokenHandler.cs, backend/Shopping.Infrastructure/DependencyInjection.cs, backend/Shopping.Infrastructure/Persistence/Configurations/ConversationConfigurations.cs, backend/Shopping.Infrastructure/Persistence/ConversationStore.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.Designer.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.cs, backend/Shopping.Infrastructure/Persistence/Migrations/ShoppingDbContextModelSnapshot.cs, backend/Shopping.Infrastructure/Persistence/ProductImageLookup.cs, backend/Shopping.Infrastructure/Persistence/ShoppingDbContext.cs, backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs
- **מערך ההערכה:** elad-dev@sha256:080353da40d65f8b (613 תרחישים)
- **קטלוג:** R2.2 (`13a4fedb11babcf1…`), בסיס נתונים מתכלה (Testcontainers)
- **ספק/מודל:** none — deterministic run: no LLM and no embedding calls
- **Suite:** `g5`; עומק אימות: `full`; בחירה: {"ids": null, "stages": ["G0", "G1", "G2", "G3", "G4", "G5"], "layers": ["structured-search", "smoke"], "priorities": null}

## החלטה

**BLOCKED** — מחלקות חוסמות: UNTRIAGED

Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence.

## כשלים קריטיים (מוצגים לפני כל ממוצע)

|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|
|---|---|---|---|---|
|SMOKE-012|smoke|UNTRIAGED|automatic rule|product count (pre-limit): 154 vs 18; SKU count (pre-limit): 498 vs 48; returned products/SKUs all eligible (no cross-SKU match): product stride-lab-leather-court-seam-sneaker returned but not eligible; SKU F-SNK-0001-NV|
|SMOKE-024|smoke|UNTRIAGED|automatic rule|product count (pre-limit): 41 vs 12; SKU count (pre-limit): 55 vs 12; returned products/SKUs all eligible (no cross-SKU match): product sela-classic-cotton-concealed-placket-shirt returned but not eligible; SKU M-SHR-000|
|STRUCTURED-060|structured-search|TEST_DEFECT|triage.json|expected HTTP 200: got HTTP 422 contradiction|

## סיכום סטטוסים

|סטטוס|מספר|
|---|---|
|PASS|93|
|FAIL|3|
|ERROR|0|
|SKIPPED|0|
|NOT_IMPLEMENTED|0|

|סיווג כשלים|מספר|
|---|---|
|UNTRIAGED|2|
|TEST_DEFECT|1|

### לפי שכבה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|smoke|32|2|0|0|0|
|structured-search|61|1|0|0|0|

### לפי Gate

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|G1|8|0|0|0|0|
|G2|85|3|0|0|0|

### לפי חומרה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|critical|93|3|0|0|0|

## מדדים (מונה/מכנה)

|מדד|תוצאה|
|---|---|
|exactSetMatch|85/87 (97.70%)|
|exactCounts|85/87 (97.70%)|
|setCasesAcceptedByContract|87/88 (98.86%)|
|invalidInputRejected|8/8 (100.00%)|
|hardConstraintViolations|630|
|commercialFactErrors|0|
|productsPrecision(micro)|2400/2565 (93.57%)|
|productsRecall(micro)|2400/2400 (100.00%)|
|skusPrecision(micro)|12409/12902 (96.18%)|
|skusRecall(micro)|12409/12409 (100.00%)|

## זמני תגובה

היקף: server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM

- בקשות בסיס: n=96, p50=35.9 ms, p95=127.6 ms, max=397.8 ms
- בקשות מחיצה (שחזור סט מלא): n=771, p50=30.9 ms, p95=50.2 ms

## קריאות, טוקנים ועלות

- קריאות HTTP לכלים: 884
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
|SMOKE-001|PASS|full-set|4/4|4/4|397.8|
|SMOKE-002|PASS|full-set|0/0|0/0|38.7|
|SMOKE-003|PASS|full-set|0/0|0/0|46.5|
|SMOKE-004|PASS|full-set|0/0|0/0|23.8|
|SMOKE-005|PASS|full-set|1/1|1/1|35.9|
|SMOKE-006|PASS|full-set|0/0|0/0|31.3|
|SMOKE-007|PASS|full-set|59/452|59/452|72.7|
|SMOKE-008|PASS|full-set|75/479|75/479|62.0|
|SMOKE-009|PASS|full-set|13/54|13/54|36.7|
|SMOKE-010|PASS|full-set|0/0|0/0|29.6|
|SMOKE-011|PASS|full-set|154/498|154/498|93.3|
|SMOKE-012|FAIL|full-set|18/48|154/498|52.4|
|SMOKE-013|PASS|full-set|56/203|56/203|45.5|
|SMOKE-014|PASS|full-set|21/159|21/159|81.7|
|SMOKE-015|PASS|full-set|33/171|33/171|44.5|
|SMOKE-016|PASS|full-set|38/68|38/68|29.9|
|SMOKE-017|PASS|full-set|18/34|18/34|28.3|
|SMOKE-018|PASS|full-set|1/1|1/1|20.9|
|SMOKE-019|PASS|full-set|0/0|0/0|20.4|
|SMOKE-020|PASS|full-set|1/1|1/1|24.1|
|SMOKE-021|PASS|full-set|0/0|0/0|26.2|
|SMOKE-022|PASS|full-set|1/1|1/1|29.7|
|SMOKE-023|PASS|full-set|0/0|0/0|40.3|
|SMOKE-024|FAIL|full-set|12/12|41/55|47.1|
|SMOKE-025|PASS|full-set|26/58|26/58|41.3|
|SMOKE-026|PASS|full-set|26/58|26/58|66.5|
|SMOKE-027|PASS||reject|HTTP 422 invalid_operator|61.1|
|SMOKE-028|PASS||reject|HTTP 422 invalid_operator|24.2|
|SMOKE-029|PASS||reject|HTTP 422 invalid_value|17.7|
|SMOKE-030|PASS||reject|HTTP 422 invalid_value|17.1|
|SMOKE-031|PASS||reject|HTTP 422 invalid_operator|16.7|
|SMOKE-032|PASS||reject|HTTP 422 invalid_value|18.1|
|SMOKE-033|PASS||reject|HTTP 422 invalid_value|18.5|
|SMOKE-034|PASS||reject|HTTP 422 unknown_field|20.3|
|STRUCTURED-001|PASS|full-set|179/1150|179/1150|138.9|
|STRUCTURED-002|PASS|full-set|26/167|26/167|43.5|
|STRUCTURED-003|PASS|full-set|23/143|23/143|54.8|
|STRUCTURED-004|PASS|full-set|12/79|12/79|46.0|
|STRUCTURED-005|PASS|full-set|14/90|14/90|50.5|
|STRUCTURED-006|PASS|full-set|46/291|46/291|105.5|
|STRUCTURED-007|PASS|full-set|17/111|17/111|54.1|
|STRUCTURED-008|PASS|full-set|13/77|13/77|46.8|
|STRUCTURED-009|PASS|full-set|7/42|7/42|27.9|
|STRUCTURED-010|PASS|full-set|9/61|9/61|24.8|
|STRUCTURED-011|PASS|full-set|16/107|16/107|45.2|
|STRUCTURED-012|PASS|full-set|25/163|25/163|36.7|
|STRUCTURED-013|PASS|full-set|8/51|8/51|28.4|
|STRUCTURED-014|PASS|full-set|12/80|12/80|36.6|
|STRUCTURED-015|PASS|full-set|8/51|8/51|33.0|
|STRUCTURED-016|PASS|full-set|13/83|13/83|33.2|
|STRUCTURED-017|PASS|full-set|4/27|4/27|28.3|
|STRUCTURED-018|PASS|full-set|27/215|27/215|67.2|
|STRUCTURED-019|PASS|full-set|15/123|15/123|33.4|
|STRUCTURED-020|PASS|full-set|7/57|7/57|51.6|
|STRUCTURED-021|PASS|full-set|5/35|5/35|52.9|
|STRUCTURED-022|PASS|full-set|8/62|8/62|29.4|
|STRUCTURED-023|PASS|full-set|4/29|4/29|28.7|
|STRUCTURED-024|PASS|full-set|4/33|4/33|27.0|
|STRUCTURED-025|PASS|full-set|9/66|9/66|39.8|
|STRUCTURED-026|PASS|full-set|4/30|4/30|29.4|
|STRUCTURED-027|PASS|full-set|12/87|12/87|39.7|
|STRUCTURED-028|PASS|full-set|4/28|4/28|43.4|
|STRUCTURED-029|PASS|full-set|4/33|4/33|54.3|
|STRUCTURED-030|PASS|full-set|4/26|4/26|35.2|
|STRUCTURED-031|PASS|full-set|26/58|26/58|43.1|
|STRUCTURED-032|PASS|full-set|8/18|8/18|43.0|
|STRUCTURED-033|PASS|full-set|5/7|5/7|34.6|
|STRUCTURED-034|PASS|full-set|4/11|4/11|33.7|
|STRUCTURED-035|PASS|full-set|5/13|5/13|27.4|
|STRUCTURED-036|PASS|full-set|4/10|4/10|22.9|
|STRUCTURED-037|PASS|full-set|7/15|7/15|22.0|
|STRUCTURED-038|PASS|full-set|18/56|18/56|31.6|
|STRUCTURED-039|PASS|full-set|3/10|3/10|34.3|
|STRUCTURED-040|PASS|full-set|3/6|3/6|32.7|
|STRUCTURED-041|PASS|full-set|4/23|4/23|28.9|
|STRUCTURED-042|PASS|full-set|4/9|4/9|26.7|
|STRUCTURED-043|PASS|full-set|1/1|1/1|46.6|
|STRUCTURED-044|PASS|full-set|3/7|3/7|32.3|
|STRUCTURED-045|PASS|full-set|50/279|50/279|64.4|
|STRUCTURED-046|PASS|full-set|16/109|16/109|24.2|
|STRUCTURED-047|PASS|full-set|13/81|13/81|27.9|
|STRUCTURED-048|PASS|full-set|12/61|12/61|37.0|
|STRUCTURED-049|PASS|full-set|0/0|0/0|24.1|
|STRUCTURED-050|PASS|full-set|18/33|18/33|37.8|
|STRUCTURED-051|PASS|full-set|1/2|1/2|36.4|
|STRUCTURED-052|PASS|full-set|77/155|77/155|53.8|
|STRUCTURED-053|PASS|full-set|1/3|1/3|22.0|
|STRUCTURED-054|PASS|full-set|281/1654|281/1654|127.6|
|STRUCTURED-055|PASS|full-set|244/1566|244/1566|131.1|
|STRUCTURED-056|PASS|full-set|122/334|122/334|50.3|
|STRUCTURED-057|PASS|full-set|281/1574|281/1574|146.3|
|STRUCTURED-058|PASS|full-set|0/0|0/0|26.6|
|STRUCTURED-059|PASS|full-set|1/7|1/7|39.0|
|STRUCTURED-060|FAIL||0/0|HTTP 422 contradiction|23.4|
|STRUCTURED-061|PASS|full-set|66/350|66/350|61.2|
|STRUCTURED-062|PASS|full-set|26/58|26/58|27.5|

</details>
