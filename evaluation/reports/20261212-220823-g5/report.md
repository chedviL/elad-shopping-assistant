# דוח הערכה — 20261212-220823-g5

- **תאריך הרצה:** 2026-12-12T22:08:23+00:00 → 2026-12-12T22:11:07+00:00
- **מערכת נבדקת:** commit `9b5ba3a79e09e78c598c1b1d1171d431aef6de1d` (ענף `evaluation-suite`); קוד ייצור זהה ל-commit: לא — ai-service/app/api/routes.py, ai-service/app/chat/audit.py, ai-service/app/chat/draft.py, ai-service/app/chat/facts.py, ai-service/app/chat/grounding.py, ai-service/app/chat/orchestrator.py, ai-service/app/chat/projection.py, ai-service/app/chat/prompt.py, ai-service/app/chat/schemas.py, ai-service/app/clients/dotnet_client.py, ai-service/app/core/config.py, ai-service/app/core/google_identity.py, ai-service/app/core/security.py, ai-service/app/main.py, backend/Shopping.Api/Authentication/InternalServiceAuthentication.cs, backend/Shopping.Api/Controllers/ConversationsController.cs, backend/Shopping.Api/Program.cs, backend/Shopping.Api/PublicApi/OwnerCookie.cs, backend/Shopping.Api/PublicApi/PublicApiOptions.cs, backend/Shopping.Api/PublicApi/PublicRateLimiting.cs, backend/Shopping.Api/Shopping.Api.csproj, backend/Shopping.Api/StartupGuards.cs, backend/Shopping.Api/appsettings.Development.json, backend/Shopping.Api/appsettings.json, backend/Shopping.Api/packages.lock.json, backend/Shopping.Application/Abstractions/IAiServiceClient.cs, backend/Shopping.Application/Conversations/AiChatContracts.cs, backend/Shopping.Application/Conversations/ConversationContracts.cs, backend/Shopping.Application/Conversations/ConversationService.cs, backend/Shopping.Application/Conversations/IConversationStore.cs, backend/Shopping.Application/Conversations/ProductImages.cs, backend/Shopping.Application/Search/Structured/Eligibility.cs, backend/Shopping.Application/Search/Structured/IntentDelta.cs, backend/Shopping.Application/Search/Structured/IntentNormalizer.cs, backend/Shopping.Application/Search/Structured/SearchFields.cs, backend/Shopping.Domain/Conversations/Conversation.cs, backend/Shopping.Domain/Conversations/ConversationMessage.cs, backend/Shopping.Infrastructure/AiService/AiServiceClient.cs, backend/Shopping.Infrastructure/AiService/GoogleIdTokenHandler.cs, backend/Shopping.Infrastructure/DependencyInjection.cs, backend/Shopping.Infrastructure/Persistence/Configurations/ConversationConfigurations.cs, backend/Shopping.Infrastructure/Persistence/ConversationStore.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.Designer.cs, backend/Shopping.Infrastructure/Persistence/Migrations/20261211092433_PublicConversations.cs, backend/Shopping.Infrastructure/Persistence/Migrations/ShoppingDbContextModelSnapshot.cs, backend/Shopping.Infrastructure/Persistence/ProductImageLookup.cs, backend/Shopping.Infrastructure/Persistence/ShoppingDbContext.cs, backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs
- **מערך ההערכה:** elad-dev@sha256:080353da40d65f8b (613 תרחישים)
- **קטלוג:** R2.2 (`13a4fedb11babcf1…`), בסיס נתונים מתכלה (Testcontainers)
- **ספק/מודל:** none — deterministic run: no LLM and no embedding calls
- **Suite:** `g5`; עומק אימות: `full`; בחירה: {"ids": ["ATTRIBUTE-001", "ATTRIBUTE-002", "ATTRIBUTE-003", "ATTRIBUTE-004", "ATTRIBUTE-005", "ATTRIBUTE-006", "ATTRIBUTE-007", "ATTRIBUTE-008", "ATTRIBUTE-009", "ATTRIBUTE-010", "ATTRIBUTE-011", "ATTRIBUTE-012", "ATTRIBUTE-013", "ATTRIBUTE-014", "ATTRIBUTE-015", "ATTRIBUTE-016", "ATTRIBUTE-017", "ATTRIBUTE-018", "ATTRIBUTE-019", "ATTRIBUTE-020", "ATTRIBUTE-021", "ATTRIBUTE-022", "ATTRIBUTE-023", "ATTRIBUTE-024", "ATTRIBUTE-025", "ATTRIBUTE-026", "ATTRIBUTE-027", "ATTRIBUTE-028", "ATTRIBUTE-029", "ATTRIBUTE-030", "ATTRIBUTE-031", "ATTRIBUTE-032", "ATTRIBUTE-033", "ATTRIBUTE-034", "ATTRIBUTE-035", "ATTRIBUTE-036", "ATTRIBUTE-037", "ATTRIBUTE-038", "ATTRIBUTE-039", "ATTRIBUTE-040", "ATTRIBUTE-041", "ATTRIBUTE-042", "ATTRIBUTE-043", "ATTRIBUTE-044", "ATTRIBUTE-045", "ATTRIBUTE-046", "ATTRIBUTE-047", "ATTRIBUTE-048", "ATTRIBUTE-049", "ATTRIBUTE-050", "ATTRIBUTE-051", "ATTRIBUTE-052", "ATTRIBUTE-053", "ATTRIBUTE-054", "ATTRIBUTE-055", "ATTRIBUTE-056", "ATTRIBUTE-057", "ATTRIBUTE-058", "ATTRIBUTE-059", "ATTRIBUTE-060", "ATTRIBUTE-061", "ATTRIBUTE-062", "ATTRIBUTE-063", "ATTRIBUTE-064", "ATTRIBUTE-065", "ATTRIBUTE-066", "ATTRIBUTE-067", "ATTRIBUTE-068", "ATTRIBUTE-069", "ATTRIBUTE-070", "ATTRIBUTE-071", "ATTRIBUTE-072", "ATTRIBUTE-073", "ATTRIBUTE-074", "ATTRIBUTE-075", "ATTRIBUTE-076", "ATTRIBUTE-077", "ATTRIBUTE-078", "ATTRIBUTE-079", "ATTRIBUTE-080", "ATTRIBUTE-081", "ATTRIBUTE-082", "ATTRIBUTE-083", "ATTRIBUTE-084", "ATTRIBUTE-085", "ATTRIBUTE-086"], "stages": ["G0", "G1", "G2", "G3", "G4", "G5"], "layers": null, "priorities": null}

