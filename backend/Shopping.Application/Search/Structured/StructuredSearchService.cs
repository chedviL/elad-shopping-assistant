using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shopping.Application.Catalog;
using Shopping.Application.Common;
using Shopping.Domain.Attributes;

namespace Shopping.Application.Search.Structured;

/// <summary>
/// search_products / refine_search on the structured route (spec §10.1), no LLM and no embeddings:
/// validate envelope → apply delta (refine) → normalize against the live Registry → one SQL evaluation → parity check
/// against the in-memory evaluator → exact counts → representative SKU, order, limit → facts and requirement statuses.
/// </summary>
public sealed class StructuredSearchService(ICatalogStore store, IStructuredSearchQueries queries, TimeProvider clock)
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 24;
    public const int MaxVariantsPerCandidate = 6;

    public async Task<CatalogSchemaSnapshot> GetSchemaAsync(CancellationToken ct) =>
        CatalogSchema.Build(await store.LoadSnapshotAsync(ct));

    public async Task<SearchToolResult> SearchAsync(SearchToolRequest request, CancellationToken ct)
    {
        ToolEnvelope.Validate(request.ContractVersion, request.RequestId, request.ToolCallId, request.OriginalMessage);
        var limit = request.Limit ?? DefaultLimit;
        if (limit is < 1 or > MaxLimit) throw new UnprocessableRequestException("invalid_limit", "limit", $"limit must be 1..{MaxLimit}.");

        var catalog = await store.LoadSnapshotAsync(ct);
        var schema = CatalogSchema.Build(catalog);
        ToolEnvelope.CheckSchemaVersion(request.SchemaVersion, schema.SchemaVersion);

        // Comparison with a displayed product needs a resolved reference and a live price basis (spec §16): not in G2.
        // Rejected explicitly so the caller can say so, instead of silently searching without the comparison.
        if (request.Search is { Reference: not null } or { RelativePrice: not null } || request.Refine is { Reference: not null } or { RelativePrice: not null })
            throw new UnprocessableRequestException("unsupported_requirement", request.Search is not null ? "search.relativePrice" : "refine.relativePrice",
                "Searching relative to a displayed product (cheaper / more expensive / similar) is not available yet.");

        var warnings = new List<string>();
        SearchArguments arguments;
        IReadOnlySet<WireClause>? inherited = null;
        string pathPrefix;
        switch (request)
        {
            case { Search: not null, Refine: null, ActiveSearch: null }:
                arguments = request.Search;
                pathPrefix = "search";
                break;
            case { Search: null, Refine: not null, ActiveSearch: not null }:
                var delta = IntentDelta.Apply(request.ActiveSearch, request.Refine);
                arguments = delta.Arguments;
                inherited = delta.Inherited;
                warnings.AddRange(delta.Warnings);
                pathPrefix = "refine";
                break;
            default:
                throw new RequestValidationException("invalid_shape", "Send either search, or refine together with activeSearch.");
        }

        var intent = new IntentNormalizer(catalog, schema.SchemaVersion)
            .Normalize(arguments, request.OriginalMessageId, request.OriginalMessage, inherited, pathPrefix);
        var plan = SearchPlan.Create(intent, catalog);
        var products = await queries.EvaluateAsync(plan, plausibleOnly: true, ct);
        var snapshotAt = clock.GetUtcNow();

        var evaluated = products.Select(p => Evaluate(p, plan)).ToList();
        var eligible = evaluated.Where(p => p.Eligible.Count > 0).ToList();
        var undecided = evaluated.Count(p => p.Eligible.Count == 0);

        var ranked = Rank(eligible, plan);
        var selected = ranked.Take(limit).ToList();
        var candidates = selected.Select((e, i) => BuildCandidate(e, plan, i + 1)).ToList();

        var hasText = intent.Branches.Any(b => b.Requirements.Any(r => r.Scope == RequirementScopes.Text));
        if (hasText) warnings.Add("text_requirements_not_assessed");
        if (intent.SemanticQuery is not null) warnings.Add("semantic_route_not_available");

        var status = eligible.Count > 0 ? SearchStatuses.Success
            : undecided > 0 ? SearchStatuses.InsufficientEvidence
            : SearchStatuses.NoMatches;
        var coverage = new SearchCoverage(
            StructuredSearchComplete: true,
            StructuredEligibleProducts: eligible.Count,
            StructuredEligibleVariants: eligible.Sum(e => e.Eligible.Count),
            StructuredUndecidedProducts: undecided,
            SemanticRequested: false,
            SemanticAvailable: false,
            RetrievedEligibleProducts: candidates.Count,
            AllEligibleCandidatesRetrieved: candidates.Count == eligible.Count,
            TextAssessmentComplete: !hasText,
            HasMoreEligibleCandidates: eligible.Count > candidates.Count,
            LimitApplied: limit);

        return new SearchToolResult(SearchFields.ContractVersion, request.RequestId, request.ToolCallId, "s-" + Guid.NewGuid().ToString("N")[..12],
            schema.SchemaVersion, intent.Fingerprint, snapshotAt, status, "structured", coverage, warnings, intent, candidates);
    }

    // ------------------------------------------------------------------------------------------------ evaluation

    private sealed record EligibleVariant(CandidateVariant Row, IReadOnlyList<string> BranchIds, int PreferencesMatched);

    private sealed record EvaluatedProduct(CandidateProduct Product, IReadOnlyList<EligibleVariant> Eligible);

    /// <summary>
    /// Re-evaluates every returned SKU with the in-memory evaluator and requires the same verdict as SQL. A disagreement is a
    /// defect in one of the two implementations: the search fails (technical error) instead of returning an unchecked result.
    /// </summary>
    private static EvaluatedProduct Evaluate(CandidateProduct product, SearchPlan plan)
    {
        var eligible = new List<EligibleVariant>();
        foreach (var variant in product.Variants)
        {
            var branchIds = new List<string>();
            for (var b = 0; b < plan.Intent.Branches.Count; b++)
            {
                var branch = plan.Intent.Branches[b];
                var expected = EligibilityEvaluator.EvaluateBranch(branch, plan, product.Facts, variant.Facts);
                var sql = variant.Branches[b] switch { true => TruthStatuses.Verified, false => TruthStatuses.Contradicted, null => TruthStatuses.Unknown };
                if (expected != sql)
                    throw new InvalidOperationException(
                        $"Eligibility parity failure: product {product.Facts.ProductId} variant {variant.Facts.VariantId} branch {branch.BranchId}: SQL {sql}, evaluator {expected}.");
                if (sql == TruthStatuses.Verified) branchIds.Add(branch.BranchId);
            }
            if (branchIds.Count == 0) continue;
            var preferences = plan.Intent.Preferences.Count(p =>
                p.Operator is not ("lower" or "higher" or "match_text")
                && EligibilityEvaluator.Evaluate(p, plan, product.Facts, variant.Facts).Status == TruthStatuses.Verified);
            eligible.Add(new EligibleVariant(variant, branchIds, preferences));
        }
        return new EvaluatedProduct(product, eligible);
    }

    // ------------------------------------------------------------------------------------------------ ordering

    /// <summary>
    /// Representative SKU (D11): price_asc → cheapest eligible, price_desc → most expensive, otherwise most preferences
    /// matched, then cheapest; ties by variant id. Products: by the requested sort; relevance = preferences matched, then any
    /// lower/higher preference value (missing last), then product id. No hidden scores.
    /// </summary>
    private static List<EvaluatedProduct> Rank(List<EvaluatedProduct> products, SearchPlan plan)
    {
        var sort = plan.Intent.Sort;
        var ordering = plan.Intent.Preferences.FirstOrDefault(p => p.Operator is "lower" or "higher");
        var withRepresentative = products.Select(p => (Product: p, Rep: Representative(p, sort.By))).ToList();

        IOrderedEnumerable<(EvaluatedProduct Product, EligibleVariant Rep)> ordered = sort.By switch
        {
            "price_asc" => withRepresentative.OrderBy(x => x.Rep.Row.Facts.EffectivePrice),
            "price_desc" => withRepresentative.OrderByDescending(x => x.Rep.Row.Facts.EffectivePrice),
            "attribute_asc" => withRepresentative.OrderBy(x => NumericAttribute(x.Product, sort.AttributeKey!) is null)
                .ThenBy(x => NumericAttribute(x.Product, sort.AttributeKey!)),
            "attribute_desc" => withRepresentative.OrderBy(x => NumericAttribute(x.Product, sort.AttributeKey!) is null)
                .ThenByDescending(x => NumericAttribute(x.Product, sort.AttributeKey!)),
            _ => withRepresentative.OrderByDescending(x => x.Rep.PreferencesMatched),
        };
        if (sort.By == "relevance" && ordering is not null)
        {
            decimal? Value((EvaluatedProduct Product, EligibleVariant Rep) x) => ordering.Key == SearchFields.EffectivePrice
                ? x.Rep.Row.Facts.EffectivePrice
                : NumericAttribute(x.Product, ordering.Key);
            ordered = ordered.ThenBy(x => Value(x) is null);
            ordered = ordering.Operator == "lower" ? ordered.ThenBy(Value) : ordered.ThenByDescending(Value);
        }
        return ordered.ThenBy(x => x.Product.Product.Facts.ProductId)
            .Select(x => x.Product with { Eligible = [x.Rep, .. x.Product.Eligible.Where(v => v != x.Rep)] })
            .ToList();
    }

    private static EligibleVariant Representative(EvaluatedProduct product, string sortBy) => sortBy switch
    {
        "price_desc" => product.Eligible.OrderByDescending(v => v.Row.Facts.EffectivePrice).ThenBy(v => v.Row.Facts.VariantId).First(),
        "price_asc" => product.Eligible.OrderBy(v => v.Row.Facts.EffectivePrice).ThenBy(v => v.Row.Facts.VariantId).First(),
        _ => product.Eligible.OrderByDescending(v => v.PreferencesMatched).ThenBy(v => v.Row.Facts.EffectivePrice).ThenBy(v => v.Row.Facts.VariantId).First(),
    };

    private static decimal? NumericAttribute(EvaluatedProduct product, string key) =>
        product.Product.Facts.Attributes.ValueKind == JsonValueKind.Object
        && product.Product.Facts.Attributes.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d)
            ? d : null;

    // ------------------------------------------------------------------------------------------------ result

    private static SearchCandidate BuildCandidate(EvaluatedProduct product, SearchPlan plan, int rank)
    {
        var p = product.Product;
        var productVersion = ResultViews.ProductVersion(p);
        var representative = product.Eligible[0];
        var shown = product.Eligible.Take(MaxVariantsPerCandidate).ToList();
        var variants = shown.Select(v => ResultViews.Variant(v.Row.Facts, v.Row.ColorNameHe, v.BranchIds)).ToList();

        var matches = new List<RequirementMatch>();
        foreach (var v in shown)
            foreach (var branch in plan.Intent.Branches.Where(b => v.BranchIds.Contains(b.BranchId)))
                foreach (var r in branch.Requirements)
                {
                    var e = EligibilityEvaluator.Evaluate(r, plan, p.Facts, v.Row.Facts);
                    var productLevel = r.Scope is RequirementScopes.Product or RequirementScopes.Derived or RequirementScopes.Text;
                    if (productLevel && v != representative) continue; // product-level statuses are the same for every SKU
                    matches.Add(new RequirementMatch(branch.BranchId, r.RequirementId, p.Facts.ProductId.ToString(CultureInfo.InvariantCulture),
                        productLevel ? null : v.Row.Facts.VariantId.ToString(CultureInfo.InvariantCulture), e.Status, e.Reason));
                }

        var keys = plan.AllRequirements.Where(r => r.Scope is RequirementScopes.Product or RequirementScopes.Derived).Select(r => r.Key)
            .Concat(plan.AllRequirements.Where(r => r.Scope == RequirementScopes.Derived)
                .SelectMany(r => SearchFields.Capabilities.Single(c => c.Key == r.Key).Inputs))
            .Concat(plan.Intent.Sort.AttributeKey is { } sortKey ? [sortKey] : [])
            .Where(plan.Definitions.ContainsKey)
            .Distinct(StringComparer.Ordinal).ToList();
        var facts = ResultViews.Facts(p, representative.Row.Facts, keys, plan.Definitions, productVersion);

        return new SearchCandidate(
            p.Facts.ProductId.ToString(CultureInfo.InvariantCulture), p.Facts.Slug, p.NameHe, p.PrimaryCategorySlug, "structured_pass",
            productVersion, product.Eligible.Count, product.Eligible.Count > shown.Count, variants,
            representative.Row.Facts.VariantId.ToString(CultureInfo.InvariantCulture), matches, facts, rank, representative.PreferencesMatched);
    }
}

