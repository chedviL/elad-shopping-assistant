# EMB-01 — Embedding model comparison (planned, not run)

Written for: the project owner and whoever runs the experiment after the core is complete.

**Status:** documented only. Nothing here has run. No paid call has been made and the active index is not touched.
**Run gate (all required):** G3 (semantic/hybrid) merged and evaluated by the deterministic suite · core flow complete ·
owner approval for every paid run and for adding OpenAI / Voyage as experiment-only providers · keys present in the
local `.env` (never in Git, never logged).

## 1. Question and isolation principle

Which embedding model ranks this catalog best for Hebrew shopping needs, and at what latency and cost? In particular:
queries that describe a **human need** ("נוח ליום עבודה שלם", "מתאים לנסיעות", "סגנון לבוש") rather than a product
name.

Only the embedding model (and its documented query/document configuration) changes. Everything else is frozen and
byte-identical across configurations:

| Held constant | How |
|---|---|
| Documents | one snapshot of the G3 document builder output (`document_text`, `content_hash`, builder version) for all 300 R2.2 products, exported once, hashed; every configuration embeds exactly these bytes |
| Queries | a frozen query file (§4), hashed; same text for every model |
| Eligibility pools | for hybrid queries, the structured pool from the tested commit's search tool (the same for every model) |
| Retrieval | exact cosine over L2-normalized vectors computed in the harness (no ANN, no thresholds) |
| Ranking | pure semantic order (`S` only): no preference score, no fusion, no LLM reranking, no query rewriting |
| Labels | one frozen, independent relevance file (§5) |

The experiment runs **offline in the evaluation harness** (`evaluation/experiments/`), writing vectors to local files
(git-ignored). It never writes to `product_search_documents`, never changes `Search:Embedding`, and needs no DB
migration (the active `vector(768)` column cannot hold other dimensions anyway).

## 2. Configurations

| Id | Model | Dimensions | Query / document configuration | Purpose |
|---|---|---|---|---|
| A | `gemini-embedding-2` | 768 | current profile `task-prefix-v1` (query: `task: search result \| query: …`, document: `title: none \| text: …`) | baseline = production |
| B1 | `gemini-embedding-2` | 1536 | same profile | effect of dimensions |
| B2 | `gemini-embedding-2` | 3072 | same profile | effect of dimensions |
| B3 | `gemini-embedding-2` | 768 | no task prefixes | effect of the retrieval profile |
| B4 | `gemini-embedding-2` | 768 | alternative documented retrieval instruction (chosen from the provider docs on the run date) | prompt sensitivity |
| C1 | OpenAI `text-embedding-3-large` | native | provider default | external comparison |
| C2 | OpenAI `text-embedding-3-large` | 768 (`dimensions` parameter) | provider default | same-size comparison with A |
| D1 | Voyage `voyage-4-large` | provider default | `input_type` query / document | external comparison |
| D2 | Voyage `voyage-4-large` | 768 if offered | `input_type` query / document | same-size comparison |

Before the run, verify against each provider's current documentation and SDK (and record in the run report): exact model
id/version, supported dimensions, query/document parameters, input token limits (no document may be truncated, or the
truncation is recorded), batching limits and pricing. A configuration that is not supported is dropped, with the reason
recorded, not approximated.

Config A is checked first against production: for a sample of products, the harness vector and the vector produced by
the production `GeminiEmbedder` path must agree (cosine ≥ 0.999). Otherwise the harness does not reproduce the
current implementation and the run stops.

## 3. Two retrieval modes

