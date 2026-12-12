using Shopping.Application.Search.Structured;

namespace Shopping.Tests.Integration.Search;

/// <summary>
/// Independent three-valued truth for wire clauses, written from the specification against the raw release JSON
/// (true = verified, false = contradicted, null = unknown). It shares no code with the production normalizer,
/// SQL compiler or evaluator; the tests compare all three against it.
/// </summary>
internal static class SearchOracle
{
    public sealed record Expected(
        Dictionary<string, Dictionary<string, List<int>>> Eligible, // slug → sku → matched branch indexes
        HashSet<string> Undecided)
    {
        public int Products => Eligible.Count;
        public int Variants => Eligible.Values.Sum(v => v.Count);
    }

    public static Expected Expect(R22Oracle o, IReadOnlyList<IReadOnlyList<WireClause>> branches)
    {
        var eligible = new Dictionary<string, Dictionary<string, List<int>>>();
        var plausible = new HashSet<string>();
        foreach (var (p, v) in o.RecommendableRows())
        {
            var verified = new List<int>();
            for (var b = 0; b < branches.Count; b++)
            {
                var truth = And(branches[b].Select(c => Truth(o, c, p, v)));
                if (truth == true) verified.Add(b);
                if (truth != false) plausible.Add(p.Slug);
            }
            if (verified.Count == 0) continue;
            if (!eligible.TryGetValue(p.Slug, out var skus)) eligible[p.Slug] = skus = [];
            skus[v.Sku] = verified;
        }
        plausible.ExceptWith(eligible.Keys);
        return new Expected(eligible, plausible);
    }

    public static bool? And(IEnumerable<bool?> values)
    {
        bool? result = true;
        foreach (var v in values)
        {
            if (v == false) return false;
            if (v is null) result = null;
        }
        return result;
    }

    public static bool? Truth(R22Oracle o, WireClause c, R22Oracle.Product p, R22Oracle.Variant v)
    {
        var values = c.Values;
        switch (c.Field)
        {
            case "category": return values.Any(slug => o.InCategory(p, slug));
            case "product_slug": return values.Contains(p.Slug);
            case "sku": return values.Contains(v.Sku);
            // Product decision S5: a general color (a code that is also a family: blue, white) means its whole family;
            // a named shade (navy) is exact. ColorFamilies maps color code -> family code (from the Registry file).
            case "color":
                var families = o.ColorFamilies.Values.ToHashSet();
                return values.All(x => o.ColorFamilies.ContainsKey(x) && families.Contains(x))
                    ? Code(c.Operator, v.Family, values)
                    : Code(c.Operator, v.Color, values);
            case "color_family": return Code(c.Operator, v.Family, values);
            case "size": // system:label; labels are case-insensitive (stored upper-case), systems are exact codes
            {
                var wanted = values.Select(x => x[..(x.IndexOf(':') + 1)] + x[(x.IndexOf(':') + 1)..].ToUpperInvariant()).ToList();
                // Spec §7.2: size negation only where a size exists; an unsized SKU is unknown, never "not 38".
                if (c.Operator == "neq") return v.Size is null ? null : !wanted.Contains(v.Size);
                return v.Size is not null && wanted.Contains(v.Size);
            }
            case "effective_price": return Compare(v.Effective, c.Operator, decimal.Parse(values[0], System.Globalization.CultureInfo.InvariantCulture));
            case "on_sale": return v.OnSale == bool.Parse(values[0]);
            case "quantity": return v.Stock >= int.Parse(values[0], System.Globalization.CultureInfo.InvariantCulture);
            case "capability.supports_light_rain":
            {
                var wp = p.Bool("waterproof");
                var wr = p.Bool("water_resistant");
                if (wp == true && wr == false) return null;
                if (wp == true || wr == true) return true;
                if (wp == false && wr == false) return false;
                return null;
            }
            case "capability.supports_laptop_inches":
            {
                var lc = p.Bool("laptop_compartment");
                var max = p.Num("max_laptop_inches");
                if (lc == false && max is not null) return null;
                if (lc == false) return false;
                if (lc == true && max is not null) return max >= decimal.Parse(values[0], System.Globalization.CultureInfo.InvariantCulture);
                return null;
            }
            case "capability.supports_season":
                return p.List("season") is { } seasons ? seasons.Contains(values[0]) || seasons.Contains("all_season") : null;
        }

        // Owner decision (evaluation S6): "contains <season>" means suits that season, as supports_season.
        if (c.Field == "attribute.season" && c.Operator == "contains" && values[0] != "all_season")
            return p.List("season") is { } list ? list.Contains(values[0]) || list.Contains("all_season") : null;

        var key = c.Field["attribute.".Length..];
        var definition = o.Attributes.Single(a => a.Key == key);
        switch (definition.Type)
        {
            case "boolean":
                var b = p.Bool(key);
                if (b is null) return null;
                return c.Operator == "eq" ? b == bool.Parse(values[0]) : b != bool.Parse(values[0]);
            case "integer" or "decimal":
                var n = p.Num(key);
                return n is null ? null : Compare(n.Value, c.Operator, decimal.Parse(values[0], System.Globalization.CultureInfo.InvariantCulture));
            case "enum":
                return Code(c.Operator, p.Str(key), values);
            case "enum_list":
                var list = p.List(key);
                if (list is null) return null;
                return c.Operator switch
                {
                    "contains" => list.Contains(values[0]),
                    "not_contains" => !list.Contains(values[0]),
                    "contains_any" => values.Any(list.Contains),
                    "contains_all" => values.All(list.Contains),
                    _ => throw new InvalidOperationException(c.Operator),
                };
            default:
                throw new InvalidOperationException(definition.Type);
        }
    }

