using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shopping.Application.Catalog;
using Shopping.Application.Common;
using Shopping.Domain.Attributes;
using Shopping.Domain.Common;
using Shopping.Domain.Search;

namespace Shopping.Application.Search.Structured;

/// <summary>
/// search_products / refine_search (spec §10.1, §11.2, §12.1). No LLM inside:
/// validate envelope → apply delta (refine) → normalize against the live Registry → decide the route in code
/// (structured / semantic / hybrid) → ONE SQL statement: mandatory filters first, then exact cosine distance for the
/// survivors only → parity check against the in-memory evaluator → exact counts → rank → limit → facts and statuses.
///
/// Semantic similarity only ORDERS candidates that already passed every structured requirement; it never proves a
/// requirement. A hard text requirement stays "pending" (never presented as met) until evidence verification (G5).
/// The query vector is computed by Python (<see cref="PrepareAsync"/> says what to embed); without it the structured part
/// still runs and the result says that semantic ranking was unavailable.
/// </summary>
public sealed class StructuredSearchService(
    ICatalogStore store, IStructuredSearchQueries queries, TimeProvider clock, EmbeddingSpaceOptions embeddingSpace)
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 24;
    public const int MaxVariantsPerCandidate = 6;

    /// <summary>Initial relevance weights (spec §12.1 baseline, tunable, not proven optimal).</summary>
    public const double SemanticWeight = 0.65;
    public const double PreferenceWeight = 0.35;

    public async Task<CatalogSchemaSnapshot> GetSchemaAsync(CancellationToken ct) =>
        CatalogSchema.Build(await store.LoadSnapshotAsync(ct));

    /// <summary>
    /// <c>search/prepare</c>: the same validation and normalization as <see cref="SearchAsync"/>, without touching products.
    /// Returns the route and the residual semantic query (if any) that Python must embed before executing the search.
    /// </summary>
    public async Task<SearchPreparation> PrepareAsync(SearchToolRequest request, CancellationToken ct)
    {
        if (request.QueryEmbeddings is not null)
            throw new RequestValidationException("invalid_shape", "prepare takes no query vectors.");
        var prepared = await PrepareCoreAsync(request, ct);
        var space = embeddingSpace;
        return new SearchPreparation(SearchFields.ContractVersion, request.RequestId, request.ToolCallId, "ok",
            prepared.Schema.SchemaVersion, prepared.Intent.Fingerprint, prepared.Mode,
            prepared.Semantic is null ? [] : [prepared.Semantic],
            new EmbeddingSpaceView(space.Model, space.Dimensions, space.Profile), prepared.Warnings, prepared.Intent);
    }

    public async Task<SearchToolResult> SearchAsync(SearchToolRequest request, CancellationToken ct)
    {
        var prepared = await PrepareCoreAsync(request, ct);
        var (intent, plan, semantic, mode, limit) = (prepared.Intent, prepared.Plan, prepared.Semantic, prepared.Mode, prepared.Limit);
        var warnings = prepared.Warnings;
        var probe = ResolveProbe(request.QueryEmbeddings, semantic);

        var products = await queries.EvaluateAsync(plan, plausibleOnly: true, ct, probe);
        var snapshotAt = clock.GetUtcNow();

        // "Cheaper than the first one" is about OTHER products: the reference itself is never a result of its own comparison.
        var evaluated = products.Where(p => p.Facts.ProductId != prepared.ExcludedProductId).Select(p => Evaluate(p, plan)).ToList();
        var eligible = evaluated.Where(p => p.Eligible.Count > 0).ToList();
        var undecided = evaluated.Count(p => p.Eligible.Count == 0);
        var indexed = probe is null ? (int?)null : eligible.Count(p => p.Product.SemanticDistance is not null);

        var hasText = intent.Branches.Any(b => b.Requirements.Any(r => r.Scope == RequirementScopes.Text));
        if (hasText) warnings.Add("text_requirements_not_assessed");
        if (semantic is not null && probe is null) warnings.Add("semantic_unavailable");
        if (indexed is { } i && i < eligible.Count) warnings.Add("semantic_index_incomplete");

        // Open discovery with no structured basis and no usable similarity: say so instead of listing arbitrary products
        // as if they were relevant (spec §11.2).
        var semanticOnlyWithoutVectors = mode == RetrievalModes.Semantic && (probe is null || indexed == 0);
        var ranked = semanticOnlyWithoutVectors ? [] : Rank(eligible, plan, semantic is not null, probe is not null);
        var candidates = ranked.Take(limit).Select((r, n) => BuildCandidate(r, plan, n + 1)).ToList();

        var qualified = eligible.Count(p => p.Qualified);
        var status = semanticOnlyWithoutVectors ? SearchStatuses.IncompleteSearch
            : qualified > 0 ? SearchStatuses.Success
            : eligible.Count > 0 || undecided > 0 ? SearchStatuses.InsufficientEvidence
            : SearchStatuses.NoMatches;
        var coverage = new SearchCoverage(
            StructuredSearchComplete: true,
            StructuredEligibleProducts: eligible.Count,
            StructuredEligibleVariants: eligible.Sum(e => e.Eligible.Count),
            StructuredUndecidedProducts: undecided,
            SemanticRequested: semantic is not null,
            SemanticAvailable: indexed > 0,
            IndexedEligibleProducts: indexed,
            SemanticIndexComplete: indexed is null ? null : indexed == eligible.Count,
            RetrievedEligibleProducts: candidates.Count,
            AllEligibleCandidatesRetrieved: candidates.Count == eligible.Count,
            TextAssessmentComplete: !hasText,
            HasMoreEligibleCandidates: eligible.Count > candidates.Count,
            LimitApplied: limit);

        return new SearchToolResult(SearchFields.ContractVersion, request.RequestId, request.ToolCallId, "s-" + Guid.NewGuid().ToString("N")[..12],
            prepared.Schema.SchemaVersion, intent.Fingerprint, snapshotAt, status, mode, coverage, warnings, intent, candidates,
            prepared.Arguments);
    }

    // ------------------------------------------------------------------------------------------------ preparation

    private sealed record Prepared(
        CatalogSchemaSnapshot Schema, NormalizedIntent Intent, SearchPlan Plan, List<string> Warnings, SemanticQueryText? Semantic, string Mode, int Limit,
        SearchArguments Arguments, long? ExcludedProductId);

    private async Task<Prepared> PrepareCoreAsync(SearchToolRequest request, CancellationToken ct)
    {
        ToolEnvelope.Validate(request.ContractVersion, request.RequestId, request.ToolCallId, request.OriginalMessage);
        var limit = request.Limit ?? DefaultLimit;
        if (limit is < 1 or > MaxLimit) throw new UnprocessableRequestException("invalid_limit", "limit", $"limit must be 1..{MaxLimit}.");

        var catalog = await store.LoadSnapshotAsync(ct);
        var schema = CatalogSchema.Build(catalog);
        ToolEnvelope.CheckSchemaVersion(request.SchemaVersion, schema.SchemaVersion);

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
        var (relative, relativePath) = request.Search is not null
            ? ((request.Search.Reference, request.Search.RelativePrice, request.Search.RelativePriceSource), "search")
            : ((request.Refine!.Reference, request.Refine.RelativePrice, request.Refine.RelativePriceSource), "refine");
        long? excluded = null;
        if (relative.Reference is not null || relative.RelativePrice is not null)
            (arguments, excluded) = await ApplyRelativePriceAsync(arguments, relative, request.RelativeTo, relativePath, ct);

        var intent = new IntentNormalizer(catalog, schema.SchemaVersion)
            .Normalize(arguments, request.OriginalMessageId, request.OriginalMessage, inherited, pathPrefix, request.ContextMessages);
        var plan = SearchPlan.Create(intent, catalog);
        var semantic = SemanticNeed.Derive(intent);
        var hasStructuredHard = intent.Branches.Any(b => b.Requirements.Any(r => r.Scope != RequirementScopes.Text));
        var mode = semantic is null ? RetrievalModes.Structured : hasStructuredHard ? RetrievalModes.Hybrid : RetrievalModes.Semantic;
        return new Prepared(schema, intent, plan, warnings, semantic, mode, limit, arguments, excluded);
    }

    /// <summary>
    /// "Cheaper / more expensive than &lt;a shown product&gt;" (spec §16): the reference is resolved by Python from the trusted
    /// displayed list (<paramref name="relativeTo"/>); its LIVE effective price becomes a concrete price condition on every
    /// branch, quoted with the customer's words, and the other conditions stay as they are. The effective arguments carry the
    /// concrete condition (not the reference), so a later refine keeps exactly what was searched. "Similar to" alone is not
    /// supported and is rejected, never searched without the comparison.
    /// </summary>
    private async Task<(SearchArguments Arguments, long ExcludedProductId)> ApplyRelativePriceAsync(
        SearchArguments arguments, (WireReference? Reference, string? RelativePrice, string? Source) relative, ResolvedReference? relativeTo,
        string path, CancellationToken ct)
    {
        var op = relative.RelativePrice switch
        {
            "cheaper" => "lt",
            "more_expensive" => "gt",
            null => throw new UnprocessableRequestException("unsupported_requirement", path + ".reference",
                "Searching for products similar to a displayed product is not available; describe what to search for, or use relativePrice."),
            _ => throw new UnprocessableRequestException("invalid_value", path + ".relativePrice", "relativePrice must be cheaper or more_expensive."),
        };
        if (relative.Reference is null)
            throw new UnprocessableRequestException("reference_required", path + ".reference", "relativePrice needs the reference of the displayed product.");
        if (string.IsNullOrWhiteSpace(relative.Source))
            throw new UnprocessableRequestException("missing_source", path + ".relativePriceSource", "relativePrice needs the customer's words.");
        if (relativeTo is null || !long.TryParse(relativeTo.ProductId, NumberStyles.None, CultureInfo.InvariantCulture, out var productId))
            throw new UnprocessableRequestException("ambiguous_reference", path + ".reference", "The reference does not match a product shown to the customer.");

        var product = await queries.LoadProductAsync(productId, ct);
        var shown = product is null || !product.IsActive ? null
            : relativeTo.VariantId is null ? product.Variants.Where(v => v.Facts.IsActive).MinBy(v => v.Facts.EffectivePrice)
            : product.Variants.FirstOrDefault(v => v.Facts.IsActive && v.Facts.VariantId.ToString(CultureInfo.InvariantCulture) == relativeTo.VariantId);
        if (shown is null)
            throw new UnprocessableRequestException("reference_unavailable", path + ".reference",
                "The referenced product is no longer available, so there is no live price to compare with.");

        var price = shown.Facts.EffectivePrice.ToString("0.00", CultureInfo.InvariantCulture);
        var clause = new WireClause(SearchFields.EffectivePrice, op, [price], relative.Source);
        var branches = arguments.Branches.Select(b => new WireBranch([.. b.Must ?? [], clause])).ToList();
        return (arguments with { Branches = branches, Reference = null, RelativePrice = null, RelativePriceSource = null }, productId);
    }

    /// <summary>
    /// Accepts at most one query vector (P0: one semantic query), only for the semantic query this intent produces, only in
    /// the configured embedding space, and only if it is a valid vector. Anything else is rejected, never silently ignored.
    /// </summary>
    private SemanticProbe? ResolveProbe(IReadOnlyList<QueryEmbedding>? embeddings, SemanticQueryText? semantic)
    {
        if (embeddings is null || embeddings.Count == 0) return null;
        if (semantic is null)
            throw new UnprocessableRequestException("unexpected_query_embedding", "queryEmbeddings", "This search has no semantic query; send no vectors.");
        if (embeddings.Count > 1)
            throw new UnprocessableRequestException("too_many_query_embeddings", "queryEmbeddings", "One semantic query per search.");
        var embedding = embeddings[0] ?? throw new RequestValidationException("invalid_shape", "queryEmbeddings[0] is required.");
        if (embedding.QueryKey != semantic.QueryKey)
            throw new UnprocessableRequestException("query_embedding_mismatch", "queryEmbeddings[0].queryKey",
                $"The vector was computed for another query ({embedding.QueryKey}); this search needs {semantic.QueryKey}.");
        embeddingSpace.Require(embedding.Model, embedding.Dimensions, embedding.Profile);
        try
        {
            EmbeddingRules.Validate(embedding.Vector);
        }
        catch (DomainRuleException ex)
        {
            throw new UnprocessableRequestException(ex.Code, "queryEmbeddings[0].vector", ex.Message);
        }
        return new SemanticProbe(embedding.Vector, embeddingSpace.Id, SearchDocumentBuilder.Version);
    }

    // ------------------------------------------------------------------------------------------------ evaluation

    /// <summary><paramref name="Qualified"/>: verified in a branch with no hard text requirement (nothing left to assess).</summary>
    private sealed record EligibleVariant(CandidateVariant Row, IReadOnlyList<string> BranchIds, int PreferencesMatched, bool Qualified);

    private sealed record EvaluatedProduct(CandidateProduct Product, IReadOnlyList<EligibleVariant> Eligible)
    {
        public bool Qualified => Eligible.Any(v => v.Qualified);
    }

    private sealed record RankedProduct(EvaluatedProduct Product, CandidateRanking Ranking);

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
            var qualified = false;
            for (var b = 0; b < plan.Intent.Branches.Count; b++)
            {
                var branch = plan.Intent.Branches[b];
                var expected = EligibilityEvaluator.EvaluateBranch(branch, plan, product.Facts, variant.Facts);
                var sql = variant.Branches[b] switch { true => TruthStatuses.Verified, false => TruthStatuses.Contradicted, null => TruthStatuses.Unknown };
                if (expected != sql)
                    throw new InvalidOperationException(
                        $"Eligibility parity failure: product {product.Facts.ProductId} variant {variant.Facts.VariantId} branch {branch.BranchId}: SQL {sql}, evaluator {expected}.");
                if (sql != TruthStatuses.Verified) continue;
                branchIds.Add(branch.BranchId);
                qualified |= branch.Requirements.All(r => r.Scope != RequirementScopes.Text);
            }
            if (branchIds.Count == 0) continue;
            var preferences = plan.Intent.Preferences.Count(p =>
                p.Operator is not ("lower" or "higher" or "match_text")
                && EligibilityEvaluator.Evaluate(p, plan, product.Facts, variant.Facts).Status == TruthStatuses.Verified);
            eligible.Add(new EligibleVariant(variant, branchIds, preferences, qualified));
        }
        return new EvaluatedProduct(product, eligible);
    }

    // ------------------------------------------------------------------------------------------------ ordering

    /// <summary>
    /// Representative SKU (D11): price_asc → cheapest eligible, price_desc → most expensive, otherwise most preferences
    /// matched, then cheapest; ties by variant id.
    ///
    /// Without semantic ranking (approved G2 order): by the requested sort; relevance = preferences matched, then the first
    /// lower/higher preference (missing last), then product id.
    ///
    /// With semantic ranking (spec §12.1): S = rank percentile of the exact cosine distance among the eligible products that
    /// have a vector (ties share the average rank); P = mean structured preference score in [0,1] (known match 1, mismatch or
    /// unknown 0; lower/higher min-max normalized, missing 0); score = 0.65·S + 0.35·P, or S alone without preferences.
    /// Relevance: products with a score by score, then products without a comparable vector (kept apart, never scored).
    /// An explicit sort stays primary; the score only breaks its ties. Product id is the final, stable tie-breaker.
    /// </summary>
    private static List<RankedProduct> Rank(List<EvaluatedProduct> products, SearchPlan plan, bool semanticRequested, bool semanticActive)
    {
        var sort = plan.Intent.Sort;
        var rows = products.Select(p => (Product: p, Rep: Representative(p, sort.By))).ToList();
        var semanticStatusIfInactive = semanticRequested ? SemanticStatuses.Unavailable : SemanticStatuses.NotRequested;

        if (!semanticActive)
            return StructuredOrder(rows, plan)
                .Select(x => new RankedProduct(Reorder(x.Product, x.Rep),
                    new CandidateRanking(sort.By == "relevance" ? "structured" : sort.By, semanticStatusIfInactive, null, null, null, null)))
                .ToList();

        var semantic = SemanticComponents(rows.Where(x => x.Product.Product.SemanticDistance is not null)
            .Select(x => (x.Product.Product.Facts.ProductId, x.Product.Product.SemanticDistance!.Value)).ToList());
        var preference = PreferenceComponents(rows, plan);
        double? Score(long id) => semantic.TryGetValue(id, out var s)
            ? preference is null ? s : SemanticWeight * s + PreferenceWeight * preference[id]
            : null;

        var scored = rows.Select(x => (x.Product, x.Rep, Score: Score(x.Product.Product.Facts.ProductId))).ToList();
        IOrderedEnumerable<(EvaluatedProduct Product, EligibleVariant Rep, double? Score)> ordered = sort.By switch
        {
            "price_asc" => scored.OrderBy(x => x.Rep.Row.Facts.EffectivePrice),
            "price_desc" => scored.OrderByDescending(x => x.Rep.Row.Facts.EffectivePrice),
            "attribute_asc" => scored.OrderBy(x => NumericAttribute(x.Product, sort.AttributeKey!) is null).ThenBy(x => NumericAttribute(x.Product, sort.AttributeKey!)),
            "attribute_desc" => scored.OrderBy(x => NumericAttribute(x.Product, sort.AttributeKey!) is null).ThenByDescending(x => NumericAttribute(x.Product, sort.AttributeKey!)),
            _ => scored.OrderBy(x => x.Score is null),
        };
        ordered = ordered.ThenByDescending(x => x.Score ?? double.MinValue);
        if (preference is not null) ordered = ordered.ThenByDescending(x => preference[x.Product.Product.Facts.ProductId]);

        var basis = sort.By != "relevance" ? sort.By : preference is null ? "semantic" : "semantic+preferences";
        return ordered.ThenBy(x => x.Product.Product.Facts.ProductId)
            .Select(x =>
            {
                var id = x.Product.Product.Facts.ProductId;
                var distance = x.Product.Product.SemanticDistance;
                return new RankedProduct(Reorder(x.Product, x.Rep), new CandidateRanking(basis,
                    distance is null ? SemanticStatuses.Unindexed : SemanticStatuses.Ranked,
                    distance is null ? null : Math.Round(distance.Value, 6),
                    semantic.TryGetValue(id, out var s) ? Math.Round(s, 6) : null,
                    preference is null ? null : Math.Round(preference[id], 6),
                    x.Score is { } score ? Math.Round(score, 6) : null));
            })
            .ToList();
    }

    private static IEnumerable<(EvaluatedProduct Product, EligibleVariant Rep)> StructuredOrder(
        List<(EvaluatedProduct Product, EligibleVariant Rep)> rows, SearchPlan plan)
    {
        var sort = plan.Intent.Sort;
        var ordering = plan.Intent.Preferences.FirstOrDefault(p => p.Operator is "lower" or "higher");
        IOrderedEnumerable<(EvaluatedProduct Product, EligibleVariant Rep)> ordered = sort.By switch
        {
            "price_asc" => rows.OrderBy(x => x.Rep.Row.Facts.EffectivePrice),
            "price_desc" => rows.OrderByDescending(x => x.Rep.Row.Facts.EffectivePrice),
            "attribute_asc" => rows.OrderBy(x => NumericAttribute(x.Product, sort.AttributeKey!) is null)
                .ThenBy(x => NumericAttribute(x.Product, sort.AttributeKey!)),
            "attribute_desc" => rows.OrderBy(x => NumericAttribute(x.Product, sort.AttributeKey!) is null)
                .ThenByDescending(x => NumericAttribute(x.Product, sort.AttributeKey!)),
            _ => rows.OrderByDescending(x => x.Rep.PreferencesMatched),
        };
        if (sort.By == "relevance" && ordering is not null)
        {
            ordered = ordered.ThenBy(x => PreferenceValue(x, ordering) is null);
            ordered = ordering.Operator == "lower" ? ordered.ThenBy(x => PreferenceValue(x, ordering)) : ordered.ThenByDescending(x => PreferenceValue(x, ordering));
        }
        return ordered.ThenBy(x => x.Product.Product.Facts.ProductId);
    }

    /// <summary>Rank percentile 1 − (rank−1)/(n−1) of the cosine distance (smaller = closer); ties share the average rank; n = 1 → 1.</summary>
    public static Dictionary<long, double> SemanticComponents(IReadOnlyList<(long ProductId, double Distance)> distances)
    {
        var result = new Dictionary<long, double>();
        var sorted = distances.OrderBy(d => d.Distance).ThenBy(d => d.ProductId).ToList();
        var n = sorted.Count;
        for (var start = 0; start < n;)
        {
            var end = start;
            while (end + 1 < n && sorted[end + 1].Distance == sorted[start].Distance) end++;
            var averageRank = (start + end) / 2.0 + 1; // 1-based
            var component = n == 1 ? 1.0 : 1.0 - (averageRank - 1) / (n - 1);
            for (var k = start; k <= end; k++) result[sorted[k].ProductId] = component;
            start = end + 1;
        }
        return result;
    }

    /// <summary>Mean structured preference score per product (null when there are no structured preferences).</summary>
    private static Dictionary<long, double>? PreferenceComponents(List<(EvaluatedProduct Product, EligibleVariant Rep)> rows, SearchPlan plan)
    {
        var preferences = plan.Intent.Preferences.Where(p => p.Scope != RequirementScopes.Text).ToList();
        if (preferences.Count == 0) return null;
        var totals = rows.ToDictionary(x => x.Product.Product.Facts.ProductId, _ => 0.0);
        foreach (var p in preferences)
        {
            if (p.Operator is "lower" or "higher")
            {
                var values = rows.Select(x => (Id: x.Product.Product.Facts.ProductId, Value: PreferenceValue(x, p))).ToList();
                var known = values.Where(v => v.Value is not null).Select(v => v.Value!.Value).ToList();
                if (known.Count == 0) continue;
                var (min, max) = (known.Min(), known.Max());
                foreach (var (id, value) in values)
                {
                    if (value is not { } v) continue; // missing = 0, never a bonus
                    totals[id] += max == min ? 1.0 : (double)(p.Operator == "lower" ? (max - v) / (max - min) : (v - min) / (max - min));
                }
            }
            else
            {
                foreach (var x in rows)
                    if (EligibilityEvaluator.Evaluate(p, plan, x.Product.Product.Facts, x.Rep.Row.Facts).Status == TruthStatuses.Verified)
                        totals[x.Product.Product.Facts.ProductId] += 1.0;
            }
        }
        return totals.ToDictionary(t => t.Key, t => t.Value / preferences.Count);
    }

    private static decimal? PreferenceValue((EvaluatedProduct Product, EligibleVariant Rep) x, Requirement preference) =>
        preference.Key == SearchFields.EffectivePrice ? x.Rep.Row.Facts.EffectivePrice : NumericAttribute(x.Product, preference.Key);

    private static EvaluatedProduct Reorder(EvaluatedProduct product, EligibleVariant representative) =>
        product with { Eligible = [representative, .. product.Eligible.Where(v => v != representative)] };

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

    private static SearchCandidate BuildCandidate(RankedProduct ranked, SearchPlan plan, int rank)
    {
        var product = ranked.Product;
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
        // Then every other attribute the product has: the answer may describe and compare products only from facts it was
        // given (G5), so the facts carry the whole product, not only the requested fields.
        if (p.Facts.Attributes.ValueKind == JsonValueKind.Object)
            keys.AddRange(p.Facts.Attributes.EnumerateObject().Select(a => a.Name)
                .Where(k => plan.Definitions.ContainsKey(k) && !keys.Contains(k)).Order(StringComparer.Ordinal));
        var facts = ResultViews.Facts(p, representative.Row.Facts, keys, plan.Definitions, productVersion);

        return new SearchCandidate(
            p.Facts.ProductId.ToString(CultureInfo.InvariantCulture), p.Facts.Slug, p.NameHe, p.PrimaryCategorySlug,
            product.Qualified ? MatchClasses.StructuredPass : MatchClasses.TextPending,
            productVersion, product.Eligible.Count, product.Eligible.Count > shown.Count, variants,
            representative.Row.Facts.VariantId.ToString(CultureInfo.InvariantCulture), matches, facts, rank, representative.PreferencesMatched,
            ranked.Ranking, p.DescriptionHe);
    }
}

/// <summary>
/// The residual semantic need (spec §11.2), derived by code from the validated intent: the explicit <c>semanticQuery</c>, or
/// else the preserved text requirements (musts and preferences). Exact filters (price, codes, sizes) are never part of it.
/// The query key binds a query vector to this exact text, so a vector computed for other words is rejected.
/// </summary>
public static class SemanticNeed
{
    public static SemanticQueryText? Derive(NormalizedIntent intent)
    {
        if (!string.IsNullOrWhiteSpace(intent.SemanticQuery)) return Make(intent.SemanticQuery.Trim(), "semantic_query");
        var texts = intent.Branches.SelectMany(b => b.Requirements).Concat(intent.Preferences)
            .Where(r => r.Scope == RequirementScopes.Text)
            .Select(r => ((string)r.Value.Value!).Trim())
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return texts.Count == 0 ? null : Make(string.Join(" ; ", texts), "text_requirements");
    }

    public static string QueryKey(string text) =>
        "q-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.Normalize(NormalizationForm.FormC))))[..16];

    private static SemanticQueryText Make(string text, string source) => new(QueryKey(text), text, source);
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
