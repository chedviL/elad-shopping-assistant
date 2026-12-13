using System.Text.Json;
using Shopping.Application.Common;
using Shopping.Application.Search.Structured;
using static Shopping.Tests.Unit.Search.StructuredSearchTestData;

namespace Shopping.Tests.Unit.Search;

/// <summary>G1: parsing, operator matrix, units, unknowns, sources, contradictions, DNF limits and fingerprints.</summary>
public sealed class IntentNormalizerTests
{
    private static UnprocessableRequestException Rejects(string code, Action action)
    {
        var ex = Assert.Throws<UnprocessableRequestException>(action);
        Assert.Equal(code, ex.Code);
        return ex;
    }

    [Fact]
    public void Spec_example_bag_black_leather_up_to_300_becomes_typed_requirements_with_derived_scope()
    {
        var intent = Normalize(
            C("category", "in", "bags"), C("color", "eq", "black"), C("attribute.material", "eq", "leather"),
            C("effective_price", "lte", "300.00"));

        var r = Assert.Single(intent.Branches).Requirements;
        // "שחור" is a general color: the whole black family (product decision S5).
        Assert.Equal(["category", "color_family", "material", "effective_price"], r.Select(x => x.Key));
        Assert.Equal(["product", "sku", "product", "sku"], r.Select(x => x.Scope));
        Assert.Equal("eq", r[0].Operator); // in with one value is eq
        Assert.Equal(300.00m, r[3].Value.AsDecimal());
        Assert.All(r, x => Assert.Equal("must", x.Importance));
        Assert.All(r, x => Assert.Equal("m1", x.Source.MessageId));
        Assert.Equal(1, intent.Branches[0].RequestedQuantity);
        Assert.StartsWith("sha256:", intent.Fingerprint);
    }

    [Fact]
    public void Fingerprint_ignores_clause_and_branch_order_but_not_values()
    {
        var a = Normalizer().Normalize(new SearchArguments([
            new WireBranch([C("color", "eq", "red"), C("size", "eq", "clothing_alpha:M")]),
            new WireBranch([C("color", "eq", "blue")])]), "m1", null);
        var b = Normalizer().Normalize(new SearchArguments([
            new WireBranch([C("color", "eq", "blue")]),
            new WireBranch([C("size", "eq", "clothing_alpha:m"), C("color", "in", "red")])]), "m2", null);
        var c = Normalizer().Normalize(new SearchArguments([
            new WireBranch([C("color", "eq", "blue")]),
            new WireBranch([C("size", "eq", "clothing_alpha:L"), C("color", "eq", "red")])]), "m1", null);

        Assert.Equal(a.Fingerprint, b.Fingerprint);
        Assert.NotEqual(a.Fingerprint, c.Fingerprint);
    }

    [Fact]
    public void Exact_duplicates_collapse_and_nothing_else_is_dropped()
    {
        // An exact shade (navy), so the clause stays "color" (a general color would become its family, decision S5).
        var intent = Normalize(C("color", "eq", "navy"), C("color", "in", "navy"), C("attribute.waterproof", "eq", "TRUE"));
        Assert.Equal(["color", "waterproof"], intent.Branches[0].Requirements.Select(r => r.Key));
        Assert.True(intent.Branches[0].Requirements[1].Value.AsBoolean());
    }

    [Theory]
    [InlineData("brand", "eq", "x", "unknown_field")]
    [InlineData("attribute.brand", "eq", "x", "unknown_field")]
    [InlineData("capability.supports_flying", "eq", "true", "unknown_field")]
    [InlineData("color", "eq", "gold", "unknown_color")]
    [InlineData("color_family", "eq", "gold", "unknown_color_family")]
    [InlineData("category", "eq", "shoes", "unknown_category")]
    [InlineData("attribute.material", "eq", "cotton", "unknown_value")]
    [InlineData("attribute.season", "contains", "monsoon", "unknown_value")]
    public void Unknown_fields_and_codes_are_rejected_never_dropped(string field, string op, string value, string code) =>
        Rejects(code, () => Normalize(C(field, op, value)));

    [Theory]
    [InlineData("attribute.material", "contains", "leather")] // enum is scalar
    [InlineData("attribute.waterproof", "gte", "true")]       // boolean has no order
    [InlineData("attribute.season", "eq", "summer")]          // list attribute: contains, not eq
    [InlineData("category", "neq", "bags")]                   // not supported in P0
    [InlineData("effective_price", "in", "100")]
    [InlineData("text", "eq", "נוח")]
    public void Operators_outside_the_matrix_are_rejected(string field, string op, string value) =>
        Rejects("invalid_operator", () => Normalize(C(field, op, value)));