/// <summary>Shared envelope checks for the internal tools (spec §6.5).</summary>
internal static class ToolEnvelope
{
    public const int MaxIdLength = 100;
    public const int MaxMessageLength = 4000;

    public static void Validate(string? contractVersion, string? requestId, string? toolCallId, string? originalMessage)
    {
        if (contractVersion != SearchFields.ContractVersion)
            throw new UnprocessableRequestException("unsupported_contract_version", "contractVersion", $"contractVersion must be {SearchFields.ContractVersion}.");
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > MaxIdLength)
            throw new RequestValidationException("invalid_shape", $"requestId is required (at most {MaxIdLength} characters).");
        if (string.IsNullOrWhiteSpace(toolCallId) || toolCallId.Length > MaxIdLength)
            throw new RequestValidationException("invalid_shape", $"toolCallId is required (at most {MaxIdLength} characters).");
        if (originalMessage is { Length: > MaxMessageLength })
            throw new RequestValidationException("invalid_shape", $"originalMessage is limited to {MaxMessageLength} characters.");
    }

    public static void CheckSchemaVersion(string? requested, string current)
    {
        if (requested is not null && requested != current)
            throw new ConflictException("schema_mismatch", $"The catalog schema changed ({requested} → {current}); reload it before searching.");
    }
}

