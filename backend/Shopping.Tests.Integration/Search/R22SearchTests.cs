using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Shopping.Application.Catalog;
using Shopping.Application.Common;
using Shopping.Application.Search.Structured;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;
using static Shopping.Tests.Integration.Search.SearchOracle;

namespace Shopping.Tests.Integration.Search;

/// <summary>
/// G2: the structured engine on real PostgreSQL with the real R2.2 catalog, against the independent oracle.
/// Fixture products are FOUND from the release data by their documented properties (catalog contract F-cases),
/// so the tests do not depend on hand-picked slugs and fail loudly if a fixture property is missing.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class R22SearchTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CatalogDatabase _db = null!;
    private R22Oracle _oracle = null!;

    public async ValueTask InitializeAsync() => (_db, _oracle) = await R22Catalog.LoadAsync(postgres);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static WireClause C(string field, string op, params string[] values) => new(field, op, values, "מקור");

    private static SearchToolRequest Request(SearchArguments arguments, int limit = StructuredSearchService.MaxLimit) =>
        new("1.0", "req-test", "tc-test", "m1", null, null, arguments, null, null, limit);

    private Task<SearchToolResult> Search(SearchArguments arguments, int limit = StructuredSearchService.MaxLimit) =>
        _db.RunAsync<StructuredSearchService, SearchToolResult>(s => s.SearchAsync(Request(arguments, limit), Ct));

    /// <summary>Runs the search and checks it against the oracle; returns both for case-specific assertions.</summary>
    private async Task<(SearchToolResult Result, Expected Expected)> Check(params WireClause[][] branches)
    {
        var arguments = new SearchArguments(branches.Select(b => new WireBranch(b)).ToList());
        var result = await Search(arguments);
        var expected = Expect(_oracle, branches);
        AssertResult(result, expected);
        return (result, expected);
    }

    private static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------------------------------------ F-cases

    [Fact]
    public async Task F01_white_women_sneakers_size_38_up_to_300_counts_sale_prices_and_the_exact_bound()
    {
        WireClause[] request = [C("category", "eq", "sneakers"), C("attribute.target_audience", "contains", "women"),
            C("color", "eq", "white"), C("size", "eq", "footwear_eu:38"), C("effective_price", "lte", "300")];
        var (result, expected) = await Check(request);

        Assert.True(expected.Products >= 3, $"F01 needs ≥3 products, catalog has {expected.Products}");
        var rows = _oracle.RecommendableRows().Where(x => expected.Eligible.TryGetValue(x.P.Slug, out var s) && s.ContainsKey(x.V.Sku)).ToList();
        Assert.Contains(rows, x => x.V.Sale is not null && x.V.Price > 300m);       // passes only thanks to the sale price
        Assert.Contains(rows, x => x.V.Effective == 300.00m);                         // exactly 300.00 is included…
        var exact = rows.First(x => x.V.Effective == 300.00m);
        var strict = await Search(new SearchArguments([new WireBranch([.. request[..4], C("effective_price", "lt", "300")])]));
        Assert.DoesNotContain(strict.Candidates.SelectMany(c => c.MatchingVariants), v => v.Sku == exact.V.Sku); // …and excluded by "less than"
        Assert.All(result.Candidates.SelectMany(c => c.MatchingVariants), v => Assert.True(decimal.Parse(v.EffectivePrice, CultureInfo.InvariantCulture) <= 300m));
    }

    [Fact]
    public async Task F05_color_size_and_stock_must_come_from_the_same_sku()
    {
        // A product where white/40 and black/38 are available but white/38 exists with stock 0.
        var product = _oracle.Products.Where(_oracle.IsPublic).First(p =>
            p.Variants.Any(v => v is { Color: "white", Size: "footwear_eu:40", Recommendable: true }) &&
            p.Variants.Any(v => v is { Color: "black", Size: "footwear_eu:38", Recommendable: true }) &&
            p.Variants.Any(v => v is { Color: "white", Size: "footwear_eu:38", Stock: 0 }));

        var (whiteThirtyEight, _) = await Check([C("product_slug", "eq", product.Slug), C("color", "eq", "white"), C("size", "eq", "footwear_eu:38")]);
        Assert.Equal("no_matches", whiteThirtyEight.Status);
        Assert.Equal(0, whiteThirtyEight.Coverage.StructuredUndecidedProducts);

        var (blackThirtyEight, _) = await Check([C("product_slug", "eq", product.Slug), C("color", "eq", "black"), C("size", "eq", "footwear_eu:38")]);
        Assert.Equal(product.Slug, Assert.Single(blackThirtyEight.Candidates).ProductSlug);
    }

    [Fact]
    public async Task F07_a_sale_on_one_color_does_not_lower_the_price_of_another_color()
    {
        // A product whose sale applies to one color only; a bound between the sale and the regular price finds that color only.
        (R22Oracle.Product Product, string Color, decimal Bound)? Fixture(R22Oracle.Product p)
        {
            var onSale = p.Variants.Where(v => v is { OnSale: true, Recommendable: true }).ToList();
            var regular = p.Variants.Where(v => v is { Sale: null, Recommendable: true }).ToList();
            if (onSale.Count == 0 || regular.Count == 0 || onSale.Select(v => v.Color).Distinct().Count() != 1) return null;
            var bound = onSale.Max(v => v.Effective);
            return regular.Min(v => v.Price) > bound ? (p, onSale[0].Color!, bound) : null;
        }
        var (product, saleColor, bound) = _oracle.Products.Where(_oracle.IsPublic).Select(Fixture).First(x => x is not null)!.Value;

        var (result, _) = await Check([C("product_slug", "eq", product.Slug), C("effective_price", "lte", Money(bound))]);
        Assert.All(Assert.Single(result.Candidates).MatchingVariants, v =>
        {
            Assert.Equal(saleColor, v.ColorCode);
            Assert.NotNull(v.SalePrice);
        });
    }

    [Fact]
    public async Task F10_products_in_several_categories_appear_once_under_a_common_parent()
    {
        var (bags, expected) = await Check([C("category", "eq", "bags")]);
        Assert.True(bags.Coverage.HasMoreEligibleCandidates);
        Assert.Equal(expected.Products, bags.Coverage.StructuredEligibleProducts);

        // A discovery collection selects products only through additional memberships.
        var collection = _oracle.Categories.Values.First(c => c.Parent == "collections" && _oracle.Visible(c.Slug)
            && _oracle.Products.Count(p => _oracle.IsPublic(p) && p.Additional.Contains(c.Slug)) >= 5);
        var (viaAdditional, _) = await Check([C("category", "eq", collection.Slug)]);
        Assert.True(viaAdditional.Coverage.StructuredEligibleProducts >= 5);
    }

    [Fact]
    public async Task F16_inactive_and_sold_out_skus_are_never_recommended_and_quantity_is_per_sku()
    {
        var inactiveWithStock = _oracle.Products.Where(_oracle.IsPublic).SelectMany(p => p.Variants).First(v => v is { Active: false, Stock: > 0 });
        var (inactive, _) = await Check([C("sku", "eq", inactiveWithStock.Sku)]);
        Assert.Equal("no_matches", inactive.Status);

        var soldOut = _oracle.Products.Where(_oracle.IsPublic).First(p => p.Variants.All(v => v.Stock == 0));
        var (soldOutResult, _) = await Check([C("product_slug", "eq", soldOut.Slug)]);
        Assert.Equal("no_matches", soldOutResult.Status);

        var lastOne = _oracle.RecommendableRows().First(x => x.V.Stock == 1);
        var (one, _) = await Check([C("sku", "eq", lastOne.V.Sku), C("quantity", "eq", "1")]);
        Assert.Single(one.Candidates);
        var (two, _) = await Check([C("sku", "eq", lastOne.V.Sku), C("quantity", "eq", "2")]);
        Assert.Equal("no_matches", two.Status);
    }

    [Fact]
    public async Task F20_F21_sizes_never_match_across_systems_and_an_uncarried_size_is_a_reliable_empty_result()
    {
        var (clothing, _) = await Check([C("size", "eq", "clothing_eu:38")]);
        var (footwear, _) = await Check([C("size", "eq", "footwear_eu:38")]);
        Assert.True(clothing.Coverage.StructuredEligibleProducts > 0 && footwear.Coverage.StructuredEligibleProducts > 0);
        Assert.Empty(clothing.Candidates.Select(c => c.ProductSlug).Intersect(footwear.Candidates.Select(c => c.ProductSlug)));

        var (size47, _) = await Check([C("size", "eq", "footwear_eu:47")]);
        Assert.Equal(("no_matches", 0, 0), (size47.Status, size47.Coverage.StructuredEligibleProducts, size47.Coverage.StructuredUndecidedProducts));
        var (gold, _) = await Check([C("category", "eq", "running-shoes"), C("color", "eq", "gold")]);
        Assert.Equal("no_matches", gold.Status);
    }

    [Fact]
    public async Task A_named_shade_is_exact_and_a_general_color_is_its_whole_family()
    {
        // Product decision S5: "כחול" = every blue; R2.2 has blue-family bags but no bag with the exact code blue.
        var (blue, blueExpected) = await Check([C("category", "eq", "bags"), C("color", "eq", "blue")]);
        var (blueFamily, blueFamilyExpected) = await Check([C("category", "eq", "bags"), C("color_family", "eq", "blue")]);
        Assert.Equal(blueFamilyExpected.Eligible.Keys.Order(), blueExpected.Eligible.Keys.Order());
        Assert.Equal(blueFamily.Coverage.StructuredEligibleProducts, blue.Coverage.StructuredEligibleProducts);
        Assert.True(blue.Coverage.StructuredEligibleProducts > 0);

        var (navy, navyExpected) = await Check([C("category", "eq", "clothing"), C("color", "eq", "navy")]);
        var (blues, bluesExpected) = await Check([C("category", "eq", "clothing"), C("color_family", "eq", "blue")]);
        Assert.True(bluesExpected.Variants > navyExpected.Variants);
        Assert.Subset(bluesExpected.Eligible.Keys.ToHashSet(), navyExpected.Eligible.Keys.ToHashSet());
        Assert.All(navy.Candidates.SelectMany(c => c.MatchingVariants), v => Assert.Equal("navy", v.ColorCode));
        Assert.Contains(blues.Candidates.SelectMany(c => c.MatchingVariants), v => v.ColorCode != "navy");
        var (notBlack, _) = await Check([C("category", "eq", "bags"), C("color", "neq", "black")]);
        Assert.DoesNotContain(notBlack.Candidates.SelectMany(c => c.MatchingVariants), v => v.ColorCode == "black");
    }

    [Fact]
    public async Task Size_negation_and_season_suitability_match_the_independent_oracle()
    {
        // F-1 / S2: "not size 38" keeps only SKUs that have a size other than 38 (unsized SKUs are unknown).
        var (notThirtyEight, expected) = await Check([C("category", "eq", "sneakers"), C("size", "neq", "footwear_eu:38")]);
        Assert.True(expected.Products > 0);
        Assert.All(notThirtyEight.Candidates.SelectMany(c => c.MatchingVariants), v => Assert.NotEqual("38", v.Size!.Label));
        // S6 / HO4: "a hat for summer" includes all-season hats, by either route.
        var (viaAttribute, attributeExpected) = await Check([C("category", "eq", "hats"), C("attribute.season", "contains", "summer")]);
        var (viaCapability, capabilityExpected) = await Check([C("category", "eq", "hats"), C("capability.supports_season", "eq", "summer")]);
        Assert.Equal(capabilityExpected.Eligible.Keys.ToHashSet(), attributeExpected.Eligible.Keys.ToHashSet());
        Assert.Equal(viaCapability.Coverage.StructuredEligibleProducts, viaAttribute.Coverage.StructuredEligibleProducts);
        Assert.True(attributeExpected.Products > 0);
    }

    [Fact]
    public async Task Or_branches_keep_color_and_size_paired_per_branch()
    {
        var (result, expected) = await Check(
            [C("category", "eq", "clothing"), C("color", "eq", "red"), C("size", "eq", "clothing_alpha:M")],
            [C("category", "eq", "clothing"), C("color", "eq", "blue"), C("size", "eq", "clothing_alpha:L")]);
        Assert.True(expected.Products > 0);
        // "red" and "blue" are general colors, so each branch means its color family (decision S5): navy L is a blue L.
        foreach (var v in result.Candidates.SelectMany(c => c.MatchingVariants))
        {
            var family = _oracle.ColorFamilies[v.ColorCode!];
            Assert.True((family, v.Size!.Label) is ("red", "M") or ("blue", "L"), $"{v.Sku} mixes the branches");
        }
        Assert.Equal(expected.Products, result.Coverage.StructuredEligibleProducts);
    }

    [Fact]
    public async Task Dynamic_attributes_and_derived_capabilities_match_the_oracle()
    {
        await Check([C("category", "eq", "bags"), C("attribute.material", "eq", "leather")]);
        await Check([C("category", "eq", "bags"), C("attribute.material", "in", "leather", "faux_leather")]);
        await Check([C("attribute.style", "contains_all", "classic", "elegant")]);
        await Check([C("category", "eq", "footwear"), C("attribute.heel_height_cm", "eq", "0")]);
        await Check([C("attribute.weight_g", "lte", "500"), C("category", "eq", "bags")]);
        await Check([C("capability.supports_light_rain", "eq", "true")]);
        await Check([C("capability.supports_season", "eq", "summer"), C("category", "eq", "clothing")]);
        var (laptop, expected) = await Check([C("capability.supports_laptop_inches", "gte", "15")]);
        Assert.True(expected.Products > 0);
        Assert.All(laptop.Candidates, c =>
        {
            Assert.Contains(c.Facts, f => f.Field == "laptop_compartment");
            Assert.Contains(c.RequirementMatches, m => m is { Status: "verified", VariantId: null });
        });
    }

    [Fact]
    public async Task Missing_values_are_unknown_never_false_and_give_insufficient_evidence()
    {
        // A public, available clothing product without a hood value (unknown or not applicable: both are Unknown).
        var product = _oracle.Products.Where(_oracle.IsPublic).First(p => !p.Has("hood")
            && p.Variants.Any(v => v.Recommendable) && _oracle.Under(p.Primary, "clothing"));
        foreach (var (op, value) in new[] { ("eq", "true"), ("eq", "false"), ("neq", "true") })
        {
            var (result, _) = await Check([C("product_slug", "eq", product.Slug), C("attribute.hood", op, value)]);
            Assert.Equal(("insufficient_evidence", 1), (result.Status, result.Coverage.StructuredUndecidedProducts));
            Assert.Empty(result.Candidates); // unknowns are never ranked as exact matches
        }
        var (category, expected) = await Check([C("category", "eq", "clothing"), C("attribute.hood", "eq", "false")]);
        Assert.True(expected.Products > 0 && expected.Undecided.Count > 0); // verified "no hood" and unknown are kept apart
        Assert.Equal("success", category.Status);
    }

    [Fact]
    public async Task Open_discovery_and_sorting_use_the_representative_eligible_sku()
    {
        var (all, expected) = await Check(Array.Empty<WireClause>());
        Assert.Equal(_oracle.Products.Count(p => _oracle.IsPublic(p) && p.Variants.Any(v => v.Recommendable)), expected.Products);
        Assert.Equal(StructuredSearchService.MaxLimit, all.Candidates.Count);

        WireClause[] bags = [C("category", "eq", "backpacks"), C("color", "eq", "black")];
        var expectedBags = Expect(_oracle, [bags]);
        decimal Min(string slug) => expectedBags.Eligible[slug].Keys.Min(sku => _oracle.RecommendableRows().Single(x => x.V.Sku == sku).V.Effective);
        decimal Max(string slug) => expectedBags.Eligible[slug].Keys.Max(sku => _oracle.RecommendableRows().Single(x => x.V.Sku == sku).V.Effective);

        var cheap = await Search(new SearchArguments([new WireBranch(bags)], Options: new WireOptions("price_asc")));
        AssertResult(cheap, expectedBags);
        var cheapPrices = cheap.Candidates.Select(c => decimal.Parse(c.MatchingVariants[0].EffectivePrice, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(cheapPrices.Order(), cheapPrices);
        Assert.All(cheap.Candidates, c => Assert.Equal(Money(Min(c.ProductSlug)), c.MatchingVariants[0].EffectivePrice));

        var dear = await Search(new SearchArguments([new WireBranch(bags)], Options: new WireOptions("price_desc")));
        var dearPrices = dear.Candidates.Select(c => decimal.Parse(c.MatchingVariants[0].EffectivePrice, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(dearPrices.OrderDescending(), dearPrices);
        Assert.All(dear.Candidates, c => Assert.Equal(Money(Max(c.ProductSlug)), c.MatchingVariants[0].EffectivePrice));

        // Preferences rank, they never filter: same eligible set, lighter bags first.
        var light = await Search(new SearchArguments([new WireBranch(bags)], [new WireClause("attribute.weight_g", "lower", [], "קל")]));
        Assert.Equal(cheap.Coverage.StructuredEligibleProducts, light.Coverage.StructuredEligibleProducts);
        var weights = light.Candidates.Select(c => _oracle.Products.Single(p => p.Slug == c.ProductSlug).Num("weight_g") ?? decimal.MaxValue).ToList();
        Assert.Equal(weights.Order(), weights);
    }

    [Fact]
    public async Task Hidden_categories_are_not_searchable_but_their_products_stay_reachable_through_a_visible_primary()
    {
        var hidden = _oracle.Categories.Values.First(c => !_oracle.Visible(c.Slug) && _oracle.Categories[c.Slug].Active);
        var (viaHidden, _) = await Check([C("category", "eq", hidden.Slug)]);
        Assert.Equal("no_matches", viaHidden.Status);

        var member = _oracle.Products.First(p => _oracle.IsPublic(p) && p.Additional.Contains(hidden.Slug) && p.Variants.Any(v => v.Recommendable));
        var (viaPrimary, _) = await Check([C("category", "eq", member.Primary), C("product_slug", "eq", member.Slug)]);
        Assert.Single(viaPrimary.Candidates);

        var schema = await _db.RunAsync<StructuredSearchService, CatalogSchemaSnapshot>(s => s.GetSchemaAsync(Ct));
        Assert.DoesNotContain(schema.Categories, c => c.Code == hidden.Slug || !_oracle.Visible(c.Code));
        Assert.Equal(_oracle.Categories.Values.Count(c => _oracle.Visible(c.Slug)), schema.Categories.Count);
        Assert.Equal(_oracle.Attributes.Count, schema.Attributes.Count);
    }

    // ------------------------------------------------------------------------------------------------ differential

    /// <summary>
    /// Seeded random intents built around real catalog rows (so most have matches), 1–2 branches of 1–4 clauses over every
    /// field kind. For each: the service result equals the oracle, and on EVERY recommendable SKU (not only the returned
    /// ones) the SQL verdict per branch equals both the oracle and the in-memory evaluator (compiler/evaluator parity).
    /// </summary>
    [Fact]
    public async Task Random_intents_agree_with_the_oracle_and_sql_agrees_with_the_evaluator_on_every_row()
    {
        var generator = new RandomIntents(_oracle, seed: 20261210);
        var withMatches = 0;
        var withUnknowns = 0;
        for (var i = 0; i < 120; i++)
        {
            var branches = generator.Next();
            var arguments = new SearchArguments(branches.Select(b => new WireBranch(b)).ToList());
            var expected = Expect(_oracle, branches);
            var result = await Search(arguments);
            try { AssertResult(result, expected); }
            catch (Exception ex) { throw new Xunit.Sdk.XunitException($"intent #{i}: {Describe(branches)}\n{ex.Message}"); }
            if (expected.Products > 0) withMatches++;
            if (expected.Undecided.Count > 0) withUnknowns++;

            await _db.RunAsync(async sp =>
            {
                var catalog = await sp.GetRequiredService<ICatalogStore>().LoadSnapshotAsync(Ct);
                var intent = new IntentNormalizer(catalog, CatalogSchema.Build(catalog).SchemaVersion).Normalize(arguments, "m1", null);
                var plan = SearchPlan.Create(intent, catalog);
                var rows = await sp.GetRequiredService<IStructuredSearchQueries>().EvaluateAsync(plan, plausibleOnly: false, Ct);
                var oracleRows = _oracle.RecommendableRows().ToDictionary(x => x.V.Sku);
                Assert.Equal(oracleRows.Count, rows.Sum(p => p.Variants.Count));
                foreach (var product in rows)
                    foreach (var variant in product.Variants)
                    {
                        var (p, v) = oracleRows[variant.Facts.Sku];
                        for (var b = 0; b < branches.Count; b++)
                        {
                            var oracle = And(branches[b].Select(c => Truth(_oracle, c, p, v)));
                            var evaluator = EligibilityEvaluator.EvaluateBranch(intent.Branches[b], plan, product.Facts, variant.Facts);
                            var evaluatorBool = evaluator switch { "verified" => true, "contradicted" => (bool?)false, _ => null };
                            if (variant.Branches[b] != oracle || evaluatorBool != oracle)
                                throw new Xunit.Sdk.XunitException(
                                    $"intent #{i} {Describe(branches)}: {v.Sku} branch {b}: sql={variant.Branches[b]} evaluator={evaluator} oracle={oracle}");
                        }
                    }
            });
        }
        // The generator must exercise both outcomes, or the test proves little.
        Assert.True(withMatches >= 40, $"only {withMatches} intents had matches");
        Assert.True(withUnknowns >= 5, $"only {withUnknowns} intents had unknown candidates");
    }

    private static string Describe(IReadOnlyList<IReadOnlyList<WireClause>> branches) =>
        string.Join(" OR ", branches.Select(b => "(" + string.Join(" AND ", b.Select(c => $"{c.Field} {c.Operator} [{string.Join(",", c.Values)}]")) + ")"));

    // ------------------------------------------------------------------------------------------------ errors

    [Fact]
    public async Task Requirements_that_cannot_be_applied_are_errors_with_a_path_not_empty_results()
    {
        async Task Rejected(string code, params WireClause[] must)
        {
            var ex = await Assert.ThrowsAsync<UnprocessableRequestException>(() => Search(new SearchArguments([new WireBranch(must)])));
            Assert.Equal(code, ex.Code);
        }
        await Rejected("unknown_value", C("attribute.brand", "eq", "adidas"));
        await Rejected("unknown_field", C("rating", "gte", "4"));
        await Rejected("ambiguous_size", C("size", "eq", "38"));
        await Rejected("contradiction", C("effective_price", "gte", "400"), C("effective_price", "lte", "300"));
        await Rejected("unsupported_requirement", C("attribute.care_instructions", "eq", "x"));

        // Relative price needs a reference Python resolved from the displayed list: without it, rejected (never searched
        // without the comparison); "similar to" alone is not supported.
        var relative = new SearchArguments([new WireBranch([C("category", "eq", "bags")])],
            Reference: new WireReference("position", "2"), RelativePrice: "cheaper", RelativePriceSource: "יותר זול");
        Assert.Equal("ambiguous_reference", (await Assert.ThrowsAsync<UnprocessableRequestException>(() => Search(relative))).Code);
        var similar = relative with { RelativePrice = null, RelativePriceSource = null };
        Assert.Equal("unsupported_requirement", (await Assert.ThrowsAsync<UnprocessableRequestException>(() => Search(similar))).Code);
    }

    // ------------------------------------------------------------------------------------------------ relative price

    private Task<SearchToolResult> SearchRelative(SearchToolRequest request) =>
        _db.RunAsync<StructuredSearchService, SearchToolResult>(s => s.SearchAsync(request, Ct));

    [Theory]
    [InlineData("cheaper", "lt")]
    [InlineData("more_expensive", "gt")]
    public async Task Cheaper_or_dearer_than_a_shown_product_uses_its_live_price_keeps_the_other_conditions_and_excludes_it(
        string relativePrice, string op)
    {
        WireClause[] bags = [C("category", "eq", "backpacks")];
        var shown = await Search(new SearchArguments([new WireBranch(bags)]));
        // A reference in the middle of the price range, so both directions have products on the other side.
        var ordered = shown.Candidates.OrderBy(c => decimal.Parse(Rep(c).EffectivePrice, CultureInfo.InvariantCulture)).ToList();
        var reference = ordered[ordered.Count / 2];
        var basis = decimal.Parse(Rep(reference).EffectivePrice, CultureInfo.InvariantCulture);

        var arguments = new SearchArguments([new WireBranch(bags)], Reference: new WireReference("position", "1"),
            RelativePrice: relativePrice, RelativePriceSource: "יותר זול");
        var resolved = new ResolvedReference(reference.ProductId, reference.RepresentativeVariantId, "m0", 1, "presented");
        var result = await SearchRelative(Request(arguments) with { RelativeTo = resolved });

        Assert.Equal(SearchStatuses.Success, result.Status);
        Assert.DoesNotContain(result.Candidates, c => c.ProductId == reference.ProductId);
        Assert.All(result.Candidates, c => Assert.All(c.MatchingVariants, v =>
            Assert.True(op == "lt" ? decimal.Parse(v.EffectivePrice, CultureInfo.InvariantCulture) < basis
                                  : decimal.Parse(v.EffectivePrice, CultureInfo.InvariantCulture) > basis, $"{v.Sku} {v.EffectivePrice} vs {basis}")));
        // The same products as the explicit price condition (minus the reference): the comparison is exactly that condition.
        var explicitResult = await Search(new SearchArguments([new WireBranch([.. bags, C("effective_price", op, Money(basis))])]));
        Assert.True(explicitResult.Coverage.AllEligibleCandidatesRetrieved, "the test needs the whole explicit result");
        Assert.Equal(explicitResult.Candidates.Select(c => c.ProductId).Where(id => id != reference.ProductId).Order(),
            result.Candidates.Select(c => c.ProductId).Order());
        // The effective arguments carry the concrete condition (not the reference), so a later refine keeps it.
        var effective = Assert.Single(result.EffectiveArguments.Branches).Must;
        Assert.Contains(effective, c => c is { Field: "category" });
        Assert.Contains(effective, c => c.Field == "effective_price" && c.Operator == op && c.Values.Single() == Money(basis) && c.SourceText == "יותר זול");
        Assert.Null(result.EffectiveArguments.Reference);
        Assert.Null(result.EffectiveArguments.RelativePrice);
    }

    [Fact]
    public async Task Cheaper_as_a_refine_keeps_the_active_search_and_an_unavailable_reference_is_an_error()
    {
        var active = new SearchArguments([new WireBranch([C("category", "eq", "bags"), C("effective_price", "lte", "400")])]);
        var shown = await Search(active);
        var reference = shown.Candidates.MaxBy(c => decimal.Parse(Rep(c).EffectivePrice, CultureInfo.InvariantCulture))!;
        var basis = Rep(reference).EffectivePrice;
        var refine = new RefineArguments([], Reference: new WireReference("position", "1"), RelativePrice: "cheaper", RelativePriceSource: "זול יותר");
        var request = new SearchToolRequest("1.0", "req-test", "tc-test", "m1", null, null, null, refine, active, StructuredSearchService.MaxLimit,
            RelativeTo: new ResolvedReference(reference.ProductId, reference.RepresentativeVariantId, "m0", 1, "presented"));
        var result = await SearchRelative(request);

        var must = Assert.Single(result.EffectiveArguments.Branches).Must;
        Assert.Contains(must, c => c.Field == "effective_price" && c.Operator == "lte" && c.Values.Single() == "400");
        Assert.Contains(must, c => c.Field == "effective_price" && c.Operator == "lt" && c.Values.Single() == basis);
        Assert.DoesNotContain(result.Candidates, c => c.ProductId == reference.ProductId);

        var missing = request with { RelativeTo = new ResolvedReference("999999999", null, "m0", 1, "presented") };
        Assert.Equal("reference_unavailable", (await Assert.ThrowsAsync<UnprocessableRequestException>(() => SearchRelative(missing))).Code);
    }

    private static VariantView Rep(SearchCandidate c) => c.MatchingVariants.First(v => v.VariantId == c.RepresentativeVariantId);

    // ------------------------------------------------------------------------------------------------ sale and stock (G8 F1)

    [Fact]
    public async Task Sale_and_stock_combine_with_category_price_and_sorting_on_the_same_sku_and_survive_a_refine()
    {
        WireClause[] request = [C("category", "eq", "footwear"), C("on_sale", "eq", "true"), C("quantity", "eq", "2"),
            C("effective_price", "lte", "400")];
        var (result, expected) = await Check(request);
        Assert.True(expected.Products >= 2, $"needs ≥2 discounted shoes with 2+ units, catalog has {expected.Products}");
        var skus = _oracle.RecommendableRows().ToDictionary(x => x.V.Sku, x => x.V);
        // Every SKU offered is itself on sale, has the units and its SALE price is within the limit.
        Assert.All(result.Candidates.SelectMany(c => c.MatchingVariants), v =>
        {
            var row = skus[v.Sku];
            Assert.True(row.OnSale && row.Stock >= 2 && row.Effective <= 400m, v.Sku);
        });

        var cheap = await Search(new SearchArguments([new WireBranch(request)], Options: new WireOptions("price_asc")));
        AssertResult(cheap, expected);
        var prices = cheap.Candidates.Select(c => decimal.Parse(Rep(c).EffectivePrice, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(prices.Order(), prices);

        // A follow-up that adds a color keeps the sale and stock conditions (nothing is silently dropped).
        var color = skus[Rep(result.Candidates[0]).Sku].Family!;
        var refine = new RefineArguments([new WireDelta("add", "color_family", [C("color_family", "eq", color)], "מקור")]);
        var refined = await SearchRelative(new SearchToolRequest("1.0", "req-test", "tc-test", "m2", null, null, null, refine,
            new SearchArguments([new WireBranch(request)]), StructuredSearchService.MaxLimit));
        AssertResult(refined, Expect(_oracle, [[.. request, C("color_family", "eq", color)]]));
        var must = Assert.Single(refined.EffectiveArguments.Branches).Must;
        Assert.Contains(must, c => c.Field == "on_sale" && c.Values.Single() == "true");
        Assert.Contains(must, c => c.Field == "quantity" && c.Values.Single() == "2");
        Assert.All(refined.Candidates.SelectMany(c => c.MatchingVariants), v => Assert.True(skus[v.Sku].OnSale && skus[v.Sku].Stock >= 2));

        // "Not on sale" is the complement, and more units than any SKU has is a reliable empty result, not a relaxation.
        var (regular, _) = await Check([C("category", "eq", "footwear"), C("on_sale", "eq", "false")]);
        Assert.All(regular.Candidates.SelectMany(c => c.MatchingVariants), v => Assert.False(skus[v.Sku].OnSale));
        var most = _oracle.RecommendableRows().Max(x => x.V.Stock);
        if (most < 100)
        {
            var (none, _) = await Check([C("quantity", "eq", (most + 1).ToString(CultureInfo.InvariantCulture))]);
            Assert.Equal("no_matches", none.Status);
        }
    }
}

/// <summary>Seeded generator of valid wire intents around real catalog rows (each field at most once per branch).</summary>
internal sealed class RandomIntents(R22Oracle oracle, int seed)
{
    private readonly Random _random = new(seed);
    private readonly List<(R22Oracle.Product P, R22Oracle.Variant V)> _rows = oracle.RecommendableRows().ToList();
    private readonly List<R22Oracle.Attribute> _attributes = oracle.Attributes.Where(a => a.Filterable && a.Type != "text").ToList();
    private readonly List<string> _colors = oracle.ColorFamilies.Keys.ToList();
    private readonly List<string> _sizes = oracle.Products.SelectMany(p => p.Variants).Select(v => v.Size).OfType<string>().Distinct().Order().ToList();

    private static WireClause C(string field, string op, params string[] values) => new(field, op, values, "מקור");
    private static string D(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

    public IReadOnlyList<IReadOnlyList<WireClause>> Next() =>
        Enumerable.Range(0, _random.Next(100) < 25 ? 2 : 1).Select(_ => Branch()).ToList();

    private IReadOnlyList<WireClause> Branch()
    {
        var (p, v) = Pick(_rows);
        var clauses = new List<WireClause>();
        var used = new HashSet<string>();
        var count = 1 + _random.Next(4);
        for (var attempt = 0; clauses.Count < count && attempt < 20; attempt++)
        {
            var clause = _random.Next(9) switch
            {
                0 => C("category", "eq", Ancestors(p.Primary)[_random.Next(Ancestors(p.Primary).Count)]),
                1 => _random.Next(3) switch
                {
                    0 => C("color", "eq", v.Color!),
                    1 => C("color", "in", v.Color!, Pick(_colors)),
                    _ => C("color", "neq", Pick(_colors)),
                },
                2 => C("color_family", "eq", v.Family!),
                3 => C("size", "eq", v.Size ?? Pick(_sizes)),
                4 => C("effective_price", Pick(["lte", "lt", "gte", "gt"]), D(v.Effective + Pick([0m, 0m, 0.01m, -0.01m, 50m]))),
                5 => C("on_sale", "eq", (_random.Next(2) == 0 ? v.OnSale : !v.OnSale) ? "true" : "false"),
                6 => Capability(),
                _ => Attribute(p),
            };
            if (used.Add(clause.Field)) clauses.Add(clause);
        }
        return clauses;
    }

    private List<string> Ancestors(string slug)
    {
        var list = new List<string>();
        for (string? c = slug; c is not null; c = oracle.Categories[c].Parent) list.Add(c);
        return list;
    }

    private WireClause Capability() => _random.Next(3) switch
    {
        0 => C("capability.supports_light_rain", "eq", "true"),
        1 => C("capability.supports_laptop_inches", "gte", Pick(["13", "14", "15", "15.6", "17"])),
        _ => C("capability.supports_season", "eq", Pick(["spring", "summer", "autumn", "winter"])),
    };

    private WireClause Attribute(R22Oracle.Product p)
    {
        // Mostly attributes the seed product has (likely matches), sometimes any attribute (missing → unknown).
        var present = _attributes.Where(a => p.Has(a.Key)).ToList();
        var a = present.Count > 0 && _random.Next(10) < 7 ? Pick(present) : Pick(_attributes);
        var field = "attribute." + a.Key;
        switch (a.Type)
        {
            case "boolean":
                var b = p.Bool(a.Key) ?? _random.Next(2) == 0;
                return C(field, Pick(["eq", "eq", "neq"]), (_random.Next(4) == 0 ? !b : b) ? "true" : "false");
            case "integer" or "decimal":
                var n = p.Num(a.Key) ?? 10m;
                return C(field, Pick(["lte", "gte", "eq", "lt", "gt"]), D(n + Pick([0m, 0m, 1m, -1m, 0.5m])));
            case "enum":
                var value = p.Str(a.Key) ?? Pick(a.Allowed);
                return _random.Next(3) switch
                {
                    0 => C(field, "eq", value),
                    1 => C(field, "in", value, Pick(a.Allowed)),
                    _ => C(field, "neq", Pick(a.Allowed)),
                };
            default: // enum_list
                var list = p.List(a.Key) is { Count: > 0 } stored ? stored : [Pick(a.Allowed)];
                return _random.Next(4) switch
                {
                    0 => C(field, "contains", Pick(list)),
                    1 => C(field, "not_contains", Pick(a.Allowed)),
                    2 => C(field, "contains_any", Pick(list), Pick(a.Allowed)),
                    _ => C(field, "contains_all", list.Take(2).ToArray()),
                };
        }
    }
}