    [Fact]
    public void Lower_and_higher_are_preferences_only_and_need_a_numeric_field()
    {
        Rejects("invalid_operator", () => Normalize(new WireClause("attribute.weight_g", "lower", [], "קל")));
        var intent = Normalizer().Normalize(new SearchArguments([new WireBranch([])],
            [new WireClause("attribute.weight_g", "lower", [], "עדיף קל")]), "m1", null);
        var preference = Assert.Single(intent.Preferences);
        Assert.Equal(("weight_g", "lower", "prefer", "none"), (preference.Key, preference.Operator, preference.Importance, preference.Value.Kind));
        Rejects("invalid_operator", () => Normalizer().Normalize(new SearchArguments([new WireBranch([])],
            [new WireClause("attribute.material", "lower", [], "x")]), "m1", null));
    }

    [Fact]
    public void Not_filterable_attribute_is_unsupported_not_ignored() =>
        Rejects("unsupported_requirement", () => Normalize(C("attribute.care_instructions", "eq", "כביסה")));

    [Fact]
    public void Sizes_need_their_system_and_an_uncarried_label_is_valid_input()
    {
        Rejects("ambiguous_size", () => Normalize(C("size", "eq", "38")));
        Rejects("invalid_value", () => Normalize(C("size", "eq", "us:9")));
        var size = Normalize(C("size", "eq", "footwear_eu:47")).Branches[0].Requirements[0];
        Assert.Equal(new SizeKey("footwear_eu", "47"), size.Value.Value);
        var sizes = Normalize(C("size", "in", "clothing_alpha:m", "clothing_alpha:L")).Branches[0].Requirements[0];
        Assert.Equal([new SizeKey("clothing_alpha", "M"), new SizeKey("clothing_alpha", "L")], sizes.Value.AsSizes());
    }

    [Theory]
    [InlineData("300.001")]
    [InlineData("abc")]
    [InlineData("1,000")]
    [InlineData("-5")]
    [InlineData("3e2")]
    public void Prices_are_exact_non_negative_decimals_with_at_most_two_places(string value) =>
        Rejects("invalid_value", () => Normalize(C("effective_price", "lte", value)));

    [Fact]
    public void Price_bounds_keep_exact_values_and_currency_is_ils_only()
    {
        Assert.Equal(300.01m, Normalize(C("effective_price", "lte", "300.01")).Branches[0].Requirements[0].Value.AsDecimal());
        Assert.Equal(300m, Normalize(CU("effective_price", "lte", "300", "₪")).Branches[0].Requirements[0].Value.AsDecimal());
        Rejects("unsupported_currency", () => Normalize(CU("effective_price", "lte", "100", "USD")));
    }

    [Fact]
    public void Units_convert_exactly_to_the_attribute_unit()
    {
        Assert.Equal(500m, Normalize(CU("attribute.weight_g", "lte", "0.5", "kg")).Branches[0].Requirements[0].Value.AsDecimal());
        Assert.Equal(0.75m, Normalize(CU("attribute.capacity_liters", "gte", "750", "ml")).Branches[0].Requirements[0].Value.AsDecimal());
        Assert.Equal(499.5m, Normalize(C("attribute.weight_g", "lte", "499.5")).Branches[0].Requirements[0].Value.AsDecimal()); // no rounding
        Rejects("unsupported_unit", () => Normalize(CU("attribute.weight_g", "lte", "5", "cm")));
        Rejects("invalid_value", () => Normalize(CU("attribute.material", "eq", "leather", "kg")));
    }

    [Theory]
    [InlineData("color", "eq", "black", "color", "eq", "white")]
    [InlineData("attribute.waterproof", "eq", "true", "attribute.waterproof", "eq", "false")]
    [InlineData("color", "eq", "black", "color", "neq", "black")]
    [InlineData("effective_price", "gte", "400", "effective_price", "lte", "300")]
    [InlineData("effective_price", "gt", "300", "effective_price", "lte", "300")]
    [InlineData("attribute.weight_g", "lt", "500", "attribute.weight_g", "gte", "500")]
    public void Known_contradictions_in_one_branch_are_rejected_not_turned_into_or(string f1, string o1, string v1, string f2, string o2, string v2) =>
        Rejects("contradiction", () => Normalize(C(f1, o1, v1), C(f2, o2, v2)));

