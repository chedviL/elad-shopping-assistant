using System.Globalization;
using Shopping.Application.Catalog;
using Shopping.Application.Common;

namespace Shopping.Application.Search.Structured;

/// <summary>
/// get_products (spec §6.4, §6.5.1, §10.4): live details and availability for references Python already resolved from
/// trusted context. Read-only. A hidden or inactive product is reported as unavailable without any of its data; an inactive
/// SKU is never shown as available; a color/size combination the product does not have is not_carried (no invented SKU).
/// </summary>
public sealed class GetProductsService(ICatalogStore store, IStructuredSearchQueries queries, TimeProvider clock)
{
    public const int MaxReferences = 5;
    public const int MaxVariants = 20;
    private static readonly string[] QuestionKinds = ["details", "availability", "compare"];
    private static readonly string[] Origins = ["presented", "current_tool_result"];

    public async Task<GetProductsResult> GetAsync(GetProductsRequest request, CancellationToken ct)
    {
        ToolEnvelope.Validate(request.ContractVersion, request.RequestId, request.ToolCallId, request.OriginalMessage);
        if (request.ResolvedReferences is null || request.ResolvedReferences.Count is 0 or > MaxReferences)
            throw new UnprocessableRequestException("invalid_references", "resolvedReferences", $"1..{MaxReferences} references are required.");
        if (!QuestionKinds.Contains(request.QuestionKind))
            throw new UnprocessableRequestException("invalid_value", "questionKind", $"questionKind must be one of {string.Join(", ", QuestionKinds)}.");

        var catalog = await store.LoadSnapshotAsync(ct);
        var schema = CatalogSchema.Build(catalog);
        ToolEnvelope.CheckSchemaVersion(request.SchemaVersion, schema.SchemaVersion);

        var constraints = new IntentNormalizer(catalog, schema.SchemaVersion)
            .NormalizeVariantConstraints(request.VariantConstraints ?? [], request.OriginalMessageId, request.OriginalMessage,
                request.ContextMessages);
        var emptyIntent = new NormalizedIntent(schema.SchemaVersion, SearchFields.SemanticRulesVersion, [], [], null,
            new IntentSort("relevance", null), new SearchPolicy("recommendable", "public", 1), [], "");
        var plan = SearchPlan.Create(emptyIntent, catalog, constraints);
        var visible = plan.VisibleCategoryIds.ToHashSet();

        var items = new List<ProductItem>();
        for (var i = 0; i < request.ResolvedReferences.Count; i++)
        {
            var reference = request.ResolvedReferences[i];
            var path = $"resolvedReferences[{i}]";
            if (reference is null || !long.TryParse(reference.ProductId, NumberStyles.None, CultureInfo.InvariantCulture, out var productId))
                throw new UnprocessableRequestException("invalid_reference", path + ".productId", "productId must be a catalog id.");
            if (!Origins.Contains(reference.Origin))
                throw new UnprocessableRequestException("invalid_reference", path + ".origin", $"origin must be one of {string.Join(", ", Origins)}.");
            long? variantId = null;
            if (reference.VariantId is not null)
                variantId = long.TryParse(reference.VariantId, NumberStyles.None, CultureInfo.InvariantCulture, out var v)
                    ? v : throw new UnprocessableRequestException("invalid_reference", path + ".variantId", "variantId must be a catalog id.");

            var product = await queries.LoadProductAsync(productId, ct);
            if (product is null || !product.IsActive || !visible.Contains(product.Facts.PrimaryCategoryId))
            {
                // Never disclose anything about a missing, hidden or unpublished product.
                items.Add(new ProductItem(reference.ProductId, null, null, null, null, null, Availabilities.Unavailable, 0, false, [], []));
                continue;
            }

            var all = product.Variants.Select(x => x).ToList();
            var rows = all;
            var shownAndOthers = false;
            if (variantId is not null)
            {
                if (rows.All(x => x.Facts.VariantId != variantId))
                    throw new UnprocessableRequestException("ambiguous_reference", path + ".variantId", "The variant does not belong to this product.");
                // The reference carries the SKU that was shown. Without constraints its availability is that SKU's (price,
                // stock); with constraints ("is it in black?", "size M?") every SKU of the product is checked.
                if (constraints.Count == 0)
                {
                    rows = rows.Where(x => x.Facts.VariantId == variantId).ToList();
                    shownAndOthers = true;
                }
            }
            var matching = rows.Where(x => constraints.All(c =>
                EligibilityEvaluator.Evaluate(c, plan, product.Facts, x.Facts).Status == TruthStatuses.Verified)).ToList();
            var active = matching.Where(x => x.Facts.IsActive).ToList();

            var availability = active.Any(x => x.Facts.StockQuantity > 0) ? Availabilities.Available
                : active.Count > 0 ? Availabilities.OutOfStock
                : matching.Count > 0 ? Availabilities.Unavailable
                : constraints.Count > 0 ? Availabilities.NotCarried
                : Availabilities.Unavailable;

            // Nothing matches the asked combination: list what the product does come in (its active SKUs), marked as such.
            var scope = VariantScopes.Requested;
            if (availability == Availabilities.NotCarried)
            {
                active = rows.Where(x => x.Facts.IsActive).ToList();
                scope = VariantScopes.OtherOptions;
            }
            else if (shownAndOthers)
            {
                // Availability above stays the shown SKU's; the list is the whole product (every color and size), so a
                // general question about its colors or sizes is never answered from the one SKU that was shown.
                active = all.Where(x => x.Facts.IsActive).ToList();
                scope = VariantScopes.ShownAndOthers;
            }
            // Inactive SKUs are not listed: their stock must not be presented as available. The shown SKU (if active) first.
            var shown = active.OrderBy(x => shownAndOthers && x.Facts.VariantId == variantId ? 0 : 1)
                .ThenBy(x => x.Facts.StockQuantity > 0 ? 0 : 1).ThenBy(x => x.Facts.EffectivePrice).ThenBy(x => x.Facts.VariantId)
                .Take(MaxVariants).ToList();
            var productVersion = ResultViews.ProductVersion(product);
            var keys = catalog.EffectiveAttributes(product.Facts.PrimaryCategoryId).Select(a => a.Definition.Key).ToList();
            var facts = ResultViews.Facts(product, null, keys, plan.Definitions, productVersion);
            items.Add(new ProductItem(reference.ProductId, productVersion, product.Facts.Slug, product.NameHe, product.DescriptionHe,
                product.PrimaryCategorySlug, availability, active.Count, active.Count > shown.Count,
                shown.Select(x => ResultViews.Variant(x.Facts, x.ColorNameHe, [])).ToList(), facts, scope));
        }

        return new GetProductsResult(SearchFields.ContractVersion, request.RequestId, request.ToolCallId, "g-" + Guid.NewGuid().ToString("N")[..12],
            schema.SchemaVersion, clock.GetUtcNow(), "success", items, []);
    }
}
