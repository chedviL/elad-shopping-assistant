# G1/G2 — test results (generated from the xUnit TRX reports)

Run: 2026-12-10, branch `phase-4-search-g0`. .NET tests ran in the SDK Linux container (`scripts/dotnet.ps1`) against
real PostgreSQL 17 + pgvector (Testcontainers); the R2.2 suite imported the real release through `CatalogImportService`
with `REQUIRE_R22_CATALOG=1` (a missing catalog fails the run instead of skipping it).

## .NET unit — total 243, passed 243, failed 0, not executed 0

Search tests (97):

- `Passed` EligibilityAndDeltaTests.Boolean_attribute_follows_the_three_valued_table(op: "eq", value: "false", json: "{\"waterproof\": false}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.Boolean_attribute_follows_the_three_valued_table(op: "eq", value: "false", json: "{}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Boolean_attribute_follows_the_three_valued_table(op: "eq", value: "true", json: "{\"waterproof\": \"yes\"}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Boolean_attribute_follows_the_three_valued_table(op: "eq", value: "true", json: "{\"waterproof\": false}", expected: "contradicted")
- `Passed` EligibilityAndDeltaTests.Boolean_attribute_follows_the_three_valued_table(op: "eq", value: "true", json: "{\"waterproof\": null}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Boolean_attribute_follows_the_three_valued_table(op: "eq", value: "true", json: "{\"waterproof\": true}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.Boolean_attribute_follows_the_three_valued_table(op: "eq", value: "true", json: "{}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Boolean_attribute_follows_the_three_valued_table(op: "neq", value: "true", json: "{}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Branch_combination_is_kleene_and_text_is_left_pending
- `Passed` EligibilityAndDeltaTests.Category_selector_includes_visible_descendants_and_additional_memberships_only
- `Passed` EligibilityAndDeltaTests.Deltas_never_fail_silently
- `Passed` EligibilityAndDeltaTests.Laptop_capability(json: "{\"laptop_compartment\": false, \"max_laptop_inches\":"···, expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Laptop_capability(json: "{\"laptop_compartment\": false}", expected: "contradicted")
- `Passed` EligibilityAndDeltaTests.Laptop_capability(json: "{\"laptop_compartment\": true, \"max_laptop_inches\": "···, expected: "contradicted")
- `Passed` EligibilityAndDeltaTests.Laptop_capability(json: "{\"laptop_compartment\": true, \"max_laptop_inches\": "···, expected: "verified")
- `Passed` EligibilityAndDeltaTests.Laptop_capability(json: "{\"laptop_compartment\": true}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Laptop_capability(json: "{}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Light_rain_capability(json: "{\"water_resistant\": true}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.Light_rain_capability(json: "{\"waterproof\": false, \"water_resistant\": false}", expected: "contradicted")
- `Passed` EligibilityAndDeltaTests.Light_rain_capability(json: "{\"waterproof\": false, \"water_resistant\": true}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.Light_rain_capability(json: "{\"waterproof\": false}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Light_rain_capability(json: "{\"waterproof\": true, \"water_resistant\": false}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Light_rain_capability(json: "{\"waterproof\": true}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.List_attribute_missing_is_unknown_for_both_polarities(op: "contains", json: "{\"season\": [\"summer\"]}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.List_attribute_missing_is_unknown_for_both_polarities(op: "contains", json: "{\"season\": [\"winter\"]}", expected: "contradicted")
- `Passed` EligibilityAndDeltaTests.List_attribute_missing_is_unknown_for_both_polarities(op: "contains", json: "{}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.List_attribute_missing_is_unknown_for_both_polarities(op: "not_contains", json: "{\"season\": [\"winter\"]}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.List_attribute_missing_is_unknown_for_both_polarities(op: "not_contains", json: "{}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Numeric_comparison_is_exact(json: "{\"weight_g\": \"500\"}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Numeric_comparison_is_exact(json: "{\"weight_g\": 500.5}", expected: "contradicted")
- `Passed` EligibilityAndDeltaTests.Numeric_comparison_is_exact(json: "{\"weight_g\": 500}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.Preferences_are_replaced_by_field_identity
- `Passed` EligibilityAndDeltaTests.Replace_add_remove_and_expand_change_only_the_named_field
- `Passed` EligibilityAndDeltaTests.Schema_snapshot_publishes_visible_categories_and_registry_driven_fields
- `Passed` EligibilityAndDeltaTests.Season_capability(json: "{\"season\": [\"all_season\"]}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.Season_capability(json: "{\"season\": [\"summer\", \"spring\"]}", expected: "verified")
- `Passed` EligibilityAndDeltaTests.Season_capability(json: "{\"season\": [\"winter\"]}", expected: "contradicted")
- `Passed` EligibilityAndDeltaTests.Season_capability(json: "{}", expected: "unknown")
- `Passed` EligibilityAndDeltaTests.Sku_facts_are_judged_on_the_same_variant
- `Passed` IntentNormalizerTests.Branch_limits_follow_the_bounded_dnf
- `Passed` IntentNormalizerTests.Capabilities_are_derived_and_fail_closed
- `Passed` IntentNormalizerTests.Every_condition_must_quote_the_customer_unless_inherited
- `Passed` IntentNormalizerTests.Exact_duplicates_collapse_and_nothing_else_is_dropped
- `Passed` IntentNormalizerTests.Fingerprint_ignores_clause_and_branch_order_but_not_values
- `Passed` IntentNormalizerTests.Known_contradictions_in_one_branch_are_rejected_not_turned_into_or(f1: "attribute.waterproof", o1: "eq", v1: "true", f2: "attribute.waterproof", o2: "eq", v2: "false")
- `Passed` IntentNormalizerTests.Known_contradictions_in_one_branch_are_rejected_not_turned_into_or(f1: "attribute.weight_g", o1: "lt", v1: "500", f2: "attribute.weight_g", o2: "gte", v2: "500")
- `Passed` IntentNormalizerTests.Known_contradictions_in_one_branch_are_rejected_not_turned_into_or(f1: "color", o1: "eq", v1: "black", f2: "color", o2: "eq", v2: "white")
- `Passed` IntentNormalizerTests.Known_contradictions_in_one_branch_are_rejected_not_turned_into_or(f1: "color", o1: "eq", v1: "black", f2: "color", o2: "neq", v2: "black")
- `Passed` IntentNormalizerTests.Known_contradictions_in_one_branch_are_rejected_not_turned_into_or(f1: "effective_price", o1: "gt", v1: "300", f2: "effective_price", o2: "lte", v2: "300")
- `Passed` IntentNormalizerTests.Known_contradictions_in_one_branch_are_rejected_not_turned_into_or(f1: "effective_price", o1: "gte", v1: "400", f2: "effective_price", o2: "lte", v2: "300")
- `Passed` IntentNormalizerTests.Lower_and_higher_are_preferences_only_and_need_a_numeric_field
- `Passed` IntentNormalizerTests.Not_filterable_attribute_is_unsupported_not_ignored
- `Passed` IntentNormalizerTests.Operators_outside_the_matrix_are_rejected(field: "attribute.material", op: "contains", value: "leather")
- `Passed` IntentNormalizerTests.Operators_outside_the_matrix_are_rejected(field: "attribute.season", op: "eq", value: "summer")
- `Passed` IntentNormalizerTests.Operators_outside_the_matrix_are_rejected(field: "attribute.waterproof", op: "gte", value: "true")
- `Passed` IntentNormalizerTests.Operators_outside_the_matrix_are_rejected(field: "category", op: "neq", value: "bags")
- `Passed` IntentNormalizerTests.Operators_outside_the_matrix_are_rejected(field: "effective_price", op: "in", value: "100")
- `Passed` IntentNormalizerTests.Operators_outside_the_matrix_are_rejected(field: "text", op: "eq", value: "נוח")
- `Passed` IntentNormalizerTests.Price_bounds_keep_exact_values_and_currency_is_ils_only
- `Passed` IntentNormalizerTests.Prices_are_exact_non_negative_decimals_with_at_most_two_places(value: "1,000")
- `Passed` IntentNormalizerTests.Prices_are_exact_non_negative_decimals_with_at_most_two_places(value: "300.001")
- `Passed` IntentNormalizerTests.Prices_are_exact_non_negative_decimals_with_at_most_two_places(value: "3e2")
- `Passed` IntentNormalizerTests.Prices_are_exact_non_negative_decimals_with_at_most_two_places(value: "-5")
- `Passed` IntentNormalizerTests.Prices_are_exact_non_negative_decimals_with_at_most_two_places(value: "abc")
- `Passed` IntentNormalizerTests.Quantity_becomes_stock_of_the_same_sku
- `Passed` IntentNormalizerTests.Same_bound_inclusive_is_not_a_contradiction_and_two_categories_are_allowed
- `Passed` IntentNormalizerTests.Sizes_need_their_system_and_an_uncarried_label_is_valid_input
- `Passed` IntentNormalizerTests.Sort_options_are_validated_against_the_registry
- `Passed` IntentNormalizerTests.Spec_example_bag_black_leather_up_to_300_becomes_typed_requirements_with_derived_scope
- `Passed` IntentNormalizerTests.Typed_values_serialize_with_decimal_strings_and_size_objects
- `Passed` IntentNormalizerTests.Units_convert_exactly_to_the_attribute_unit
- `Passed` IntentNormalizerTests.Unknown_fields_and_codes_are_rejected_never_dropped(field: "attribute.brand", op: "eq", value: "x", code: "unknown_field")
- `Passed` IntentNormalizerTests.Unknown_fields_and_codes_are_rejected_never_dropped(field: "attribute.material", op: "eq", value: "cotton", code: "unknown_value")
- `Passed` IntentNormalizerTests.Unknown_fields_and_codes_are_rejected_never_dropped(field: "attribute.season", op: "contains", value: "monsoon", code: "unknown_value")
- `Passed` IntentNormalizerTests.Unknown_fields_and_codes_are_rejected_never_dropped(field: "brand", op: "eq", value: "x", code: "unknown_field")
- `Passed` IntentNormalizerTests.Unknown_fields_and_codes_are_rejected_never_dropped(field: "capability.supports_flying", op: "eq", value: "true", code: "unknown_field")
- `Passed` IntentNormalizerTests.Unknown_fields_and_codes_are_rejected_never_dropped(field: "category", op: "eq", value: "shoes", code: "unknown_category")
- `Passed` IntentNormalizerTests.Unknown_fields_and_codes_are_rejected_never_dropped(field: "color", op: "eq", value: "gold", code: "unknown_color")
- `Passed` IntentNormalizerTests.Unknown_fields_and_codes_are_rejected_never_dropped(field: "color_family", op: "eq", value: "gold", code: "unknown_color_family")
- `Passed` IntentNormalizerTests.Variant_constraints_accept_color_and_size_only
- `Passed` SearchDocumentTests.A_new_document_is_pending_without_an_embedding
- `Passed` SearchDocumentTests.A_result_computed_for_an_older_hash_or_builder_is_rejected
- `Passed` SearchDocumentTests.A_valid_embedding_makes_the_document_ready_for_that_model_only
- `Passed` SearchDocumentTests.Builder_is_deterministic_and_includes_only_stable_searchable_content
- `Passed` SearchDocumentTests.Changed_content_invalidates_the_embedding
- `Passed` SearchDocumentTests.Invalid_vectors_are_rejected
- `Passed` SearchDocumentTests.Price_and_stock_do_not_change_the_hash_but_descriptive_data_does
- `Passed` SearchDocumentTests.Unknown_attributes_are_absent_from_the_document_never_written_as_no
- `Passed` WireFixtureTests.Invalid_fixture_is_rejected(name: "clause without sourceText")
- `Passed` WireFixtureTests.Invalid_fixture_is_rejected(name: "missing branches")
- `Passed` WireFixtureTests.Invalid_fixture_is_rejected(name: "three OR branches")
- `Passed` WireFixtureTests.Invalid_fixture_is_rejected(name: "unknown clause field")
- `Passed` WireFixtureTests.Invalid_fixture_is_rejected(name: "unknown top-level field")
- `Passed` WireFixtureTests.Valid_fixture_is_accepted_and_normalized(name: "list attribute, derived capability, quantity and a"···)
- `Passed` WireFixtureTests.Valid_fixture_is_accepted_and_normalized(name: "open discovery with a residual semantic need")
- `Passed` WireFixtureTests.Valid_fixture_is_accepted_and_normalized(name: "paired OR: red M or blue L")
- `Passed` WireFixtureTests.Valid_fixture_is_accepted_and_normalized(name: "spec example: black leather bag up to 300, prefera"···)

## .NET integration — total 140, passed 140, failed 0, not executed 0

Search tests (22):

- `Passed` R22SearchTests.Dynamic_attributes_and_derived_capabilities_match_the_oracle
- `Passed` R22SearchTests.Exact_color_is_the_default_and_family_is_an_explicit_wider_question
- `Passed` R22SearchTests.F01_white_women_sneakers_size_38_up_to_300_counts_sale_prices_and_the_exact_bound
- `Passed` R22SearchTests.F05_color_size_and_stock_must_come_from_the_same_sku
- `Passed` R22SearchTests.F07_a_sale_on_one_color_does_not_lower_the_price_of_another_color
- `Passed` R22SearchTests.F10_products_in_several_categories_appear_once_under_a_common_parent
- `Passed` R22SearchTests.F16_inactive_and_sold_out_skus_are_never_recommended_and_quantity_is_per_sku
- `Passed` R22SearchTests.F20_F21_sizes_never_match_across_systems_and_an_uncarried_size_is_a_reliable_empty_result
- `Passed` R22SearchTests.Hidden_categories_are_not_searchable_but_their_products_stay_reachable_through_a_visible_primary
- `Passed` R22SearchTests.Missing_values_are_unknown_never_false_and_give_insufficient_evidence
- `Passed` R22SearchTests.Open_discovery_and_sorting_use_the_representative_eligible_sku
- `Passed` R22SearchTests.Or_branches_keep_color_and_size_paired_per_branch
- `Passed` R22SearchTests.Random_intents_agree_with_the_oracle_and_sql_agrees_with_the_evaluator_on_every_row
- `Passed` R22SearchTests.Requirements_that_cannot_be_applied_are_errors_with_a_path_not_empty_results
- `Passed` SearchExamplesTests.Customer_requests_on_the_real_catalog
- `Passed` SearchToolsApiTests.Errors_carry_a_code_and_a_path_and_no_match_is_a_200
- `Passed` SearchToolsApiTests.Get_products_never_discloses_inactive_or_hidden_products_and_rejects_foreign_variants
- `Passed` SearchToolsApiTests.Get_products_reports_live_availability_per_requested_combination
- `Passed` SearchToolsApiTests.Refine_changes_only_the_named_field_and_keeps_the_rest_of_the_active_search
- `Passed` SearchToolsApiTests.Schema_endpoint_versions_requests
- `Passed` SearchToolsApiTests.Search_returns_decimal_strings_typed_facts_and_the_normalized_intent
- `Passed` SearchToolsApiTests.Tools_require_the_service_token

## Python (ai-service) — 107 passed (`uv run python -m pytest`), including the shared wire fixtures (`tests/test_wire_fixtures.py`).
