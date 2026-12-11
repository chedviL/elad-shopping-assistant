# G3 — test results (generated from the xUnit TRX reports)

Run: 2026-12-10, branch `phase-4-search-g0`. .NET tests ran in the SDK Linux container (`scripts/dotnet.ps1`) against
real PostgreSQL 17 + pgvector (Testcontainers), with `REQUIRE_R22_CATALOG=1` and `REQUIRE_R22_EMBEDDINGS=1` (a missing
catalog or vector file fails the run instead of skipping it). On this machine the integration suite runs in three
parts (the memory guard stops a single run that builds all R2.2 databases): everything except the two G3 classes, then
each G3 class on its own. Python: `uv run python -m pytest` — 117 passed; `ruff check` clean.

## .NET unit — total 247, passed 247, failed 0, not executed 0

G3 tests (4):

- `Passed` SemanticRankingTests.Embedding_space_is_model_dimensions_and_profile_and_a_vector_from_another_space_is_a_conflict
- `Passed` SemanticRankingTests.Query_key_binds_the_vector_to_the_exact_text_in_canonical_unicode_form
- `Passed` SemanticRankingTests.Rank_percentile_is_one_for_the_closest_zero_for_the_farthest_and_ties_share_the_average_rank
- `Passed` SemanticRankingTests.Semantic_query_is_the_residual_need_and_text_requirements_are_used_only_without_it

## .NET integration — part 1 (all classes except the two G3 classes) — total 140, passed 140, failed 0, not executed 0

## .NET integration — SemanticSearchTests (synthetic vectors, R2.2 catalog) — total 7, passed 7, failed 0, not executed 0

- `Passed` SemanticSearchTests.A_hard_text_requirement_orders_candidates_for_review_but_is_never_presented_as_met
- `Passed` SemanticSearchTests.Index_endpoints_and_prepare_speak_the_wire_contract_over_http
- `Passed` SemanticSearchTests.Mandatory_filters_apply_before_similarity_and_the_order_is_exact_cosine
- `Passed` SemanticSearchTests.Preferences_and_similarity_combine_as_0_65_S_plus_0_35_P_and_an_explicit_sort_stays_primary
- `Passed` SemanticSearchTests.Products_without_a_vector_are_kept_apart_never_scored_and_coverage_says_so
- `Passed` SemanticSearchTests.Vectors_from_another_space_or_document_version_and_misbound_query_vectors_are_rejected
- `Passed` SemanticSearchTests.Without_a_query_vector_the_structured_result_stands_and_open_discovery_is_reported_incomplete

## .NET integration — R22RealEmbeddingTests (real Gemini vectors, R2.2 catalog) — total 3, passed 3, failed 0, not executed 0

- `Passed` R22RealEmbeddingTests.Distances_are_exact_cosine_and_the_combined_set_equals_the_structured_set
- `Passed` R22RealEmbeddingTests.Retrieval_baseline_on_the_eval_set_and_real_examples
- `Passed` R22RealEmbeddingTests.The_whole_active_catalog_is_indexed_with_vectors_of_the_current_documents_and_space

## Real results

- [semantic-examples.txt](semantic-examples.txt) — the 16 eval cases replayed in-process with the real Gemini vectors (written by `R22RealEmbeddingTests`).
- The end-to-end eval over HTTP (real query embeddings, latency) run of 2026-12-10: [report.md](../../../ai-service/evals/g3_semantic/results/20261210-132736/report.md) (`summary.json`, `records.json` alongside); its numbers are also recorded in [PROGRESS.md](../../PROGRESS.md).