/// <summary>Result projections shared by search and get_products. Money as decimal strings; versions are content hashes.</summary>
internal static class ResultViews
{
    public static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    public static VariantView Variant(VariantFacts v, string? colorNameHe, IReadOnlyList<string> branchIds) => new(
        v.VariantId.ToString(CultureInfo.InvariantCulture), v.Sku, v.ColorCode, colorNameHe,
        v.SizeSystem is null || v.SizeLabel is null ? null : new SizeKey(v.SizeSystem, v.SizeLabel),
        Money(v.Price), v.SalePrice is { } sale ? Money(sale) : null, Money(v.EffectivePrice), v.StockQuantity, v.IsActive,
        !v.IsActive ? Availabilities.Unavailable : v.StockQuantity > 0 ? Availabilities.Available : Availabilities.OutOfStock,
        branchIds, VariantVersion(v));

    public static string ProductVersion(CandidateProduct p) =>
        Hash($"{p.Facts.Slug}\n{p.NameHe}\n{p.DescriptionHe}\n{p.PrimaryCategorySlug}\n{p.IsActive}\n{p.Facts.Attributes.GetRawText()}");

    public static string VariantVersion(VariantFacts v) =>
        Hash(string.Join("|", v.Sku, v.ColorCode, v.SizeSystem, v.SizeLabel, Money(v.Price), v.SalePrice is { } s ? Money(s) : "", v.StockQuantity, v.IsActive));

