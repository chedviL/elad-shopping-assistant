using Shopping.Application.Common;
using Shopping.Application.Search.Structured;
using static Shopping.Tests.Unit.Search.StructuredSearchTestData;

namespace Shopping.Tests.Unit.Search;

/// <summary>G1: three-valued evaluation (missing ≠ false), derived capabilities, refine deltas and the schema snapshot.</summary>
public sealed class EligibilityAndDeltaTests
{
    private static string Status(WireClause clause, string attributesJson, VariantFacts? variant = null)
    {
        var intent = Normalize(clause);
        var plan = SearchPlan.Create(intent, Snapshot());
        return EligibilityEvaluator.Evaluate(intent.Branches[0].Requirements[0], plan, Product(attributesJson), variant ?? Variant()).Status;
    }

    [Theory]
    [InlineData("eq", "true", """{"waterproof": true}""", "verified")]
    [InlineData("eq", "true", """{"waterproof": false}""", "contradicted")]
    [InlineData("eq", "true", """{}""", "unknown")]
    [InlineData("eq", "false", """{}""", "unknown")]
    [InlineData("neq", "true", """{}""", "unknown")]          // negation on missing is NOT true
    [InlineData("eq", "true", """{"waterproof": null}""", "unknown")]
    [InlineData("eq", "true", """{"waterproof": "yes"}""", "unknown")] // invalid stored data never matches
    [InlineData("eq", "false", """{"waterproof": false}""", "verified")]
    public void Boolean_attribute_follows_the_three_valued_table(string op, string value, string json, string expected) =>
        Assert.Equal(expected, Status(C("attribute.waterproof", op, value), json));

    [Theory]
    [InlineData("contains", """{"season": ["summer"]}""", "verified")]
    [InlineData("contains", """{"season": ["winter"]}""", "contradicted")]
    [InlineData("contains", """{}""", "unknown")]
    [InlineData("not_contains", """{}""", "unknown")]
    [InlineData("not_contains", """{"season": ["winter"]}""", "verified")]
    public void List_attribute_missing_is_unknown_for_both_polarities(string op, string json, string expected) =>
        Assert.Equal(expected, Status(C("attribute.season", op, "summer"), json));

    [Theory]
    [InlineData("""{"weight_g": 500}""", "verified")]
    [InlineData("""{"weight_g": 500.5}""", "contradicted")]
    [InlineData("""{"weight_g": "500"}""", "unknown")]
    public void Numeric_comparison_is_exact(string json, string expected) =>
        Assert.Equal(expected, Status(C("attribute.weight_g", "lte", "500"), json));

    [Theory]
    [InlineData("""{"waterproof": true}""", "verified")]
    [InlineData("""{"water_resistant": true}""", "verified")]
    [InlineData("""{"waterproof": false, "water_resistant": true}""", "verified")]
    [InlineData("""{"waterproof": false, "water_resistant": false}""", "contradicted")]
    [InlineData("""{"waterproof": false}""", "unknown")]
    [InlineData("""{"waterproof": true, "water_resistant": false}""", "unknown")] // data_quality_conflict
    public void Light_rain_capability(string json, string expected) =>
        Assert.Equal(expected, Status(C("capability.supports_light_rain", "eq", "true"), json));

    [Theory]
    [InlineData("""{"laptop_compartment": true, "max_laptop_inches": 15.6}""", "verified")]
    [InlineData("""{"laptop_compartment": true, "max_laptop_inches": 14}""", "contradicted")]
    [InlineData("""{"laptop_compartment": false}""", "contradicted")]
    [InlineData("""{"laptop_compartment": true}""", "unknown")]
    [InlineData("""{}""", "unknown")]
    [InlineData("""{"laptop_compartment": false, "max_laptop_inches": 16}""", "unknown")] // conflict
    public void Laptop_capability(string json, string expected) =>
        Assert.Equal(expected, Status(C("capability.supports_laptop_inches", "gte", "15"), json));

    [Theory]
    [InlineData("""{"season": ["summer", "spring"]}""", "verified")]
    [InlineData("""{"season": ["all_season"]}""", "verified")]
    [InlineData("""{"season": ["winter"]}""", "contradicted")]
    [InlineData("""{}""", "unknown")]
    public void Season_capability(string json, string expected) =>
        Assert.Equal(expected, Status(C("capability.supports_season", "eq", "summer"), json));

