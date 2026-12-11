using System.Globalization;
using System.Text.Json.Serialization;
using Shopping.Application.Catalog;
using Shopping.Application.Common;

namespace Shopping.Application.Search.Structured;

/// <summary>A recommended product/SKU of the draft answer (Python resolved the model's ref to these ids).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinalizeItem(string Ref, string ProductId, string? VariantId);

/// <summary>
/// A value the answer text shows through a placeholder. <c>Field</c>: effective_price | regular_price | stock_quantity.
/// <c>Expected</c> is the value the model saw in the tool result (decimal string), so a change since then is reported.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinalizeValue(string Ref, string ProductId, string VariantId, string Field, string? Expected = null);

/// <summary>A typed claim about values (spec §17.3 P0 allowlist): value | eq | neq | lt | lte | gt | gte over value refs.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinalizePredicate(string Id, string Op, IReadOnlyList<string> Operands);

/// <summary>
/// Final revalidation request (spec §17.5–17.6, P0 subset). <c>Search</c> = the effective arguments of the search the
/// items came from (null for items that come from get_products only); every one of its hard requirements is evaluated
/// again on the live row of the exact SKU.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinalizeRequest(
    string ContractVersion,
    string RequestId,
    string? SchemaVersion,
    SearchArguments? Search,
    IReadOnlyList<FinalizeItem>? Items,
    IReadOnlyList<FinalizeValue>? Values,
    IReadOnlyList<FinalizePredicate>? Predicates);

/// <summary>Status: eligible (live, recommendable, meets every hard requirement of a branch) | ineligible | unavailable.</summary>
public sealed record FinalizeItemResult(string Ref, string Status, IReadOnlyList<string> BranchIds, bool Qualified);

/// <summary>Status: current (as the model saw it) | changed (new live value) | unavailable (SKU gone or not public).</summary>
public sealed record FinalizeValueResult(string Ref, string Status, string? Value, string? DisplayValue);

/// <summary>Verdict: verified | failed | unknown (an operand is unavailable).</summary>
public sealed record FinalizePredicateResult(string Id, string Verdict);

public sealed record FinalizeResult(
    string ContractVersion,
    string RequestId,
    string SchemaVersion,
    DateTimeOffset SnapshotAt,
    IReadOnlyList<FinalizeItemResult> Items,
    IReadOnlyList<FinalizeValueResult> Values,
    IReadOnlyList<FinalizePredicateResult> Predicates);

/// <summary>
/// The .NET side of the answer's final check (master §2: .NET owns final validation; spec §17.3 DeterministicClaimEvaluator,
/// §17.6 final revalidation, P0 subset). Read-only, on live rows, after the model wrote its draft:
/// - each recommended SKU must still be public, active, in stock and meet every hard requirement of its search (the same
///   evaluator as the search, so no second definition of "eligible");
/// - every value shown in the text is read again and formatted here (money as decimal strings with ₪), never by Python;
/// - typed comparisons between those values are evaluated here.
/// Counts over the whole eligible set are not recomputed (P0: they come from the search of the same turn).
/// </summary>
public sealed class FinalizeService(ICatalogStore store, IStructuredSearchQueries queries, TimeProvider clock)
{
    public const int MaxItems = 10;
    public const int MaxValues = 40;
    public const int MaxPredicates = 20;
    private static readonly string[] Fields = ["effective_price", "regular_price", "stock_quantity"];
    private static readonly string[] Comparisons = ["eq", "neq", "lt", "lte", "gt", "gte"];