    [Fact]
    public void Same_bound_inclusive_is_not_a_contradiction_and_two_categories_are_allowed()
    {
        Normalize(C("effective_price", "gte", "300"), C("effective_price", "lte", "300"));
        Normalize(C("category", "eq", "bags"), C("category", "eq", "last-season"));
    }

    [Fact]
    public void A_quote_may_come_from_an_earlier_customer_message_of_the_trusted_context_and_keeps_its_id()
    {
        var normalizer = Normalizer();
        var restated = new SearchArguments([new WireBranch([
            new WireClause("category", "eq", ["bags"], "תיק"),
            new WireClause("color", "eq", ["black"], "צבע שחור")])]);
        var context = new[] { new ContextMessage("m1", "אני מחפשת תיק עד 300") };

        var intent = normalizer.Normalize(restated, "m2", "התכוונתי לצבע שחור", contextMessages: context);
        var sources = intent.Branches[0].Requirements.Select(r => (r.Source.MessageId, r.Source.Origin)).ToList();
        Assert.Equal([("m1", "context"), ("m2", "explicit")], sources);

        // A quote in neither message is still rejected; without context the earlier words are not accepted.
        var invented = new SearchArguments([new WireBranch([new WireClause("attribute.material", "eq", ["leather"], "מעור")])]);
        Rejects("source_not_found", () => normalizer.Normalize(invented, "m2", "התכוונתי לצבע שחור", contextMessages: context));
        Rejects("source_not_found", () => normalizer.Normalize(restated, "m2", "התכוונתי לצבע שחור"));
        Rejects("too_many_context_messages", () => normalizer.Normalize(restated, "m2", "התכוונתי לצבע שחור",
            contextMessages: Enumerable.Range(0, 9).Select(i => new ContextMessage($"m{i}", "תיק")).ToList()));
    }

    [Fact]
    public void Every_condition_must_quote_the_customer_unless_inherited()
    {
        var normalizer = Normalizer();
        var message = "תיק   שָׁחוֹר עד 300 ש״ח";
        var ok = new SearchArguments([new WireBranch([
            new WireClause("color", "eq", ["black"], "שחור"),
            new WireClause("effective_price", "lte", ["300"], "עד 300 ש\"ח")])]);
        normalizer.Normalize(ok, "m1", message);

        var invented = new SearchArguments([new WireBranch([new WireClause("attribute.material", "eq", ["leather"], "מעור")])]);
        var ex = Rejects("source_not_found", () => normalizer.Normalize(invented, "m1", message));
        Assert.Equal("search.branches[0].must[0].sourceText", ex.Path);

        var inherited = new HashSet<WireClause>(ReferenceEqualityComparer.Instance) { invented.Branches[0].Must[0] };
        var intent = normalizer.Normalize(invented, "m2", message, inherited);
        Assert.Equal("inherited", intent.Branches[0].Requirements[0].Source.Origin);

        Rejects("missing_source", () => normalizer.Normalize(Args(new WireClause("color", "eq", ["black"], " ")), "m1", null));
    }

    [Fact]
    public void Branch_limits_follow_the_bounded_dnf()
    {
        var three = new SearchArguments([new WireBranch([C("color", "eq", "red")]), new WireBranch([C("color", "eq", "blue")]), new WireBranch([C("color", "eq", "black")])]);
        Rejects("invalid_branches", () => Normalizer().Normalize(three, null, null));
        Rejects("invalid_branches", () => Normalizer().Normalize(new SearchArguments([]), null, null));
        var emptyNextToOther = new SearchArguments([new WireBranch([]), new WireBranch([C("color", "eq", "blue")])]);
        Rejects("empty_branch_in_or", () => Normalizer().Normalize(emptyNextToOther, null, null));
        Assert.Empty(Normalizer().Normalize(new SearchArguments([new WireBranch([])]), null, null).Branches[0].Requirements);
        Rejects("too_many_conditions", () => Normalize(Enumerable.Range(0, 13).Select(i => C("effective_price", "lte", $"{100 + i}")).ToArray()));
        Rejects("invalid_value", () => Normalize(new WireClause("color", "in", [], "x")));
    }

    [Fact]
    public void Quantity_becomes_stock_of_the_same_sku()
    {
        var branch = Normalize(C("quantity", "eq", "3")).Branches[0];
        Assert.Equal(("stock_quantity", "gte", 3L), (branch.Requirements[0].Key, branch.Requirements[0].Operator, (long)branch.Requirements[0].Value.Value!));
        Assert.Equal(3, branch.RequestedQuantity);
        Rejects("invalid_value", () => Normalize(C("quantity", "eq", "1.5")));
        Rejects("invalid_value", () => Normalize(C("quantity", "eq", "0")));
    }