1. **Open semantic:** rank all public, in-stock products (the system's base eligibility set) by similarity.
2. **Hybrid:** rank only inside the structured pool of the query (e.g. category = bags, price ≤ 250), the way the
   system uses embeddings after hard filtering (spec §11.2). This measures ordering where it matters in production.

Both modes use the same labels. Recall@10 in the hybrid mode is computed over the relevant products **inside** the pool.

## 4. Query set

Draft: `emb-01-queries.draft.json` (60 queries: the package's 17 semantic-hybrid queries + 43 new ones; 59 usable, one
excluded because an explicit price sort decides its order; 42 open, 18 hybrid). It must be
frozen, hashed and **checked by the owner for overlap with the held-out acceptance set** before labelling.

| Slice | Share | Examples |
|---|---|---|
| `need_complex` — human need, no product name (comfort over a workday, travel, dress style, occasion) | 32 (54%) | "נעליים שאפשר לעמוד בהן יום עבודה שלם", "בגדים שנוח לארוז ולא מתקמטים", "לבוש צנוע ואלגנטי לאירוע משפחתי" |
| `attribute_paraphrase` — a catalog attribute in everyday words | 8 | "מעיל שלא נרטבים בו בגשם", "נעל בלי שרוכים" |
| `product_name` — plain category/product words | 6 | "תיק גב", "משקפי שמש" |
| `hebrew_form` — slang, loanwords, spelling and morphology variants, mixed Hebrew/English | 10 (linked to base queries by `variantOf`) | "שוזים", "קפוצ'ון", "סניקרס לבנים", "running shoes לשטח" |
| paraphrase pairs — two wordings of one need (stability; field `pair`, across slices) | 5 pairs | "תיק לוויקנד" / "תיק לסוף שבוע מחוץ לבית" |
| `unsupported` — a need the catalog cannot support | 3 | "תיק שנטען מהשמש" |

Hybrid queries carry their structured pool as a package-style `query` (computed by the system's search tool, identical
for all models).

## 5. Independent relevance labels

Labels never come from any model under test and are frozen before metrics are computed.

1. **Pool:** for each query, the union of the top-20 of every configuration, plus the full structured pool for hybrid
   queries when it has ≤ 60 products (exhaustive), plus 5 random products from the same top-level category (to detect
   pool bias). Open-mode queries in small categories are labelled exhaustively within the category.
2. **Blind judging:** products are shown shuffled, without model names, ranks or scores. Two judges label each pair on
   the package rubric: 3 direct match, 2 strong partial support, 1 weak relation, 0 distractor. Evidence comes only from
   the product's own name, description and attributes (no claims the catalog does not support, e.g. medical comfort).
3. **Agreement:** weighted Cohen's κ per slice; disagreements of ≥ 2 grades are adjudicated and the rationale recorded.
   An LLM may pre-label to speed things up, but a human confirms every label; similarity scores from any tested
   model are never used as labels or shown to the judges.
4. The package's existing 32 judgments (SEMANTIC-001…008) are reused as seed labels and re-checked in the same blind
   pass.
5. The frozen label file is hashed; any later change creates a new label version and invalidates comparisons across
   versions.

## 6. Metrics

Primary (per query, then mean over queries, per mode and per slice):

- **NDCG@5:** DCG = Σ (2^grade − 1) / log2(rank + 1), divided by the ideal DCG from all judged products of the query.
- **Precision@5:** relevant (grade ≥ 2) in the top 5 / 5. Unjudged products in the top 5 count as not relevant and are
  reported (count of unjudged@5); after pooling there should be none.
- **Recall@10:** relevant (grade ≥ 2) in the top 10 / all relevant judged products of the query. Queries with no
  relevant product are N/A for recall and NDCG and reported separately (the `unsupported` slice).

Hebrew quality:

- the metrics above on the `hebrew_form` and `need_complex` slices, separately;
- **paraphrase stability:** Jaccard overlap of the top-10 between the two queries of each pair, and the NDCG gap;
- **form robustness:** for each base query with variants (slang, spelling, prefix letters ו/ה/ב/ל, gender/plural,
  Hebrew vs English term), the NDCG@5 drop from the base form.

Operations:

- **Latency:** query-embedding time per call (client side, same machine and network), 3 repetitions after 5 warm-up
  calls, p50/p95 by nearest rank, cold call reported separately; document indexing throughput (documents/second with
  each provider's documented batching); errors, retries and rate-limit responses counted.
- **Cost:** tokens as reported by each provider's usage field (or its tokenizer) × the documented rate on the run date,
  split into one-time indexing (300 documents) and per-query cost; missing usage data is "unknown", never zero.
- **Storage/operations:** vector size per product, whether the dimension fits the current schema and pgvector indexing
  limits (to verify), re-index cost of switching.

## 7. Analysis and decision rule (pre-registered before the run)

- Report every query's metrics; means with 95% bootstrap confidence intervals (10,000 resamples over queries).
- Each configuration is compared with A by a **paired** bootstrap over the same queries; a difference is claimed only
  if its interval excludes 0.
- Critical issues are listed before averages: a model that ranks a distractor first on an `unsupported` query, or loses
  more than 0.10 NDCG@5 on any slice compared with A.
- A switch away from A is recommended only if: NDCG@5 (hybrid mode) improves by ≥ 0.05 with an interval above 0, there is
  no slice regression beyond 0.05, p95 query latency stays within the proposed 4-second embedding budget (evaluation plan; a proposal, not an approved
  threshold), cost per 1,000
  queries is acceptable to the owner, and the owner approves the operational change (new provider adapter in the
  `ai-service` provider layer, keys, full re-index, possible migration). Otherwise the result is documented and A stays.

## 8. Execution and cost controls

| Item | Planned volume per configuration |
|---|---|
| Document embeddings | 300 (one per product), about 0.05–0.1 M tokens (raw catalog text is ~164 K characters; Hebrew tokenization differs by provider and is measured, not assumed) |
| Query embeddings | 59 queries × 3 repetitions = 177 calls (+5 warm-up) |
| Total, 9 configurations | ≈ 2,700 document embeddings (batched) and ≈ 1,650 query calls |

- The CLI prints this estimate and the cost computed from rates the operator provides, and stops unless `--allow-paid`
  and a call cap (`--max-calls`) are given. Configurations run one at a time, never in parallel with a development test
  run (same memory and quota rules as the deterministic suite).
- Quotas are respected: no key rotation to get around limits; on a rate limit the harness waits or stops and records it.
- A fake embedder may be used only to test the harness and is never reported as a model result.
- Only catalog data (demo, synthetic, no personal data) and the frozen queries are sent to providers.

## 9. Threats to validity

- Small catalog (300 products) and a few dozen queries: differences can be noise, hence paired intervals.
- The catalog descriptions were generated by an LLM; a model family may favour that writing style. The judged evidence
  is the same text for every model, but results may not transfer to human-written catalogs.
- Pool bias toward the tested models; mitigated by random additions, exhaustive pools where small, and the unjudged@5
  count.
- Provider models change behind stable names: pin ids, record the run date and SDK versions, re-run before any decision
  taken months later.
- Prompt/prefix design is a confound inside each provider; B3/B4 measure it for Gemini, and only documented
  configurations are used for the others.

## 10. Outputs

`evaluation/reports/emb-01-<date>/`: `results.json` (per configuration, per query, per slice; inputs' hashes; model ids;
usage; cost) and `report.md` (decision first, then critical issues, slices, latency, cost, limitations). Vectors and raw
provider responses stay in git-ignored run folders.
