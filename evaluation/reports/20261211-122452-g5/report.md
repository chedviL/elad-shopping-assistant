# דוח הערכה — 20261211-122452-g5

- **תאריך הרצה:** 2026-12-11T12:24:52+00:00 → 2026-12-11T12:32:28+00:00
- **מערכת נבדקת:** commit `2be4f8a284bc07cbed681789a4aa074c0d4efeb4` (ענף `evaluation-suite`); קוד ייצור זהה ל-commit: כן
- **מערך ההערכה:** elad-dev@sha256:080353da40d65f8b (613 תרחישים)
- **קטלוג:** R2.2 (`13a4fedb11babcf1…`), בסיס נתונים מתכלה (Testcontainers)
- **ספק/מודל:** none — deterministic run: no LLM and no embedding calls
- **Suite:** `g5`; עומק אימות: `full`; בחירה: {"ids": null, "stages": ["G0", "G1", "G2", "G3", "G4", "G5"], "layers": null, "priorities": null}

## החלטה

**BLOCKED** — מחלקות חוסמות: PRODUCT_BUG

Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence.

## כשלים קריטיים (מוצגים לפני כל ממוצע)

|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|
|---|---|---|---|---|
|ATTRIBUTE-127|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-144|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-161|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-178|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-195|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-216|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-237|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-254|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-271|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|ATTRIBUTE-288|attribute|SPEC_CONFLICT|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|STRUCTURED-055|structured-search|PRODUCT_BUG|triage.json|expected HTTP 200: got HTTP 422 invalid_operator|
|STRUCTURED-060|structured-search|TEST_DEFECT|triage.json|expected HTTP 200: got HTTP 422 contradiction|

## סיכום סטטוסים

|סטטוס|מספר|
|---|---|
|PASS|469|
|FAIL|12|
|ERROR|0|
|SKIPPED|102|
|NOT_IMPLEMENTED|1|

|סיווג כשלים|מספר|
|---|---|
|SPEC_CONFLICT|10|
|PRODUCT_BUG|1|
|TEST_DEFECT|1|

### לפי שכבה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|attribute|334|10|0|0|0|
|conversation|23|0|0|2|1|
|grounding|9|0|0|21|0|
|intent-tool|0|0|0|46|0|
|resilience-security|0|0|0|25|0|
|semantic-hybrid|9|0|0|8|0|
|smoke|34|0|0|0|0|
|structured-search|60|2|0|0|0|

### לפי Gate

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|G0|0|0|0|46|0|
|G1|47|0|0|0|0|
|G2|381|12|0|0|0|
|G3|9|0|0|8|0|
|G4|0|0|0|25|0|
|G5|32|0|0|23|1|

### לפי חומרה

||PASS|FAIL|ERROR|SKIPPED|NOT_IMPLEMENTED|
|---|---|---|---|---|---|
|critical|460|12|0|94|1|
|major|9|0|0|8|0|

## מדדים (מונה/מכנה)

|מדד|תוצאה|
|---|---|
|exactSetMatch|380/380 (100.00%)|
|exactCounts|380/380 (100.00%)|
|setCasesAcceptedByContract|380/392 (96.94%)|
|invalidInputRejected|48/48 (100.00%)|
|hardConstraintViolations|0|
|commercialFactErrors|0|
|productsPrecision(micro)|12538/12538 (100.00%)|
|productsRecall(micro)|12538/12538 (100.00%)|
|skusPrecision(micro)|71652/71652 (100.00%)|
|skusRecall(micro)|71652/71652 (100.00%)|

## זמני תגובה

היקף: server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM

- בקשות בסיס: n=449, p50=93.8 ms, p95=132.9 ms, max=262.6 ms
- בקשות מחיצה (שחזור סט מלא): n=5013, p50=21.1 ms, p95=32.3 ms

## קריאות, טוקנים ועלות

- קריאות HTTP לכלים: 5577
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
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'heel_height_cm'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (heel_height_cm in [0,7]). Spec §9.1 allows eq, neq, lt, lte, gt, gte for integer/decimal; the package expects a set for an operator the spec excludes. The system's 422 invalid_operator is correct. Same for the nine cases below.

### ATTRIBUTE-144 — weight_g in [117, 826]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 10}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for integer attribute 'weight_g'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (weight_g); see ATTRIBUTE-127.

### ATTRIBUTE-161 — capacity_liters in ["18.5", "43.1"]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 5}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'capacity_liters'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (capacity_liters); see ATTRIBUTE-127.

### ATTRIBUTE-178 — compartments in [1, 3]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 18, "skuCount": 40}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for integer attribute 'compartments'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (compartments); see ATTRIBUTE-127.

### ATTRIBUTE-195 — card_slots in [6, 12]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 5}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for integer attribute 'card_slots'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (card_slots); see ATTRIBUTE-127.

### ATTRIBUTE-216 — max_laptop_inches in [14, 16]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 5, "skuCount": 10}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'max_laptop_inches'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (max_laptop_inches); see ATTRIBUTE-127.

### ATTRIBUTE-237 — height_cm in [10, 46]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 7, "skuCount": 15}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'height_cm'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (height_cm); see ATTRIBUTE-127.

### ATTRIBUTE-254 — width_cm in ["3.0", 56]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 3, "skuCount": 14}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'width_cm'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (width_cm); see ATTRIBUTE-127.

### ATTRIBUTE-271 — depth_cm in [8, 30]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 5}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'depth_cm'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (depth_cm); see ATTRIBUTE-127.

### ATTRIBUTE-288 — length_cm in [162, 174]