    [Fact]
    public void Capabilities_are_derived_and_fail_closed()
    {
        var rain = Normalize(C("capability.supports_light_rain", "eq", "true")).Branches[0].Requirements[0];
        Assert.Equal("derived", rain.Scope);
        Rejects("unsupported_requirement", () => Normalize(C("capability.supports_light_rain", "eq", "false")));
        Assert.Equal(15m, Normalize(C("capability.supports_laptop_inches", "gte", "15")).Branches[0].Requirements[0].Value.AsDecimal());
        Rejects("unsupported_unit", () => Normalize(CU("capability.supports_laptop_inches", "gte", "38", "cm")));
        Rejects("unknown_value", () => Normalize(C("capability.supports_season", "eq", "all_season")));

        // Without water_resistant in the Registry the capability is not offered at all.
        var missingInput = Normalizer(Snapshot(withLightRainInputs: false));
        Rejects("unknown_field", () => missingInput.Normalize(Args(C("capability.supports_light_rain", "eq", "true")), null, null));
    }

    // ---- final round (evaluation G5-F2/S6, F-1/S2, G5-F10) ----

    private static NormalizedIntent FromMessage(string message, params WireClause[] must) =>
        Normalizer().Normalize(Args(must), "m1", message);

    [Fact]
    public void Season_contains_means_suits_the_season_and_includes_all_season_products()
    {
        // "כובע לקיץ": attribute.season contains summer and capability.supports_season summer are one requirement now.
        var viaAttribute = Normalize(C("attribute.season", "contains", "summer")).Branches[0].Requirements[0];
        var viaCapability = Normalize(C("capability.supports_season", "eq", "summer")).Branches[0].Requirements[0];
        Assert.Equal(("derived", "supports_season", "eq", "summer"),
            (viaAttribute.Scope, viaAttribute.Key, viaAttribute.Operator, (string)viaAttribute.Value.Value!));
        Assert.Equal((viaCapability.Key, viaCapability.Operator), (viaAttribute.Key, viaAttribute.Operator));
        var plan = SearchPlan.Create(Normalize(C("attribute.season", "contains", "summer")), Snapshot());
        Assert.Equal("verified", EligibilityEvaluator.Evaluate(viaAttribute, plan, Product("""{"season":["all_season"]}"""), Variant()).Status);
        Assert.Equal("verified", EligibilityEvaluator.Evaluate(viaAttribute, plan, Product("""{"season":["summer"]}"""), Variant()).Status);
        Assert.NotEqual("verified", EligibilityEvaluator.Evaluate(viaAttribute, plan, Product("""{"season":["winter"]}"""), Variant()).Status);
        // The exact tag is still available when the customer asks for it.
        var exact = Normalize(C("attribute.season", "contains", "all_season")).Branches[0].Requirements[0];
        Assert.Equal(("season", "contains"), (exact.Key, exact.Operator));
    }

    [Theory]
    [InlineData("כובע ייעודי לקיץ", "ייעודי לקיץ")]
    [InlineData("מעיל רק לחורף", "רק לחורף")]
    [InlineData("נעליים דווקא לקיץ", "דווקא לקיץ")]
    [InlineData("קולקציה עונתית לחורף", "עונתית לחורף")]
    public void A_request_for_a_dedicated_seasonal_product_keeps_the_exact_season_tag(string message, string quote)
    {
        // Product decision S6: suiting a season (all_season included) differs from a product made for that season.
        var season = quote.Contains("קיץ") ? "summer" : "winter";
        var r = FromMessage(message, new WireClause("attribute.season", "contains", [season], quote)).Branches[0].Requirements[0];
        Assert.Equal(("product", "season", "contains"), (r.Scope, r.Key, r.Operator));
        var plan = SearchPlan.Create(FromMessage(message, new WireClause("attribute.season", "contains", [season], quote)), Snapshot());
        Assert.NotEqual("verified", EligibilityEvaluator.Evaluate(r, plan, Product("""{"season":["all_season"]}"""), Variant()).Status);
        Assert.Equal("verified", EligibilityEvaluator.Evaluate(r, plan, Product($$"""{"season":["{{season}}"]}"""), Variant()).Status);

        // The same season without such a word means "suits it": all-season products match.
        var suits = FromMessage("כובע לקיץ", new WireClause("attribute.season", "contains", ["summer"], "לקיץ")).Branches[0].Requirements[0];
        Assert.Equal(("supports_season", "eq"), (suits.Key, suits.Operator));
    }