    public async Task<FinalizeResult> FinalizeAsync(FinalizeRequest request, CancellationToken ct)
    {
        ToolEnvelope.Validate(request.ContractVersion, request.RequestId, "finalize", null);
        var items = request.Items ?? [];
        var values = request.Values ?? [];
        var predicates = request.Predicates ?? [];
        if (items.Count > MaxItems) throw new UnprocessableRequestException("too_many_items", "items", $"At most {MaxItems} items.");
        if (values.Count > MaxValues) throw new UnprocessableRequestException("too_many_values", "values", $"At most {MaxValues} values.");
        if (predicates.Count > MaxPredicates)
            throw new UnprocessableRequestException("too_many_predicates", "predicates", $"At most {MaxPredicates} predicates.");

        var catalog = await store.LoadSnapshotAsync(ct);
        var schema = CatalogSchema.Build(catalog);
        ToolEnvelope.CheckSchemaVersion(request.SchemaVersion, schema.SchemaVersion);

        SearchPlan plan;
        if (request.Search is not null)
        {
            // The arguments were validated (quotes included) by the search of this turn: every clause is "inherited".
            var inherited = new HashSet<WireClause>(ReferenceEqualityComparer.Instance);
            foreach (var clause in request.Search.Branches.SelectMany(b => b.Must ?? [])) inherited.Add(clause);
            foreach (var clause in request.Search.Preferences ?? []) inherited.Add(clause);
            var intent = new IntentNormalizer(catalog, schema.SchemaVersion).Normalize(request.Search, null, null, inherited, "search");
            plan = SearchPlan.Create(intent, catalog);
        }
        else
        {
            var empty = new NormalizedIntent(schema.SchemaVersion, SearchFields.SemanticRulesVersion, [], [], null,
                new IntentSort("relevance", null), new SearchPolicy("recommendable", "public", 1), [], "");
            plan = SearchPlan.Create(empty, catalog);
        }
        var visible = plan.VisibleCategoryIds.ToHashSet();

        var products = new Dictionary<long, CandidateProduct?>();
        async Task<(CandidateProduct? Product, VariantFacts? Variant)> Live(string productId, string? variantId, string path)
        {
            var pid = Id(productId, path + ".productId");
            if (!products.TryGetValue(pid, out var product))
                products[pid] = product = await queries.LoadProductAsync(pid, ct);
            if (product is null || !product.IsActive || !visible.Contains(product.Facts.PrimaryCategoryId)) return (null, null);
            if (variantId is null) return (product, null);
            var vid = Id(variantId, path + ".variantId");
            return (product, product.Variants.Select(v => v.Facts).FirstOrDefault(v => v.VariantId == vid));
        }

        var itemResults = new List<FinalizeItemResult>();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i] ?? throw new RequestValidationException("invalid_shape", $"items[{i}] is required.");
            var (product, variant) = await Live(item.ProductId, item.VariantId, $"items[{i}]");
            if (product is null || variant is null || !variant.IsActive || variant.StockQuantity < 1)
            {
                itemResults.Add(new FinalizeItemResult(item.Ref, "unavailable", [], false));
                continue;
            }
            var branches = plan.Intent.Branches
                .Where(b => EligibilityEvaluator.EvaluateBranch(b, plan, product.Facts, variant) == TruthStatuses.Verified)
                .ToList();
            var eligible = plan.Intent.Branches.Count == 0 || branches.Count > 0;
            var qualified = plan.Intent.Branches.Count == 0 || branches.Any(b => b.Requirements.All(r => r.Scope != RequirementScopes.Text));
            itemResults.Add(new FinalizeItemResult(item.Ref, eligible ? "eligible" : "ineligible",
                branches.Select(b => b.BranchId).ToList(), eligible && qualified));
        }

        var valueResults = new List<FinalizeValueResult>();
        var current = new Dictionary<string, decimal>(StringComparer.Ordinal);
        for (var i = 0; i < values.Count; i++)
        {
            var value = values[i] ?? throw new RequestValidationException("invalid_shape", $"values[{i}] is required.");
            if (!Fields.Contains(value.Field))
                throw new UnprocessableRequestException("invalid_value", $"values[{i}].field", $"field must be one of {string.Join(", ", Fields)}.");
            if (current.ContainsKey(value.Ref))
                throw new UnprocessableRequestException("duplicate_ref", $"values[{i}].ref", "Each value ref appears once.");
            var (_, variant) = await Live(value.ProductId, value.VariantId, $"values[{i}]");
            if (variant is null || !variant.IsActive)
            {
                valueResults.Add(new FinalizeValueResult(value.Ref, "unavailable", null, null));
                continue;
            }
            (decimal number, string text, string display) = value.Field switch
            {
                "effective_price" => (variant.EffectivePrice, ResultViews.Money(variant.EffectivePrice), $"{ResultViews.Money(variant.EffectivePrice)} ₪"),
                "regular_price" => (variant.Price, ResultViews.Money(variant.Price), $"{ResultViews.Money(variant.Price)} ₪"),
                _ => ((decimal)variant.StockQuantity, variant.StockQuantity.ToString(CultureInfo.InvariantCulture),
                    variant.StockQuantity.ToString(CultureInfo.InvariantCulture)),
            };
            current[value.Ref] = number;
            var changed = value.Expected is not null
                && (!decimal.TryParse(value.Expected, NumberStyles.Number, CultureInfo.InvariantCulture, out var seen) || seen != number);
            valueResults.Add(new FinalizeValueResult(value.Ref, changed ? "changed" : "current", text, display));
        }

        var known = values.Select(v => v.Ref).ToHashSet(StringComparer.Ordinal);
        var predicateResults = new List<FinalizePredicateResult>();
        for (var i = 0; i < predicates.Count; i++)
        {
            var p = predicates[i] ?? throw new RequestValidationException("invalid_shape", $"predicates[{i}] is required.");
            var operands = p.Operands ?? [];
            var arity = p.Op == "value" ? operands.Count >= 1 : Comparisons.Contains(p.Op) ? operands.Count == 2 : false;
            if (!arity)
                throw new UnprocessableRequestException("unsupported_operation", $"predicates[{i}].op",
                    "op must be value (1+ operands) or eq/neq/lt/lte/gt/gte (2 operands).");
            if (operands.FirstOrDefault(o => !known.Contains(o)) is { } unknown)
                throw new UnprocessableRequestException("unknown_ref", $"predicates[{i}].operands", $"{unknown} is not a value of this request.");
            string verdict;
            if (operands.Any(o => !current.ContainsKey(o))) verdict = "unknown";
            else if (p.Op == "value") verdict = "verified";
            else verdict = EligibilityEvaluator.Compare(current[operands[0]], p.Op, current[operands[1]]) ? "verified" : "failed";
            predicateResults.Add(new FinalizePredicateResult(p.Id, verdict));
        }

        return new FinalizeResult(SearchFields.ContractVersion, request.RequestId, schema.SchemaVersion, clock.GetUtcNow(),
            itemResults, valueResults, predicateResults);
    }

    private static long Id(string? value, string path) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : throw new UnprocessableRequestException("invalid_reference", path, "Must be a catalog id.");
}