- שכבה/Gate/חומרה: attribute / G2 / critical; סיווג: **SPEC_CONFLICT** (triage.json)
- צפוי: `{"productCount": 2, "skuCount": 4}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'in' is not allowed for decimal attribute 'length_cm'. Allowed: eq, neq, lt, lte, gt, gte."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: Numeric 'in' (length_cm); see ATTRIBUTE-127.

### STRUCTURED-055 — ['size', 'neq', 'footwear_eu:38']

- שכבה/Gate/חומרה: structured-search / G2 / critical; סיווג: **PRODUCT_BUG** (triage.json)
- צפוי: `{"productCount": 244, "skuCount": 1566}`
- בפועל: `{"http": 422, "errorCode": "invalid_operator", "errorPath": "search.branches[0].must[0].operator", "errorDetail": "'neq' is not allowed for size. Allowed: eq, in."}`
- ✗ expected HTTP 200: got HTTP 422 invalid_operator
- נימוק הסיווג: size neq footwear_eu:38 is rejected with invalid_operator ('Allowed: eq, in'). Search spec v1.1 §7.2 allows negation for colour and size in P0 when the SKU has a code ('ב-P0 צבע/מידה negation כאשר קיים קוד, לא על null'). The implementation (SearchFields.CoreFields: size eq/in) is narrower than the spec. The truth set (SKUs that have a size other than footwear_eu:38; unsized SKUs excluded) follows the spec's null rule. If the owner decides size negation is out of P0, the spec must say so and this becomes SPEC_CONFLICT. See findings/F-1-size-neq.md.

### STRUCTURED-060 — conflict

- שכבה/Gate/חומרה: structured-search / G2 / critical; סיווג: **TEST_DEFECT** (triage.json)
- צפוי: `{"productCount": 0, "skuCount": 0}`
- בפועל: `{"http": 422, "errorCode": "contradiction", "errorPath": "search.branches[0]", "errorDetail": "'color' cannot equal {\"kind\":\"code\",\"value\":\"black\"} and {\"kind\":\"code\",\"value\":\"white\"} at once."}`
- ✗ expected HTTP 200: got HTTP 422 contradiction
- נימוק הסיווג: The case puts color eq black AND color eq white in one branch and expects an empty set. Search spec v1.1 §7.2 requires: 'Known contradiction (… two different eq on the same scalar in AND …): return contradiction/clarify; do not convert to OR'. The system answers HTTP 422 code=contradiction path=search.branches[0], which is the specified behaviour. Proposed fix (needs owner approval, not applied): expected outcome = rejection with code contradiction; original case kept unchanged in the package.

## לא הורצו (ואינם נספרים כהצלחה)

|סטטוס|סיבה|מספר|
|---|---|---|
|NOT_IMPLEMENTED|relative-price refine (cheaper than a displayed product) is refused explicitly: not implemented|1|
|SKIPPED|turns [2] not executable (unresolved package template); the other turns passed|1|
|SKIPPED|turns [2, 3] not executable (unresolved package template); the other turns passed|1|
|SKIPPED|conversation/grounding: covered by the refine-chain and grounding runners or the live-run plan|20|
|SKIPPED|material claim: finalize rechecks items, prices, stock and typed comparisons only; an attribute claim in prose is checked only by the LLM critic (live-run plan). Finalize output recorded.|1|
|SKIPPED|intent/tool choice needs a real LLM call; paid runs need explicit approval (live-run plan)|46|
|SKIPPED|chat-level resilience/security: covered by the orchestrator fault-injection runner or the live-run plan|25|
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
|ATTRIBUTE-001|PASS|full-set|21/132|21/132|262.6|
|ATTRIBUTE-002|PASS|full-set|13/30|13/30|20.8|
|ATTRIBUTE-003|PASS|full-set|261/1584|261/1584|128.5|
|ATTRIBUTE-004|PASS|full-set|269/1686|269/1686|137.2|
|ATTRIBUTE-005|PASS|full-set|34/162|34/162|28.9|
|ATTRIBUTE-006|PASS|full-set|36/253|36/253|40.1|
|ATTRIBUTE-007|PASS|full-set|145/818|145/818|75.0|
|ATTRIBUTE-008|PASS|full-set|246/1463|246/1463|107.0|
|ATTRIBUTE-009|PASS|full-set|137/898|137/898|110.4|
|ATTRIBUTE-010|PASS|full-set|181/1071|181/1071|72.3|
|ATTRIBUTE-011|PASS|full-set|0/0|0/0|14.6|
|ATTRIBUTE-012|PASS|full-set|8/37|8/37|17.1|
|ATTRIBUTE-013|PASS|full-set|16/87|16/87|23.7|
|ATTRIBUTE-014|PASS|full-set|274/1679|274/1679|100.3|
|ATTRIBUTE-015|PASS|full-set|266/1629|266/1629|107.3|
|ATTRIBUTE-016|PASS|full-set|24/124|24/124|28.2|
|ATTRIBUTE-017|PASS|full-set|4/25|4/25|53.5|
|ATTRIBUTE-018|PASS|full-set|61/390|61/390|68.7|
|ATTRIBUTE-019|PASS|full-set|175/1125|175/1125|98.7|
|ATTRIBUTE-020|PASS|full-set|118/760|118/760|85.9|
|ATTRIBUTE-021|PASS|full-set|65/415|65/415|65.7|
|ATTRIBUTE-022|PASS|full-set|3/16|3/16|43.9|
|ATTRIBUTE-023|PASS|full-set|12/75|12/75|45.0|
|ATTRIBUTE-024|PASS|full-set|220/1248|220/1248|108.6|
|ATTRIBUTE-025|PASS|full-set|211/1189|211/1189|147.9|
|ATTRIBUTE-026|PASS|full-set|15/91|15/91|43.5|
|ATTRIBUTE-027|PASS|full-set|162/971|162/971|69.9|
|ATTRIBUTE-028|PASS|full-set|29/208|29/208|27.5|
|ATTRIBUTE-029|PASS|full-set|120/745|120/745|73.5|
|ATTRIBUTE-030|PASS|full-set|253/1508|253/1508|101.1|
|ATTRIBUTE-031|PASS|full-set|191/1179|191/1179|81.8|
|ATTRIBUTE-032|PASS|full-set|0/0|0/0|29.1|
|ATTRIBUTE-033|PASS|full-set|140/929|140/929|99.0|
|ATTRIBUTE-034|PASS|full-set|63/391|63/391|45.8|
|ATTRIBUTE-035|PASS|full-set|116/729|116/729|69.8|
|ATTRIBUTE-036|PASS|full-set|193/1267|193/1267|90.5|
|ATTRIBUTE-037|PASS|full-set|203/1320|203/1320|102.0|
|ATTRIBUTE-038|PASS|full-set|0/0|0/0|19.1|
|ATTRIBUTE-039|PASS|full-set|28/191|28/191|41.7|
|ATTRIBUTE-040|PASS|full-set|41/219|41/219|36.7|
|ATTRIBUTE-041|PASS|full-set|236/1469|236/1469|100.3|
|ATTRIBUTE-042|PASS|full-set|223/1441|223/1441|98.4|
|ATTRIBUTE-043|PASS|full-set|62/360|62/360|38.1|
|ATTRIBUTE-044|PASS|full-set|7/50|7/50|23.7|
|ATTRIBUTE-045|PASS|full-set|38/246|38/246|84.1|
|ATTRIBUTE-046|PASS|full-set|106/676|106/676|92.2|
|ATTRIBUTE-047|PASS|full-set|141/904|141/904|124.6|
|ATTRIBUTE-048|PASS|full-set|73/474|73/474|74.6|
|ATTRIBUTE-049|PASS|full-set|144/922|144/922|110.7|
|ATTRIBUTE-050|PASS|full-set|63/409|63/409|84.2|
|ATTRIBUTE-051|PASS|full-set|116/741|116/741|92.7|
|ATTRIBUTE-052|PASS|full-set|116/741|116/741|87.7|
|ATTRIBUTE-053|PASS|full-set|63/409|63/409|70.1|
|ATTRIBUTE-054|PASS|full-set|17/116|17/116|71.5|
|ATTRIBUTE-055|PASS|full-set|8/51|8/51|78.3|
|ATTRIBUTE-056|PASS|full-set|91/580|91/580|92.6|
|ATTRIBUTE-057|PASS|full-set|100/645|100/645|121.9|
|ATTRIBUTE-058|PASS|full-set|25/167|25/167|74.4|
|ATTRIBUTE-059|PASS|full-set|5/28|5/28|73.0|
|ATTRIBUTE-060|PASS|full-set|12/68|12/68|69.7|
|ATTRIBUTE-061|PASS|full-set|86/558|86/558|132.9|
|ATTRIBUTE-062|PASS|full-set|79/518|79/518|102.1|
|ATTRIBUTE-063|PASS|full-set|17/96|17/96|99.9|
|ATTRIBUTE-064|PASS|full-set|0/0|0/0|82.0|
|ATTRIBUTE-065|PASS|full-set|100/647|100/647|114.3|
|ATTRIBUTE-066|PASS|full-set|100/647|100/647|112.8|
|ATTRIBUTE-067|PASS|full-set|0/0|0/0|72.3|
|ATTRIBUTE-068|PASS|full-set|19/121|19/121|108.2|
|ATTRIBUTE-069|PASS|full-set|12/80|12/80|85.1|
|ATTRIBUTE-070|PASS|full-set|31/210|31/210|101.5|
|ATTRIBUTE-071|PASS|full-set|38/251|38/251|130.9|
|ATTRIBUTE-072|PASS|full-set|31/201|31/201|111.8|
|ATTRIBUTE-073|PASS|full-set|38/251|38/251|118.3|
|ATTRIBUTE-074|PASS|full-set|17/88|17/88|93.9|
|ATTRIBUTE-075|PASS|full-set|17/88|17/88|136.4|
|ATTRIBUTE-076|PASS|full-set|38/251|38/251|101.9|
|ATTRIBUTE-077|PASS|full-set|55/339|55/339|117.2|
|ATTRIBUTE-078|PASS|full-set|21/131|21/131|107.1|
|ATTRIBUTE-079|PASS|full-set|18/122|18/122|119.0|
|ATTRIBUTE-080|PASS|full-set|18/122|18/122|92.9|
|ATTRIBUTE-081|PASS|full-set|21/131|21/131|117.9|
|ATTRIBUTE-082|PASS|full-set|12/83|12/83|112.1|
|ATTRIBUTE-083|PASS|full-set|38/248|38/248|100.4|
|ATTRIBUTE-084|PASS|full-set|38/248|38/248|116.2|
|ATTRIBUTE-085|PASS|full-set|12/83|12/83|91.5|
|ATTRIBUTE-086|PASS|full-set|15/92|15/92|93.5|
|ATTRIBUTE-087|PASS|full-set|45/256|45/256|125.0|
|ATTRIBUTE-088|PASS|full-set|45/256|45/256|113.9|
|ATTRIBUTE-089|PASS|full-set|15/92|15/92|103.7|
|ATTRIBUTE-090|PASS|full-set|7/42|7/42|114.3|
|ATTRIBUTE-091|PASS|full-set|38/214|38/214|114.1|
|ATTRIBUTE-092|PASS|full-set|38/214|38/214|106.9|
|ATTRIBUTE-093|PASS|full-set|7/42|7/42|94.7|
|ATTRIBUTE-094|PASS|full-set|13/80|13/80|74.1|
|ATTRIBUTE-095|PASS|full-set|35/137|35/137|71.2|
|ATTRIBUTE-096|PASS|full-set|103/621|103/621|94.1|
|ATTRIBUTE-097|PASS|full-set|81/564|81/564|105.5|
|ATTRIBUTE-098|PASS|full-set|48/217|48/217|101.8|
|ATTRIBUTE-099|PASS|full-set|16/118|16/118|106.6|
|ATTRIBUTE-100|PASS|full-set|8/54|8/54|130.3|
|ATTRIBUTE-101|PASS|full-set|8/54|8/54|118.0|
|ATTRIBUTE-102|PASS|full-set|16/118|16/118|90.8|
|ATTRIBUTE-103|PASS|full-set|3/27|3/27|88.6|
|ATTRIBUTE-104|PASS|full-set|4/33|4/33|83.9|
|ATTRIBUTE-105|PASS|full-set|56/425|56/425|93.8|
|ATTRIBUTE-106|PASS|full-set|55/419|55/419|105.4|
|ATTRIBUTE-107|PASS|full-set|7/60|7/60|91.0|
|ATTRIBUTE-108|PASS|full-set|12/100|12/100|83.2|
|ATTRIBUTE-109|PASS|full-set|40/300|40/300|101.1|
|ATTRIBUTE-110|PASS|full-set|47/352|47/352|108.7|
|ATTRIBUTE-111|PASS|full-set|19/152|19/152|101.4|
|ATTRIBUTE-112|PASS|full-set|52/400|52/400|96.5|
|ATTRIBUTE-113|PASS|full-set|5/35|5/35|83.2|
|ATTRIBUTE-114|PASS|full-set|8/63|8/63|86.5|
|ATTRIBUTE-115|PASS|full-set|54/417|54/417|94.9|
|ATTRIBUTE-116|PASS|full-set|51/389|51/389|100.6|
|ATTRIBUTE-117|PASS|full-set|13/98|13/98|98.9|
|ATTRIBUTE-118|PASS|full-set|1/9|1/9|110.9|
|ATTRIBUTE-119|PASS|full-set|23/166|23/166|103.9|
|ATTRIBUTE-120|PASS|full-set|58/443|58/443|99.5|
|ATTRIBUTE-121|PASS|full-set|36/286|36/286|94.5|
|ATTRIBUTE-122|PASS|full-set|24/175|24/175|92.0|
|ATTRIBUTE-123|PASS|full-set|47/364|47/364|107.3|
|ATTRIBUTE-124|PASS|full-set|1/8|1/8|97.1|
|ATTRIBUTE-125|PASS|full-set|12/88|12/88|116.9|
|ATTRIBUTE-126|PASS|full-set|58/444|58/444|116.9|
|ATTRIBUTE-127|FAIL||48/372|HTTP 422 invalid_operator|26.9|
|ATTRIBUTE-128|PASS|full-set|0/0|0/0|73.9|
|ATTRIBUTE-129|PASS|full-set|54/411|54/411|103.1|
|ATTRIBUTE-130|PASS|full-set|58/444|58/444|132.2|
|ATTRIBUTE-131|PASS|full-set|47/364|47/364|179.6|
|ATTRIBUTE-132|PASS|full-set|56/430|56/430|111.0|
|ATTRIBUTE-133|PASS|full-set|59/452|59/452|108.9|
|ATTRIBUTE-134|PASS|full-set|59/452|59/452|178.7|
|ATTRIBUTE-135|PASS|full-set|5/41|5/41|83.1|
|ATTRIBUTE-136|PASS|full-set|1/8|1/8|77.6|
|ATTRIBUTE-137|PASS|full-set|12/88|12/88|99.4|
|ATTRIBUTE-138|PASS|full-set|3/22|3/22|72.0|
|ATTRIBUTE-139|PASS|full-set|0/0|0/0|83.7|
|ATTRIBUTE-140|PASS|full-set|1/8|1/8|95.2|
|ATTRIBUTE-141|PASS|full-set|1/2|1/2|74.1|
|ATTRIBUTE-142|PASS|full-set|84/502|84/502|144.1|
|ATTRIBUTE-143|PASS|full-set|84/508|84/508|108.3|
|ATTRIBUTE-144|FAIL||2/10|HTTP 422 invalid_operator|12.3|
|ATTRIBUTE-145|PASS|full-set|0/0|0/0|78.5|
|ATTRIBUTE-146|PASS|full-set|42/313|42/313|95.0|
|ATTRIBUTE-147|PASS|full-set|84/508|84/508|111.2|
|ATTRIBUTE-148|PASS|full-set|1/8|1/8|86.9|
|ATTRIBUTE-149|PASS|full-set|44/329|44/329|111.1|
|ATTRIBUTE-150|PASS|full-set|85/510|85/510|125.5|
|ATTRIBUTE-151|PASS|full-set|85/510|85/510|114.5|
|ATTRIBUTE-152|PASS|full-set|43/197|43/197|86.5|
|ATTRIBUTE-153|PASS|full-set|1/2|1/2|66.7|
|ATTRIBUTE-154|PASS|full-set|84/502|84/502|110.6|
|ATTRIBUTE-155|PASS|full-set|41/181|41/181|93.9|
|ATTRIBUTE-156|PASS|full-set|0/0|0/0|75.8|
|ATTRIBUTE-157|PASS|full-set|1/3|1/3|123.9|
|ATTRIBUTE-158|PASS|full-set|1/2|1/2|129.8|
|ATTRIBUTE-159|PASS|full-set|11/25|11/25|127.4|
|ATTRIBUTE-160|PASS|full-set|11/26|11/26|108.4|
|ATTRIBUTE-161|FAIL||2/5|HTTP 422 invalid_operator|14.0|
|ATTRIBUTE-162|PASS|full-set|0/0|0/0|117.0|
|ATTRIBUTE-163|PASS|full-set|5/11|5/11|102.9|
|ATTRIBUTE-164|PASS|full-set|11/26|11/26|104.7|
|ATTRIBUTE-165|PASS|full-set|1/3|1/3|101.0|
|ATTRIBUTE-166|PASS|full-set|6/13|6/13|118.2|
|ATTRIBUTE-167|PASS|full-set|12/28|12/28|116.6|
|ATTRIBUTE-168|PASS|full-set|12/28|12/28|124.7|
|ATTRIBUTE-169|PASS|full-set|7/17|7/17|109.2|
|ATTRIBUTE-170|PASS|full-set|1/2|1/2|130.8|
|ATTRIBUTE-171|PASS|full-set|11/25|11/25|116.7|
|ATTRIBUTE-172|PASS|full-set|6/15|6/15|137.6|
|ATTRIBUTE-173|PASS|full-set|0/0|0/0|118.0|
|ATTRIBUTE-174|PASS|full-set|9/21|9/21|101.9|
|ATTRIBUTE-175|PASS|full-set|9/19|9/19|113.7|
|ATTRIBUTE-176|PASS|full-set|21/46|21/46|133.4|
|ATTRIBUTE-177|PASS|full-set|21/48|21/48|108.7|
|ATTRIBUTE-178|FAIL||18/40|HTTP 422 invalid_operator|13.2|
|ATTRIBUTE-179|PASS|full-set|0/0|0/0|99.4|
|ATTRIBUTE-180|PASS|full-set|9/21|9/21|100.7|
|ATTRIBUTE-181|PASS|full-set|21/48|21/48|120.7|
|ATTRIBUTE-182|PASS|full-set|9/21|9/21|97.0|
|ATTRIBUTE-183|PASS|full-set|21/48|21/48|111.8|
|ATTRIBUTE-184|PASS|full-set|30/67|30/67|96.2|
|ATTRIBUTE-185|PASS|full-set|30/67|30/67|130.6|
|ATTRIBUTE-186|PASS|full-set|21/46|21/46|104.2|
|ATTRIBUTE-187|PASS|full-set|9/19|9/19|105.4|
|ATTRIBUTE-188|PASS|full-set|21/46|21/46|124.6|
|ATTRIBUTE-189|PASS|full-set|9/19|9/19|109.2|
|ATTRIBUTE-190|PASS|full-set|0/0|0/0|111.5|
|ATTRIBUTE-191|PASS|full-set|1/2|1/2|110.7|
|ATTRIBUTE-192|PASS|full-set|1/3|1/3|109.7|
|ATTRIBUTE-193|PASS|full-set|3/7|3/7|130.7|
|ATTRIBUTE-194|PASS|full-set|3/6|3/6|118.9|
|ATTRIBUTE-195|FAIL||2/5|HTTP 422 invalid_operator|14.4|
|ATTRIBUTE-196|PASS|full-set|0/0|0/0|117.5|
|ATTRIBUTE-197|PASS|full-set|1/2|1/2|203.1|
|ATTRIBUTE-198|PASS|full-set|3/6|3/6|124.1|
|ATTRIBUTE-199|PASS|full-set|1/2|1/2|113.4|
|ATTRIBUTE-200|PASS|full-set|3/6|3/6|99.9|
|ATTRIBUTE-201|PASS|full-set|4/9|4/9|124.8|
|ATTRIBUTE-202|PASS|full-set|4/9|4/9|122.9|
|ATTRIBUTE-203|PASS|full-set|3/7|3/7|116.6|
|ATTRIBUTE-204|PASS|full-set|1/3|1/3|106.0|
|ATTRIBUTE-205|PASS|full-set|3/7|3/7|110.5|
|ATTRIBUTE-206|PASS|full-set|1/3|1/3|148.5|
|ATTRIBUTE-207|PASS|full-set|0/0|0/0|121.5|
|ATTRIBUTE-208|PASS|full-set|7/15|7/15|141.7|
|ATTRIBUTE-209|PASS|full-set|3/7|3/7|136.2|
|ATTRIBUTE-210|PASS|full-set|3/7|3/7|100.5|
|ATTRIBUTE-211|PASS|full-set|7/15|7/15|130.0|
|ATTRIBUTE-212|PASS|full-set|1/2|1/2|115.2|
|ATTRIBUTE-213|PASS|full-set|4/8|4/8|101.9|
|ATTRIBUTE-214|PASS|full-set|6/13|6/13|101.0|
|ATTRIBUTE-215|PASS|full-set|3/7|3/7|141.1|
|ATTRIBUTE-216|FAIL||5/10|HTTP 422 invalid_operator|17.4|
|ATTRIBUTE-217|PASS|full-set|0/0|0/0|124.1|
|ATTRIBUTE-218|PASS|full-set|1/2|1/2|113.8|
|ATTRIBUTE-219|PASS|full-set|3/7|3/7|110.8|
|ATTRIBUTE-220|PASS|full-set|1/2|1/2|121.5|
|ATTRIBUTE-221|PASS|full-set|3/7|3/7|109.3|
|ATTRIBUTE-222|PASS|full-set|7/15|7/15|94.7|
|ATTRIBUTE-223|PASS|full-set|7/15|7/15|109.3|
|ATTRIBUTE-224|PASS|full-set|6/13|6/13|129.2|
|ATTRIBUTE-225|PASS|full-set|4/8|4/8|117.7|
|ATTRIBUTE-226|PASS|full-set|6/13|6/13|117.8|
|ATTRIBUTE-227|PASS|full-set|4/8|4/8|99.5|
|ATTRIBUTE-228|PASS|full-set|0/0|0/0|117.4|
|ATTRIBUTE-229|PASS|full-set|18/43|18/43|109.0|
|ATTRIBUTE-230|PASS|full-set|8/15|8/15|107.8|
|ATTRIBUTE-231|PASS|full-set|8/15|8/15|94.8|
|ATTRIBUTE-232|PASS|full-set|18/43|18/43|110.4|
|ATTRIBUTE-233|PASS|full-set|4/9|4/9|96.3|
|ATTRIBUTE-234|PASS|full-set|3/6|3/6|96.2|
|ATTRIBUTE-235|PASS|full-set|26/58|26/58|103.0|
|ATTRIBUTE-236|PASS|full-set|27/61|27/61|123.3|
|ATTRIBUTE-237|FAIL||7/15|HTTP 422 invalid_operator|11.6|
|ATTRIBUTE-238|PASS|full-set|0/0|0/0|108.8|
|ATTRIBUTE-239|PASS|full-set|16/34|16/34|139.0|
|ATTRIBUTE-240|PASS|full-set|27/61|27/61|107.8|
|ATTRIBUTE-241|PASS|full-set|4/9|4/9|113.3|
|ATTRIBUTE-242|PASS|full-set|18/39|18/39|123.4|
|ATTRIBUTE-243|PASS|full-set|30/67|30/67|122.2|
|ATTRIBUTE-244|PASS|full-set|30/67|30/67|105.8|
|ATTRIBUTE-245|PASS|full-set|14/33|14/33|113.7|
|ATTRIBUTE-246|PASS|full-set|3/6|3/6|99.2|
|ATTRIBUTE-247|PASS|full-set|26/58|26/58|99.0|
|ATTRIBUTE-248|PASS|full-set|12/28|12/28|121.2|
|ATTRIBUTE-249|PASS|full-set|0/0|0/0|127.6|
|ATTRIBUTE-250|PASS|full-set|2/12|2/12|111.1|
|ATTRIBUTE-251|PASS|full-set|1/2|1/2|108.2|
|ATTRIBUTE-252|PASS|full-set|35/84|35/84|119.0|
|ATTRIBUTE-253|PASS|full-set|36/94|36/94|116.4|
|ATTRIBUTE-254|FAIL||3/14|HTTP 422 invalid_operator|14.6|
|ATTRIBUTE-255|PASS|full-set|0/0|0/0|99.4|
|ATTRIBUTE-256|PASS|full-set|18/52|18/52|116.1|
|ATTRIBUTE-257|PASS|full-set|36/94|36/94|98.6|
|ATTRIBUTE-258|PASS|full-set|2/12|2/12|102.5|
|ATTRIBUTE-259|PASS|full-set|22/61|22/61|120.2|
|ATTRIBUTE-260|PASS|full-set|37/96|37/96|134.8|
|ATTRIBUTE-261|PASS|full-set|37/96|37/96|107.4|
|ATTRIBUTE-262|PASS|full-set|19/44|19/44|109.5|
|ATTRIBUTE-263|PASS|full-set|1/2|1/2|91.1|
|ATTRIBUTE-264|PASS|full-set|35/84|35/84|124.4|
|ATTRIBUTE-265|PASS|full-set|15/35|15/35|125.4|
|ATTRIBUTE-266|PASS|full-set|0/0|0/0|114.0|
|ATTRIBUTE-267|PASS|full-set|1/3|1/3|134.6|
|ATTRIBUTE-268|PASS|full-set|1/2|1/2|117.5|
|ATTRIBUTE-269|PASS|full-set|25/55|25/55|115.6|
|ATTRIBUTE-270|PASS|full-set|25/56|25/56|115.8|
|ATTRIBUTE-271|FAIL||2/5|HTTP 422 invalid_operator|13.9|
|ATTRIBUTE-272|PASS|full-set|0/0|0/0|116.3|
|ATTRIBUTE-273|PASS|full-set|13/27|13/27|105.0|
|ATTRIBUTE-274|PASS|full-set|25/56|25/56|120.1|
|ATTRIBUTE-275|PASS|full-set|1/3|1/3|93.2|
|ATTRIBUTE-276|PASS|full-set|14/30|14/30|100.6|
|ATTRIBUTE-277|PASS|full-set|26/58|26/58|100.7|
|ATTRIBUTE-278|PASS|full-set|26/58|26/58|116.0|
|ATTRIBUTE-279|PASS|full-set|13/31|13/31|116.3|
|ATTRIBUTE-280|PASS|full-set|1/2|1/2|110.4|
|ATTRIBUTE-281|PASS|full-set|25/55|25/55|111.8|
|ATTRIBUTE-282|PASS|full-set|12/28|12/28|100.4|
|ATTRIBUTE-283|PASS|full-set|0/0|0/0|101.2|
|ATTRIBUTE-284|PASS|full-set|1/2|1/2|103.3|
|ATTRIBUTE-285|PASS|full-set|1/2|1/2|140.8|
|ATTRIBUTE-286|PASS|full-set|2/4|2/4|140.7|
|ATTRIBUTE-287|PASS|full-set|2/4|2/4|140.0|
|ATTRIBUTE-288|FAIL||2/4|HTTP 422 invalid_operator|21.9|
|ATTRIBUTE-289|PASS|full-set|0/0|0/0|106.5|
|ATTRIBUTE-290|PASS|full-set|1/2|1/2|111.4|
|ATTRIBUTE-291|PASS|full-set|2/4|2/4|136.0|
|ATTRIBUTE-292|PASS|full-set|1/2|1/2|107.8|
|ATTRIBUTE-293|PASS|full-set|2/4|2/4|109.6|
|ATTRIBUTE-294|PASS|full-set|3/6|3/6|123.6|
|ATTRIBUTE-295|PASS|full-set|3/6|3/6|147.8|
|ATTRIBUTE-296|PASS|full-set|2/4|2/4|110.3|
|ATTRIBUTE-297|PASS|full-set|1/2|1/2|117.5|
|ATTRIBUTE-298|PASS|full-set|2/4|2/4|109.9|
|ATTRIBUTE-299|PASS|full-set|1/2|1/2|116.3|
|ATTRIBUTE-300|PASS|full-set|0/0|0/0|126.7|
|ATTRIBUTE-301|PASS|full-set|2/5|2/5|103.2|
|ATTRIBUTE-302|PASS|full-set|0/0|0/0|103.1|
|ATTRIBUTE-303|PASS|full-set|0/0|0/0|108.2|
|ATTRIBUTE-304|PASS|full-set|2/5|2/5|109.8|
|ATTRIBUTE-305|PASS||reject|HTTP 422 unsupported_requirement|16.0|
|ATTRIBUTE-306|PASS||reject|HTTP 422 invalid_operator|14.2|
|ATTRIBUTE-307|PASS||reject|HTTP 422 invalid_operator|13.8|
|ATTRIBUTE-308|PASS||reject|HTTP 422 invalid_operator|14.5|
|ATTRIBUTE-309|PASS||reject|HTTP 422 invalid_operator|13.6|
|ATTRIBUTE-310|PASS||reject|HTTP 422 invalid_operator|13.2|
|ATTRIBUTE-311|PASS||reject|HTTP 422 invalid_operator|11.9|
|ATTRIBUTE-312|PASS||reject|HTTP 422 invalid_operator|10.9|
|ATTRIBUTE-313|PASS||reject|HTTP 422 invalid_operator|11.8|
|ATTRIBUTE-314|PASS||reject|HTTP 422 invalid_operator|11.0|
|ATTRIBUTE-315|PASS||reject|HTTP 422 invalid_operator|13.3|
|ATTRIBUTE-316|PASS||reject|HTTP 422 invalid_operator|13.5|
|ATTRIBUTE-317|PASS||reject|HTTP 422 invalid_operator|13.7|
|ATTRIBUTE-318|PASS||reject|HTTP 422 invalid_operator|13.9|
|ATTRIBUTE-319|PASS||reject|HTTP 422 invalid_operator|12.8|
|ATTRIBUTE-320|PASS||reject|HTTP 422 invalid_operator|13.4|
|ATTRIBUTE-321|PASS||reject|HTTP 422 invalid_operator|13.1|
|ATTRIBUTE-322|PASS||reject|HTTP 422 invalid_operator|13.0|
|ATTRIBUTE-323|PASS||reject|HTTP 422 invalid_operator|12.4|
|ATTRIBUTE-324|PASS||reject|HTTP 422 invalid_operator|11.7|
|ATTRIBUTE-325|PASS||reject|HTTP 422 invalid_operator|13.0|
|ATTRIBUTE-326|PASS||reject|HTTP 422 invalid_operator|11.9|
|ATTRIBUTE-327|PASS||reject|HTTP 422 invalid_operator|12.7|
|ATTRIBUTE-328|PASS||reject|HTTP 422 invalid_operator|13.0|
|ATTRIBUTE-329|PASS||reject|HTTP 422 invalid_operator|13.9|
|ATTRIBUTE-330|PASS||reject|HTTP 422 invalid_operator|13.6|
|ATTRIBUTE-331|PASS||reject|HTTP 422 invalid_operator|13.6|
|ATTRIBUTE-332|PASS||reject|HTTP 422 invalid_operator|13.9|
|ATTRIBUTE-333|PASS||reject|HTTP 422 invalid_operator|13.4|
|ATTRIBUTE-334|PASS||reject|HTTP 422 invalid_operator|12.7|
|ATTRIBUTE-335|PASS||reject|HTTP 422 invalid_operator|11.7|
|ATTRIBUTE-336|PASS||reject|HTTP 422 invalid_operator|11.5|
|ATTRIBUTE-337|PASS||reject|HTTP 422 invalid_operator|12.5|
|ATTRIBUTE-338|PASS||reject|HTTP 422 invalid_operator|12.8|
|ATTRIBUTE-339|PASS||reject|HTTP 422 invalid_operator|12.0|
|ATTRIBUTE-340|PASS||reject|HTTP 422 invalid_operator|13.2|
|ATTRIBUTE-341|PASS||reject|HTTP 422 invalid_operator|12.8|
|ATTRIBUTE-342|PASS||reject|HTTP 422 invalid_operator|12.8|
|ATTRIBUTE-343|PASS||reject|HTTP 422 invalid_operator|11.3|
|ATTRIBUTE-344|PASS||reject|HTTP 422 unsupported_requirement|11.8|
|CONVERSATION-001|PASS||reject|||
|CONVERSATION-002|PASS||reject|||
|CONVERSATION-003|PASS||reject|||
|CONVERSATION-004|PASS||reject|||
|CONVERSATION-005|PASS||reject|||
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
|CONVERSATION-020|PASS||reject|||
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
|SEMANTIC-009|PASS|full-set|7/15|7/15|21.6|
|SEMANTIC-010|PASS|full-set|7/15|7/15|21.6|
|SEMANTIC-011|PASS|full-set|26/58|26/58|31.1|
|SEMANTIC-012|PASS|full-set|26/58|26/58|22.6|
|SEMANTIC-013|PASS|full-set|59/452|59/452|46.4|
|SEMANTIC-014|PASS|full-set|59/452|59/452|54.2|
|SEMANTIC-015|PASS|full-set|26/58|26/58|27.6|
|SEMANTIC-016|PASS|full-set|26/58|26/58|21.5|
|SEMANTIC-017|PASS|full-set|26/58|26/58|24.1|
|SMOKE-001|PASS|full-set|4/4|4/4|23.6|
|SMOKE-002|PASS|full-set|0/0|0/0|15.4|
|SMOKE-003|PASS|full-set|0/0|0/0|14.7|
|SMOKE-004|PASS|full-set|0/0|0/0|15.2|
|SMOKE-005|PASS|full-set|1/1|1/1|15.0|
|SMOKE-006|PASS|full-set|0/0|0/0|15.3|
|SMOKE-007|PASS|full-set|59/452|59/452|43.4|
|SMOKE-008|PASS|full-set|75/479|75/479|50.1|
|SMOKE-009|PASS|full-set|13/54|13/54|21.9|
|SMOKE-010|PASS|full-set|0/0|0/0|16.4|
|SMOKE-011|PASS|full-set|154/498|154/498|48.0|
|SMOKE-012|PASS|full-set|18/48|18/48|23.6|
|SMOKE-013|PASS|full-set|56/203|56/203|31.5|
|SMOKE-014|PASS|full-set|21/159|21/159|49.0|
|SMOKE-015|PASS|full-set|33/171|33/171|25.9|
|SMOKE-016|PASS|full-set|38/68|38/68|24.3|
|SMOKE-017|PASS|full-set|18/34|18/34|24.0|
|SMOKE-018|PASS|full-set|1/1|1/1|17.5|
|SMOKE-019|PASS|full-set|0/0|0/0|17.0|
|SMOKE-020|PASS|full-set|1/1|1/1|16.7|
|SMOKE-021|PASS|full-set|0/0|0/0|17.3|
|SMOKE-022|PASS|full-set|1/1|1/1|20.1|
|SMOKE-023|PASS|full-set|0/0|0/0|17.6|
|SMOKE-024|PASS|full-set|12/12|12/12|22.9|
|SMOKE-025|PASS|full-set|26/58|26/58|25.0|
|SMOKE-026|PASS|full-set|26/58|26/58|25.7|
|SMOKE-027|PASS||reject|HTTP 422 invalid_operator|12.7|
|SMOKE-028|PASS||reject|HTTP 422 invalid_operator|11.2|
|SMOKE-029|PASS||reject|HTTP 422 invalid_value|12.4|
|SMOKE-030|PASS||reject|HTTP 422 invalid_value|12.7|
|SMOKE-031|PASS||reject|HTTP 422 invalid_operator|14.1|
|SMOKE-032|PASS||reject|HTTP 422 invalid_value|12.2|
|SMOKE-033|PASS||reject|HTTP 422 invalid_value|15.0|
|SMOKE-034|PASS||reject|HTTP 422 unknown_field|12.0|
|STRUCTURED-001|PASS|full-set|179/1150|179/1150|90.9|
|STRUCTURED-002|PASS|full-set|26/167|26/167|33.2|
|STRUCTURED-003|PASS|full-set|23/143|23/143|30.4|
|STRUCTURED-004|PASS|full-set|12/79|12/79|23.5|
|STRUCTURED-005|PASS|full-set|14/90|14/90|25.5|
|STRUCTURED-006|PASS|full-set|46/291|46/291|35.3|
|STRUCTURED-007|PASS|full-set|17/111|17/111|26.4|
|STRUCTURED-008|PASS|full-set|13/77|13/77|29.3|
|STRUCTURED-009|PASS|full-set|7/42|7/42|21.5|
|STRUCTURED-010|PASS|full-set|9/61|9/61|20.1|
|STRUCTURED-011|PASS|full-set|16/107|16/107|24.0|
|STRUCTURED-012|PASS|full-set|25/163|25/163|30.7|
|STRUCTURED-013|PASS|full-set|8/51|8/51|19.6|
|STRUCTURED-014|PASS|full-set|12/80|12/80|25.6|
|STRUCTURED-015|PASS|full-set|8/51|8/51|25.9|
|STRUCTURED-016|PASS|full-set|13/83|13/83|23.1|
|STRUCTURED-017|PASS|full-set|4/27|4/27|18.9|
|STRUCTURED-018|PASS|full-set|27/215|27/215|31.4|
|STRUCTURED-019|PASS|full-set|15/123|15/123|32.5|
|STRUCTURED-020|PASS|full-set|7/57|7/57|23.1|
|STRUCTURED-021|PASS|full-set|5/35|5/35|22.9|
|STRUCTURED-022|PASS|full-set|8/62|8/62|22.1|
|STRUCTURED-023|PASS|full-set|4/29|4/29|20.7|
|STRUCTURED-024|PASS|full-set|4/33|4/33|28.6|
|STRUCTURED-025|PASS|full-set|9/66|9/66|22.2|
|STRUCTURED-026|PASS|full-set|4/30|4/30|21.1|
|STRUCTURED-027|PASS|full-set|12/87|12/87|28.7|
|STRUCTURED-028|PASS|full-set|4/28|4/28|20.7|
|STRUCTURED-029|PASS|full-set|4/33|4/33|19.4|
|STRUCTURED-030|PASS|full-set|4/26|4/26|19.0|
|STRUCTURED-031|PASS|full-set|26/58|26/58|20.0|
|STRUCTURED-032|PASS|full-set|8/18|8/18|18.6|
|STRUCTURED-033|PASS|full-set|5/7|5/7|15.6|
|STRUCTURED-034|PASS|full-set|4/11|4/11|15.9|
|STRUCTURED-035|PASS|full-set|5/13|5/13|18.5|
|STRUCTURED-036|PASS|full-set|4/10|4/10|17.8|
|STRUCTURED-037|PASS|full-set|7/15|7/15|17.8|
|STRUCTURED-038|PASS|full-set|18/56|18/56|21.0|
|STRUCTURED-039|PASS|full-set|3/10|3/10|15.5|
|STRUCTURED-040|PASS|full-set|3/6|3/6|15.7|
|STRUCTURED-041|PASS|full-set|4/23|4/23|17.8|
|STRUCTURED-042|PASS|full-set|4/9|4/9|16.4|
|STRUCTURED-043|PASS|full-set|1/1|1/1|15.2|
|STRUCTURED-044|PASS|full-set|3/7|3/7|19.0|
|STRUCTURED-045|PASS|full-set|50/279|50/279|49.1|
|STRUCTURED-046|PASS|full-set|16/109|16/109|31.6|
|STRUCTURED-047|PASS|full-set|13/81|13/81|26.2|
|STRUCTURED-048|PASS|full-set|12/61|12/61|33.4|
|STRUCTURED-049|PASS|full-set|0/0|0/0|18.8|
|STRUCTURED-050|PASS|full-set|18/33|18/33|22.3|
|STRUCTURED-051|PASS|full-set|1/2|1/2|17.2|
|STRUCTURED-052|PASS|full-set|77/155|77/155|27.5|
|STRUCTURED-053|PASS|full-set|1/3|1/3|18.0|
|STRUCTURED-054|PASS|full-set|281/1654|281/1654|105.2|
|STRUCTURED-055|FAIL||244/1566|HTTP 422 invalid_operator|11.7|
|STRUCTURED-056|PASS|full-set|122/334|122/334|35.9|
|STRUCTURED-057|PASS|full-set|281/1574|281/1574|124.9|
|STRUCTURED-058|PASS|full-set|0/0|0/0|18.4|
|STRUCTURED-059|PASS|full-set|1/7|1/7|15.9|
|STRUCTURED-060|FAIL||0/0|HTTP 422 contradiction|17.7|
|STRUCTURED-061|PASS|full-set|66/350|66/350|37.9|
|STRUCTURED-062|PASS|full-set|26/58|26/58|23.2|

</details>