## החלטה

**BLOCKED** — מחלקות חוסמות: UNTRIAGED

Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence.

## כשלים קריטיים (מוצגים לפני כל ממוצע)

|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|
|---|---|---|---|---|
|ATTRIBUTE-034|attribute|UNTRIAGED|automatic rule|product count (pre-limit): 203 vs 63; SKU count (pre-limit): 1320 vs 391; returned products/SKUs all eligible (no cross-SKU match): product stride-lab-leather-court-seam-sneaker returned but not eligible; SKU F-SNK-0001-|

## סיכום סטטוסים

|סטטוס|מספר|
|---|---|
|PASS|85|
|FAIL|1|
|ERROR|0|
|SKIPPED|0|
|NOT_IMPLEMENTED|0|

|סיווג כשלים|מספר|
|---|---|
|UNTRIAGED|1|

### לפי שכבה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|attribute|85|1|0|0|0|

### לפי Gate

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|G2|85|1|0|0|0|

### לפי חומרה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|critical|85|1|0|0|0|

## מדדים (מונה/מכנה)

|מדד|תוצאה|
|---|---|
|exactSetMatch|85/86 (98.84%)|
|exactCounts|85/86 (98.84%)|
|setCasesAcceptedByContract|86/86 (100.00%)|
|invalidInputRejected|0/0 (N/A)|
|hardConstraintViolations|1053|
|commercialFactErrors|0|
|productsPrecision(micro)|6871/7011 (98.00%)|
|productsRecall(micro)|6871/6871 (100.00%)|
|skusPrecision(micro)|42747/43676 (97.87%)|
|skusRecall(micro)|42747/42747 (100.00%)|

## זמני תגובה

היקף: server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM

- בקשות בסיס: n=86, p50=123.1 ms, p95=222.7 ms, max=572.9 ms
- בקשות מחיצה (שחזור סט מלא): n=2331, p50=32.1 ms, p95=52.6 ms

## קריאות, טוקנים ועלות

- קריאות HTTP לכלים: 2434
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