    [Fact]
    public void Size_neq_is_allowed_with_one_value_and_a_sku_without_a_size_is_unknown()
    {
        var r = Normalize(C("size", "neq", "footwear_eu:38")).Branches[0].Requirements[0];
        Assert.Equal(("size", "neq"), (r.Key, r.Operator));
        Rejects("invalid_value", () => Normalize(C("size", "neq", "footwear_eu:38", "footwear_eu:39")));
        var plan = SearchPlan.Create(Normalize(C("size", "neq", "footwear_eu:38")), Snapshot());
        var product = Product("{}");
        Assert.Equal("verified", EligibilityEvaluator.Evaluate(r, plan, product, Variant(sizeSystem: "footwear_eu", sizeLabel: "40")).Status);
        Assert.Equal("contradicted", EligibilityEvaluator.Evaluate(r, plan, product, Variant(sizeSystem: "footwear_eu", sizeLabel: "38")).Status);
        Assert.Equal("unknown", EligibilityEvaluator.Evaluate(r, plan, product, Variant()).Status); // no size: never "not 38"
        Rejects("contradiction", () => Normalize(C("size", "eq", "footwear_eu:38"), C("size", "neq", "footwear_eu:38")));
    }

    // ---- product decisions S1 / S5 ----

    [Fact]
    public void A_general_color_means_its_whole_family_and_an_exact_shade_stays_exact()
    {
        // "תיק כחול": blue is the family's base color, so every shade of blue matches (navy, royal blue ...).
        var general = Normalize(C("color", "eq", "blue")).Branches[0].Requirements[0];
        Assert.Equal(("sku", "color_family", "eq", "blue"), (general.Scope, general.Key, general.Operator, (string)general.Value.Value!));
        var plan = SearchPlan.Create(Normalize(C("color", "eq", "blue")), Snapshot());
        Assert.Equal("verified", EligibilityEvaluator.Evaluate(general, plan, Product("{}"), Variant("navy", "blue")).Status);
        Assert.Equal("contradicted", EligibilityEvaluator.Evaluate(general, plan, Product("{}"), Variant("red", "red")).Status);

        // "נייבי" is a shade: exact.
        Assert.Equal("color", Normalize(C("color", "eq", "navy")).Branches[0].Requirements[0].Key);
        // Several general colors: their families. A list that names a shade stays exact as a whole.
        Assert.Equal("color_family", Normalize(C("color", "in", "blue", "white")).Branches[0].Requirements[0].Key);
        Assert.Equal("color", Normalize(C("color", "in", "navy", "white")).Branches[0].Requirements[0].Key);
        // "לא כחול" excludes the whole family.
        var not = Normalize(C("color", "neq", "blue")).Branches[0].Requirements[0];
        Assert.Equal(("color_family", "neq"), (not.Key, not.Operator));
        // An explicit request for that exact shade is kept.
        var exact = FromMessage("תיק בדיוק בכחול הזה", new WireClause("color", "eq", ["blue"], "בדיוק בכחול")).Branches[0].Requirements[0];
        Assert.Equal("color", exact.Key);
    }

    [Fact]
    public void Numeric_in_is_not_added_and_the_rejection_says_how_to_use_or()
    {
        var price = Rejects("invalid_operator", () => Normalize(C("effective_price", "in", "100", "200")));
        Assert.Contains("OR", price.Message);
        // The same condition as OR branches is valid.
        var or = Normalizer().Normalize(new SearchArguments([
            new WireBranch([C("category", "eq", "bags"), C("effective_price", "eq", "100")]),
            new WireBranch([C("category", "eq", "bags"), C("effective_price", "eq", "200")]),
        ]), "m1", null);
        Assert.Equal(2, or.Branches.Count);
    }