    [Fact]
    public void Sku_facts_are_judged_on_the_same_variant()
    {
        Assert.Equal("unknown", Status(C("color", "eq", "black"), "{}", Variant(color: null, family: null)));
        Assert.Equal("unknown", Status(C("color", "neq", "black"), "{}", Variant(color: null, family: null)));
        Assert.Equal("contradicted", Status(C("size", "eq", "footwear_eu:38"), "{}", Variant()));                       // product without sizes
        Assert.Equal("contradicted", Status(C("size", "eq", "footwear_eu:38"), "{}", Variant(sizeSystem: "clothing_eu", sizeLabel: "38")));
        Assert.Equal("verified", Status(C("color_family", "eq", "blue"), "{}", Variant(color: "navy", family: "blue")));
        Assert.Equal("contradicted", Status(C("color", "eq", "blue"), "{}", Variant(color: "navy", family: "blue"))); // exact by default
        Assert.Equal("verified", Status(C("effective_price", "lte", "300"), "{}", Variant(price: 349.90m, sale: 300.00m)));
        Assert.Equal("contradicted", Status(C("effective_price", "lte", "300"), "{}", Variant(price: 300.01m)));
        Assert.Equal("verified", Status(C("on_sale", "eq", "false"), "{}", Variant(price: 100m, sale: 100m)));       // equal sale is not a sale
        Assert.Equal("contradicted", Status(C("quantity", "eq", "3"), "{}", Variant(stock: 2)));
    }

    [Fact]
    public void Category_selector_includes_visible_descendants_and_additional_memberships_only()
    {
        var plan = SearchPlan.Create(Normalize(C("category", "eq", "bags")), Snapshot());
        Assert.Equal([1L, 2L], plan.CategoryIds["b1r1"]);
        var hidden = SearchPlan.Create(Normalize(C("category", "eq", "last-season")), Snapshot());
        Assert.Empty(hidden.CategoryIds["b1r1"]); // valid code, hidden by its archived parent → matches nothing
        Assert.Equal([1L, 2L, 3L, 4L, 5L, 6L], plan.VisibleCategoryIds);

        var collection = Normalize(C("category", "eq", "collections"));
        var r = collection.Branches[0].Requirements[0];
        var p = SearchPlan.Create(collection, Snapshot());
        Assert.Equal("verified", EligibilityEvaluator.Evaluate(r, p, Product("{}", 2, 6), Variant()).Status);
        Assert.Equal("contradicted", EligibilityEvaluator.Evaluate(r, p, Product("{}", 2, 8), Variant()).Status);
    }

    [Fact]
    public void Branch_combination_is_kleene_and_text_is_left_pending()
    {
        Assert.Equal("contradicted", EligibilityEvaluator.Combine([Evaluation.Missing, Evaluation.Mismatch]));
        Assert.Equal("unknown", EligibilityEvaluator.Combine([Evaluation.Match, Evaluation.Missing]));
        Assert.Equal("verified", EligibilityEvaluator.Combine([Evaluation.Match, Evaluation.TextPending]));
    }

    // ------------------------------------------------------------------------------------------------ refine

    private static readonly SearchArguments Active = new(
        [new WireBranch([C("category", "eq", "bags"), C("color", "eq", "black"), C("effective_price", "lte", "300")])],
        [new WireClause("attribute.weight_g", "lower", [], "קל")]);

    private static RefineArguments Refine(params WireDelta[] changes) => new(changes);

    [Fact]
    public void Replace_add_remove_and_expand_change_only_the_named_field()
    {
        var replaced = IntentDelta.Apply(Active, Refine(new WireDelta("replace", "color", [C("color", "eq", "navy")], "בכחול כהה")));
        Assert.Equal(["category", "effective_price", "color"], replaced.Arguments.Branches[0].Must.Select(c => c.Field));
        Assert.Equal("navy", replaced.Arguments.Branches[0].Must[2].Values[0]);
        Assert.Single(replaced.Arguments.Preferences!); // untouched preferences are kept
        Assert.Contains(Active.Branches[0].Must[0], replaced.Inherited);
        Assert.DoesNotContain(replaced.Arguments.Branches[0].Must[2], replaced.Inherited);

        var expanded = IntentDelta.Apply(Active, Refine(new WireDelta("expand", "color", [C("color", "eq", "brown")], "גם חום")));
        var merged = expanded.Arguments.Branches[0].Must[1];
        Assert.Equal(("color", "in", "גם חום"), (merged.Field, merged.Operator, merged.SourceText));
        Assert.Equal(["black", "brown"], merged.Values);

        var removed = IntentDelta.Apply(Active, Refine(new WireDelta("remove", "effective_price", [], "בלי הגבלת מחיר")));
        Assert.Equal(["category", "color"], removed.Arguments.Branches[0].Must.Select(c => c.Field));

        var added = IntentDelta.Apply(Active, Refine(new WireDelta("add", "attribute.material", [C("attribute.material", "eq", "leather")], "מעור")));
        Assert.Equal(4, added.Arguments.Branches[0].Must.Count);
    }