    private static bool? Code(string op, string? actual, IReadOnlyList<string> values) => actual is null ? null : op switch
    {
        "eq" or "in" => values.Contains(actual),
        "neq" => !values.Contains(actual),
        _ => throw new InvalidOperationException(op),
    };

    private static bool Compare(decimal actual, string op, decimal expected) => op switch
    {
        "eq" => actual == expected, "neq" => actual != expected,
        "lt" => actual < expected, "lte" => actual <= expected,
        "gt" => actual > expected, "gte" => actual >= expected,
        _ => throw new InvalidOperationException(op),
    };

    /// <summary>
    /// Asserts a structured search result against the oracle: exact counts across all branches before the limit, the returned
    /// set (exactly, when everything fits), per-SKU branch attribution, and no SKU outside the expected set.
    /// </summary>
    public static void AssertResult(SearchToolResult result, Expected expected)
    {
        Assert.Equal(expected.Products, result.Coverage.StructuredEligibleProducts);
        Assert.Equal(expected.Variants, result.Coverage.StructuredEligibleVariants);
        Assert.Equal(expected.Undecided.Count, result.Coverage.StructuredUndecidedProducts);
        Assert.Equal(expected.Products > 0 ? "success" : expected.Undecided.Count > 0 ? "insufficient_evidence" : "no_matches", result.Status);
        Assert.Equal(result.Candidates.Count, result.Candidates.Select(c => c.ProductSlug).Distinct().Count()); // never duplicated
        if (expected.Products <= result.Coverage.LimitApplied)
            Assert.Equal(expected.Eligible.Keys.Order(), result.Candidates.Select(c => c.ProductSlug).Order());
        else
            Assert.Equal(result.Coverage.LimitApplied, result.Candidates.Count);

        foreach (var candidate in result.Candidates)
        {
            var skus = Assert.Contains(candidate.ProductSlug, (IDictionary<string, Dictionary<string, List<int>>>)expected.Eligible);
            Assert.Equal(skus.Count, candidate.MatchingVariantCount);
            Assert.Equal(Math.Min(skus.Count, StructuredSearchService.MaxVariantsPerCandidate), candidate.MatchingVariants.Count);
            foreach (var variant in candidate.MatchingVariants)
            {
                var branches = Assert.Contains(variant.Sku, (IDictionary<string, List<int>>)skus);
                Assert.Equal(branches.Select(b => $"b{b + 1}"), variant.MatchedBranchIds);
                Assert.Equal("available", variant.Availability);
            }
            Assert.Equal(candidate.MatchingVariants[0].VariantId, candidate.RepresentativeVariantId);
        }
    }
}