### ATTRIBUTE-034 — season contains "winter"

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **UNTRIAGED** (automatic rule)
- צפוי: `{"productCount": 63, "skuCount": 391}`
- בפועל: `{"http": 200, "status": "success", "productCount": 203, "skuCount": 1320, "undecidedProducts": 26, "returnedProducts": 24, "warnings": [], "completeProducts": 203, "completeSkus": 1320}`
- ✗ product count (pre-limit): 203 vs 63
- ✗ SKU count (pre-limit): 1320 vs 391
- ✗ returned products/SKUs all eligible (no cross-SKU match): product stride-lab-leather-court-seam-sneaker returned but not eligible; SKU F-SNK-0001-WHT-37 (stride-lab-leather-court-seam-sneaker) returned but does not satisfy a whole branch; SKU F-SNK-0001-WHT-38 (stride-lab-leather-court-seam-sneaker) returned but does not satisfy a whole branch; SKU F-SNK-0001-NVY-39 (stride-lab-leather-court-seam-sneaker) returned but does not satisfy a whole branch; SKU F-SNK-0001-NVY-41 (stride-lab-leather-court-seam-sneaker) returned but does not satisfy a whole branch
- ✗ exact product set: missing [] extra ['aravah-outdoor-approach-hiking-shoe', 'aravah-outdoor-approach-hiking-shoe-sole-line', 'aravah-outdoor-ridge-hiking-boot', 'aravah-outdoor-ridge-hiking-boot-sole-line', 'aravah-outdoor-six-panel-cap', 'aravah-outdoor-sleeve-pocket-top', 'aravah-outdoor-sleeve-pocket-top-rib-edge', 'aravah-outdoor-stitched-brim-hat']
- ✗ exact SKU set: missing [] extra ['A-BLT-0001-BRN-L', 'A-BLT-0001-BRN-M', 'A-BLT-0001-BRN-S', 'A-BLT-0001-CGN-L', 'A-BLT-0001-CGN-M', 'A-BLT-0001-CGN-S', 'A-BLT-0002-BLK-L', 'A-BLT-0002-BLK-XL']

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
|ATTRIBUTE-001|PASS|full-set|21/132|21/132|572.9|
|ATTRIBUTE-002|PASS|full-set|13/30|13/30|31.6|
|ATTRIBUTE-003|PASS|full-set|261/1584|261/1584|196.9|
|ATTRIBUTE-004|PASS|full-set|269/1686|269/1686|350.1|
|ATTRIBUTE-005|PASS|full-set|34/162|34/162|69.6|
|ATTRIBUTE-006|PASS|full-set|36/253|36/253|58.3|
|ATTRIBUTE-007|PASS|full-set|145/818|145/818|111.2|
|ATTRIBUTE-008|PASS|full-set|246/1463|246/1463|172.6|
|ATTRIBUTE-009|PASS|full-set|137/898|137/898|80.5|
|ATTRIBUTE-010|PASS|full-set|181/1071|181/1071|103.4|
|ATTRIBUTE-011|PASS|full-set|0/0|0/0|18.8|
|ATTRIBUTE-012|PASS|full-set|8/37|8/37|24.5|
|ATTRIBUTE-013|PASS|full-set|16/87|16/87|41.5|
|ATTRIBUTE-014|PASS|full-set|274/1679|274/1679|229.9|
|ATTRIBUTE-015|PASS|full-set|266/1629|266/1629|222.7|
|ATTRIBUTE-016|PASS|full-set|24/124|24/124|39.1|
|ATTRIBUTE-017|PASS|full-set|4/25|4/25|61.1|
|ATTRIBUTE-018|PASS|full-set|61/390|61/390|91.7|
|ATTRIBUTE-019|PASS|full-set|175/1125|175/1125|179.1|
|ATTRIBUTE-020|PASS|full-set|118/760|118/760|132.7|
|ATTRIBUTE-021|PASS|full-set|65/415|65/415|106.9|
|ATTRIBUTE-022|PASS|full-set|3/16|3/16|57.3|
|ATTRIBUTE-023|PASS|full-set|12/75|12/75|69.9|
|ATTRIBUTE-024|PASS|full-set|220/1248|220/1248|145.1|
|ATTRIBUTE-025|PASS|full-set|211/1189|211/1189|158.4|
|ATTRIBUTE-026|PASS|full-set|15/91|15/91|70.5|
|ATTRIBUTE-027|PASS|full-set|162/971|162/971|138.2|
|ATTRIBUTE-028|PASS|full-set|29/208|29/208|97.2|
|ATTRIBUTE-029|PASS|full-set|120/745|120/745|95.5|
|ATTRIBUTE-030|PASS|full-set|253/1508|253/1508|170.4|
|ATTRIBUTE-031|PASS|full-set|191/1179|191/1179|134.1|
|ATTRIBUTE-032|PASS|full-set|0/0|0/0|21.9|
|ATTRIBUTE-033|PASS|full-set|140/929|140/929|96.6|
|ATTRIBUTE-034|FAIL|full-set|63/391|203/1320|182.3|
|ATTRIBUTE-035|PASS|full-set|116/729|116/729|487.5|
|ATTRIBUTE-036|PASS|full-set|193/1267|193/1267|122.4|
|ATTRIBUTE-037|PASS|full-set|203/1320|203/1320|136.2|
|ATTRIBUTE-038|PASS|full-set|0/0|0/0|24.9|
|ATTRIBUTE-039|PASS|full-set|28/191|28/191|84.3|
|ATTRIBUTE-040|PASS|full-set|41/219|41/219|51.9|
|ATTRIBUTE-041|PASS|full-set|236/1469|236/1469|137.3|
|ATTRIBUTE-042|PASS|full-set|223/1441|223/1441|141.1|
|ATTRIBUTE-043|PASS|full-set|62/360|62/360|56.9|
|ATTRIBUTE-044|PASS|full-set|7/50|7/50|33.4|
|ATTRIBUTE-045|PASS|full-set|38/246|38/246|89.6|
|ATTRIBUTE-046|PASS|full-set|106/676|106/676|168.7|
|ATTRIBUTE-047|PASS|full-set|141/904|141/904|117.8|
|ATTRIBUTE-048|PASS|full-set|73/474|73/474|94.0|
|ATTRIBUTE-049|PASS|full-set|144/922|144/922|119.1|
|ATTRIBUTE-050|PASS|full-set|63/409|63/409|102.1|
|ATTRIBUTE-051|PASS|full-set|116/741|116/741|144.0|
|ATTRIBUTE-052|PASS|full-set|116/741|116/741|123.1|
|ATTRIBUTE-053|PASS|full-set|63/409|63/409|83.7|
|ATTRIBUTE-054|PASS|full-set|17/116|17/116|90.9|
|ATTRIBUTE-055|PASS|full-set|8/51|8/51|139.2|
|ATTRIBUTE-056|PASS|full-set|91/580|91/580|164.2|
|ATTRIBUTE-057|PASS|full-set|100/645|100/645|174.0|
|ATTRIBUTE-058|PASS|full-set|25/167|25/167|96.0|
|ATTRIBUTE-059|PASS|full-set|5/28|5/28|101.4|
|ATTRIBUTE-060|PASS|full-set|12/68|12/68|103.6|
|ATTRIBUTE-061|PASS|full-set|86/558|86/558|159.8|
|ATTRIBUTE-062|PASS|full-set|79/518|79/518|126.5|
|ATTRIBUTE-063|PASS|full-set|17/96|17/96|113.1|
|ATTRIBUTE-064|PASS|full-set|0/0|0/0|94.2|
|ATTRIBUTE-065|PASS|full-set|100/647|100/647|159.5|
|ATTRIBUTE-066|PASS|full-set|100/647|100/647|153.9|
|ATTRIBUTE-067|PASS|full-set|0/0|0/0|117.9|
|ATTRIBUTE-068|PASS|full-set|19/121|19/121|141.8|
|ATTRIBUTE-069|PASS|full-set|12/80|12/80|121.8|
|ATTRIBUTE-070|PASS|full-set|31/210|31/210|143.7|
|ATTRIBUTE-071|PASS|full-set|38/251|38/251|170.3|
|ATTRIBUTE-072|PASS|full-set|31/201|31/201|131.5|
|ATTRIBUTE-073|PASS|full-set|38/251|38/251|144.2|
|ATTRIBUTE-074|PASS|full-set|17/88|17/88|113.0|
|ATTRIBUTE-075|PASS|full-set|17/88|17/88|130.1|
|ATTRIBUTE-076|PASS|full-set|38/251|38/251|142.5|
|ATTRIBUTE-077|PASS|full-set|55/339|55/339|140.9|
|ATTRIBUTE-078|PASS|full-set|21/131|21/131|179.7|
|ATTRIBUTE-079|PASS|full-set|18/122|18/122|187.1|
|ATTRIBUTE-080|PASS|full-set|18/122|18/122|144.0|
|ATTRIBUTE-081|PASS|full-set|21/131|21/131|140.9|
|ATTRIBUTE-082|PASS|full-set|12/83|12/83|124.7|
|ATTRIBUTE-083|PASS|full-set|38/248|38/248|121.0|
|ATTRIBUTE-084|PASS|full-set|38/248|38/248|174.3|
|ATTRIBUTE-085|PASS|full-set|12/83|12/83|179.2|
|ATTRIBUTE-086|PASS|full-set|15/92|15/92|137.9|

</details>