    [Fact]
    public void Deltas_never_fail_silently()
    {
        void Rejects(string code, RefineArguments refine, SearchArguments? active = null) =>
            Assert.Equal(code, Assert.Throws<UnprocessableRequestException>(() => IntentDelta.Apply(active ?? Active, refine)).Code);

        Rejects("delta_target_missing", Refine(new WireDelta("remove", "size", [], "בלי מידה")));
        Rejects("delta_target_missing", Refine(new WireDelta("expand", "size", [C("size", "eq", "footwear_eu:38")], "גם 38")));
        Rejects("invalid_delta", Refine(new WireDelta("replace", "color", [C("size", "eq", "footwear_eu:38")], "x")));
        Rejects("invalid_delta", Refine(new WireDelta("add", "color", [], "x")));
        Rejects("invalid_operation", Refine(new WireDelta("merge", "color", [C("color", "eq", "red")], "x")));
        var or = new SearchArguments([new WireBranch([C("color", "eq", "red")]), new WireBranch([C("color", "eq", "blue")])]);
        Rejects("refine_requires_single_branch", Refine(new WireDelta("add", "attribute.waterproof", [C("attribute.waterproof", "eq", "true")], "x")), or);
        Rejects("ambiguous_preference_change", new RefineArguments([], Preferences: [new WireClause("attribute.weight_g", "higher", [], "x")],
            RemovePreferenceFields: ["attribute.weight_g"]));
        Rejects("delta_target_missing", new RefineArguments([], RemovePreferenceFields: ["effective_price"]));
    }

    [Fact]
    public void Preferences_are_replaced_by_field_identity()
    {
        var result = IntentDelta.Apply(Active, new RefineArguments([], Preferences: [new WireClause("effective_price", "lower", [], "זול")]));
        Assert.Equal(["attribute.weight_g", "effective_price"], result.Arguments.Preferences!.Select(p => p.Field));
        var removed = IntentDelta.Apply(Active, new RefineArguments([], RemovePreferenceFields: ["attribute.weight_g"]));
        Assert.Empty(removed.Arguments.Preferences!);
        var alternatives = IntentDelta.Apply(Active, new RefineArguments([], Alternatives: true));
        Assert.Equal(Active.Branches[0].Must, alternatives.Arguments.Branches[0].Must);
        Assert.Equal(["alternatives_not_supported"], alternatives.Warnings);
    }

    // ------------------------------------------------------------------------------------------------ schema

    [Fact]
    public void Schema_snapshot_publishes_visible_categories_and_registry_driven_fields()
    {
        var schema = CatalogSchema.Build(Snapshot());
        Assert.Equal(["backpacks", "bags", "clothing", "collections", "footwear", "running-shoes"], schema.Categories.Select(c => c.Code));
        Assert.Equal(["footwear_eu"], schema.Categories.Single(c => c.Code == "running-shoes").SizeSystems);
        Assert.Contains("max_laptop_inches", schema.Categories.Single(c => c.Code == "backpacks").AttributeKeys);
        Assert.Equal(["contains", "not_contains", "contains_any", "contains_all"], schema.Attributes.Single(a => a.Key == "season").Operators);
        Assert.Empty(schema.Attributes.Single(a => a.Key == "care_instructions").Operators);
        Assert.Equal(["supports_light_rain", "supports_laptop_inches", "supports_season"], schema.Capabilities.Select(c => c.Key));

        Assert.Equal(schema.SchemaVersion, CatalogSchema.Build(Snapshot()).SchemaVersion);   // deterministic
        var changed = CatalogSchema.Build(Snapshot(withLightRainInputs: false));
        Assert.NotEqual(schema.SchemaVersion, changed.SchemaVersion);                        // any Registry change → new version
        Assert.DoesNotContain(changed.Capabilities, c => c.Key == "supports_light_rain");
    }
}
