# Contract mapping — evaluation package ↔ the real system

Written for: the evaluation maintainer and the development session that fixes findings.
Verified against commit `5a27e0d` (Phase 4 G1/G2). Sources: search specification v1.1 (§6.2–6.5, §7.2, §9.1–9.3,
§13), `SearchContracts.cs`, `SearchFields.cs`, `IntentNormalizer.cs`, `Eligibility.cs`, `StructuredSearchService.cs`,
`SearchToolsController.cs`, Registry contract 2.1, release R2.2.

## 1. Data version (verified on every run by `python -m evalrunner verify`)

| Item | Package | Project | Result |
|---|---|---|---|
| Catalog | `catalog.json` sha256 `ea2d4b4a…11672` (CRLF) | `catalog-data/releases/r2.2/catalog-products-r2.2.json` sha256 `13a4fedb…4e79e` (LF), matches `MANIFEST-r2.2.json` | **Identical**: the R2.2 file with LF→CRLF hashes exactly to `ea2d4b4a…`; parsed documents are equal |
| Registry | `registry.json` (partial extract: tree, colour families, attribute types) | `catalog-data/registry/contract-2.1/catalog-registry.json` | **Identical** for all three parts (53 categories, 40 colours, 39 attribute types) |
| Visibility | oracle hides `archive` and its descendants by name | real Registry: `archive` is the only inactive category | Equivalent; the cross-check uses the real `isActive` flags |

`catalog.json` is not committed (catalog data stays out of Git); `python -I evaluation/tools/extract_package.py` or a
copy from R2.2 restores it, and the hash check above guards it.

## 2. Tools

| Package tool | Real interface | How the runner uses it now |
|---|---|---|
| `search_products` | `POST /internal/tools/search`, envelope `SearchToolRequest` with `search: SearchArguments` (lean: `branches[1..2].must[0..12]`, clause `{field, operator, values[], sourceText, unit?}`), service-token auth | G2 set cases and G1 rejection cases, sent through the real HTTP pipeline |
| `refine_search` | same endpoint, `refine: RefineArguments` (`changes[]` of `{operation add/replace/remove/expand, field, clauses, sourceText}`) + `activeSearch` | Not exercised: the only refine cases are G5 conversation cases (model state tracking). Mapping prepared: a turn `delta "color=blue"` → `{operation: "replace", field: "color", clauses: [color eq blue]}` |
| `get_products` | `POST /internal/tools/get-products`, `resolvedReferences[]` (productId/variantId resolved by Python from trusted context), `questionKind`, `variantConstraints` (color/size only) | Not exercised: the dev package has no direct get_products case; grounding/UI cases name display SKUs, which need the DB `productId`/`variantId` — the runner will map them through a search response (`sku eq`) when G5 is built, never by inventing ids |

## 3. Field mapping (package triple `[key, op, value]` → wire clause)

| Package key | Wire field | Note |
|---|---|---|
| `category` | `category` | selector with visible descendants and additional memberships (D07) |
| `product` | `product_slug` | |
| `sku` | `sku` | |
| `color` | `color` | exact SKU colour code |
| `family` | `color_family` | |
| `size` | `size` | `system:label` |
| `price` | `effective_price` | ILS decimal string; sale price when present |
| `sale` | `on_sale` | |
| `stock gte N` | `quantity eq N` | eval plan §3 "stock gte N represents quantity=N"; system normalizes to stock ≥ N of the same SKU |
| any Registry key | `attribute.<key>` | |

Values are strings (`"true"`/`"false"`, plain decimals). `sourceText` is a neutral marker and `originalMessage` is null
(the plan feeds `query` directly at G2; message → tool is G0/G4). Sorting: `sort asc|desc` → `options.sortBy
price_asc|price_desc`. `limit` is always 24 (the tool maximum); the package `limit` (3) is checked as the top-K prefix of
the system's order.

**The adapter never rewrites an operator and never drops a clause.** A case outside the contract is sent as is.

## 4. Semantics compared (package oracle vs implementation)

| Rule | Package oracle | Implementation | Same? |
|---|---|---|---|
| AND per branch on one SKU row, OR across branches | yes | yes (`EvaluateBranch` per variant) | yes |
| missing value | never matches, negation included | `Unknown` → not eligible | yes |
| effective price | sale ?? price, Decimal | `SalePrice ?? Price`, decimal | yes |
| recommendable SKU | active, stock ≥ 1 | `plausibleOnly` + availability | yes |
| category | descendants + additional, archive hidden | visible closure (every ancestor active) | yes |
| size on unsized SKU | no match | `Mismatch` | yes |
| counts | products and SKUs pre-limit | `coverage.structuredEligibleProducts/Variants` | yes |
| sort | best eligible SKU per product, price groups | representative = cheapest / most expensive eligible SKU, ties by id | yes |

## 5. Known contract gaps (cases sent unchanged; outcome classified, not hidden)

| Package usage | Spec v1.1 | Implementation | Expected classification |
|---|---|---|---|
| `in` on integer/decimal attributes (10 cases) | §9.1 numeric: `eq, neq, lt, lte, gt, gte` only | rejected `invalid_operator` | SPEC_CONFLICT (package expects a set for an operator the spec excludes) |
| `size neq` (1 case) | §7.2: "ב-P0 צבע/מידה negation כאשר קיים קוד" — size negation allowed | `SearchFields`: size `eq, in` only → rejected | BUG candidate (implementation narrower than the spec) — or the spec must be narrowed; owner decides |
| G1 "reject" inputs use package names (`stock`, `waterproof`, …) | — | mapped like §3 (`stock` → `quantity`), unknown names passed literally (`sql`) | rejection expected either way |

## 6. Statuses and classifications

Statuses: PASS, FAIL, ERROR (no evidence obtained), SKIPPED (deliberately not run, reason given), NOT_IMPLEMENTED (the
component is not in the tested commit). A FAIL is classified BUG, TEST_DEFECT, SPEC_CONFLICT, NOT_IMPLEMENTED,
DATA_VERSION_MISMATCH, or UNTRIAGED. Automatic rules: 5xx → BUG; a valid-by-spec request rejected → BUG; a request the
spec itself excludes rejected → SPEC_CONFLICT; invalid input accepted → BUG; a set difference → UNTRIAGED until a human
decision is written to `evaluation/triage.json` (case id, classification, rationale, evidence, date). Truth sets are
never edited; a corrected test keeps the original and the reason in `evaluation/overrides/`.