    [Fact]
    public void A_quote_must_be_a_word_and_must_support_the_value()
    {
        // PROBE-SRC-ONE-LETTER: "ב" appears in almost every Hebrew message.
        Rejects("source_too_short", () => FromMessage("תיק בצבע אדום", new WireClause("color", "eq", ["black"], "ב")));
        // A size label as the whole quote is fine ("L", "38").
        Assert.Single(FromMessage("חולצה L", new WireClause("size", "eq", ["clothing_alpha:L"], "L")).Branches[0].Requirements);
        // The size digits must be in the quote: a size cannot come from unrelated words.
        Rejects("source_mismatch", () => FromMessage("סניקרס במידה 42", new WireClause("size", "eq", ["footwear_eu:38"], "במידה")));
        Assert.Single(FromMessage("סניקרס במידה 42", new WireClause("size", "eq", ["footwear_eu:42"], "במידה 42")).Branches[0].Requirements);
    }

    [Theory]
    [InlineData("תיק לא שחור", "לא שחור")]
    [InlineData("תיק בלי שחור", "בלי שחור")]
    [InlineData("תיק בכל צבע חוץ משחור", "חוץ משחור")]
    public void A_negated_quote_cannot_become_a_positive_color(string message, string quote)
    {
        Rejects("negated_source", () => FromMessage(message, new WireClause("color", "eq", ["black"], quote)));
        Assert.Single(FromMessage(message, new WireClause("color", "neq", ["black"], quote)).Branches[0].Requirements);
    }

    [Fact]
    public void A_negated_dominant_attribute_still_maps_to_its_positive_value()
    {
        // Prompt rule 2: "בלי שרוכים" maps to the closure attribute; negation words only block positive color/size/brand.
        var intent = FromMessage("מעיל בלי קפוצ'ון", new WireClause("attribute.hood", "eq", ["false"], "בלי קפוצ'ון"));
        Assert.Single(intent.Branches[0].Requirements);
    }

    [Fact]
    public void Sort_options_are_validated_against_the_registry()
    {
        var sort = Normalizer().Normalize(Args() with { Options = new WireOptions("attribute_asc", "attribute.weight_g") }, null, null).Sort;
        Assert.Equal(new IntentSort("attribute_asc", "weight_g"), sort);
        Rejects("invalid_sort", () => Normalizer().Normalize(Args() with { Options = new WireOptions("attribute_desc", "material") }, null, null));
        Rejects("invalid_sort", () => Normalizer().Normalize(Args() with { Options = new WireOptions("relevance", "weight_g") }, null, null));
        Rejects("invalid_sort", () => Normalizer().Normalize(Args() with { Options = new WireOptions("rating", null) }, null, null));
    }

    [Fact]
    public void Variant_constraints_accept_color_and_size_only()
    {
        var constraints = Normalizer().NormalizeVariantConstraints([C("color", "eq", "navy"), C("size", "eq", "footwear_eu:38")], "m1", null);
        Assert.Equal(["color", "size"], constraints.Select(c => c.Key));
        Rejects("unsupported_requirement", () => Normalizer().NormalizeVariantConstraints([C("effective_price", "lte", "100")], "m1", null));
    }

    [Fact]
    public void A_variant_constraint_may_keep_a_size_quoted_from_an_earlier_customer_message()
    {
        // "coat in size L", then "in black?": the follow-up asks for black in the size the customer already gave.
        var normalizer = Normalizer();
        var asked = new[] { new WireClause("color", "eq", ["black"], "בשחור"), new WireClause("size", "eq", ["clothing_alpha:L"], "במידה L") };
        var context = new[] { new ContextMessage("m1", "מעיל חם במידה L") };

        var constraints = normalizer.NormalizeVariantConstraints(asked, "m2", "יש את זה בשחור?", context);
        Assert.Equal([("m2", "explicit"), ("m1", "context")], constraints.Select(c => (c.Source.MessageId, c.Source.Origin)));

        // Without the earlier message, or with words the customer never wrote, the size is still rejected.
        Rejects("source_not_found", () => normalizer.NormalizeVariantConstraints(asked, "m2", "יש את זה בשחור?"));
        var invented = new[] { new WireClause("size", "eq", ["clothing_alpha:M"], "במידה M") };
        Rejects("source_not_found", () => normalizer.NormalizeVariantConstraints(invented, "m2", "יש את זה בשחור?", context));
    }

    [Fact]
    public void Typed_values_serialize_with_decimal_strings_and_size_objects()
    {
        var json = JsonSerializer.Serialize(new[] { TypedValue.Decimal(300.00m), TypedValue.Size(new SizeKey("footwear_eu", "38")), TypedValue.None, TypedValue.Integer(3) },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal("""[{"kind":"decimal","value":"300.00"},{"kind":"size","value":{"system":"footwear_eu","label":"38"}},{"kind":"none","value":null},{"kind":"integer","value":3}]""", json);
    }
}