    /// <summary>Product attribute facts for <paramref name="keys"/> (present values only) and price/stock facts of one SKU.</summary>
    public static List<Fact> Facts(CandidateProduct p, VariantFacts? variant, IReadOnlyList<string> keys,
        IReadOnlyDictionary<string, AttributeDefinition> definitions, string productVersion)
    {
        var facts = new List<Fact>();
        var productId = p.Facts.ProductId.ToString(CultureInfo.InvariantCulture);
        foreach (var key in keys)
        {
            if (p.Facts.Attributes.ValueKind != JsonValueKind.Object || !p.Facts.Attributes.TryGetProperty(key, out var raw)) continue;
            var definition = definitions[key];
            TypedValue? value = (definition.DataType, raw.ValueKind) switch
            {
                (AttributeDataType.Boolean, JsonValueKind.True or JsonValueKind.False) => TypedValue.Boolean(raw.GetBoolean()),
                (AttributeDataType.Integer, JsonValueKind.Number) when raw.TryGetInt64(out var l) => TypedValue.Integer(l),
                (AttributeDataType.Decimal, JsonValueKind.Number) when raw.TryGetDecimal(out var d) => TypedValue.Decimal(d),
                (AttributeDataType.Enum, JsonValueKind.String) => TypedValue.Code(raw.GetString()!),
                (AttributeDataType.EnumList, JsonValueKind.Array) => TypedValue.Codes(raw.EnumerateArray().Select(e => e.GetString() ?? "").ToList()),
                (AttributeDataType.Text, JsonValueKind.String) => TypedValue.Text(raw.GetString()!),
                _ => null, // invalid stored data is never presented as a fact
            };
            if (value is not null) facts.Add(new Fact($"f{facts.Count + 1}", productId, null, key, value, definition.Unit, productVersion));
        }
        if (variant is not null)
        {
            var variantId = variant.VariantId.ToString(CultureInfo.InvariantCulture);
            var version = VariantVersion(variant);
            facts.Add(new Fact($"f{facts.Count + 1}", productId, variantId, "effective_price", TypedValue.Decimal(variant.EffectivePrice), "ILS", version));
            facts.Add(new Fact($"f{facts.Count + 1}", productId, variantId, "on_sale", TypedValue.Boolean(variant.OnSale), null, version));
            facts.Add(new Fact($"f{facts.Count + 1}", productId, variantId, "stock_quantity", TypedValue.Integer(variant.StockQuantity), null, version));
            if (variant.ColorCode is not null)
                facts.Add(new Fact($"f{facts.Count + 1}", productId, variantId, "color", TypedValue.Code(variant.ColorCode), null, version));
            if (variant.SizeSystem is not null && variant.SizeLabel is not null)
                facts.Add(new Fact($"f{facts.Count + 1}", productId, variantId, "size", TypedValue.Size(new SizeKey(variant.SizeSystem, variant.SizeLabel)), null, version));
        }
        return facts;
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
