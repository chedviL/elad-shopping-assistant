using Shopping.Application.Search;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Common;

namespace Shopping.Application.Catalog;

public sealed record VariantInput(
    string Sku, string? ColorCode, string? SizeSystem, string? SizeLabel,
    decimal Price, decimal? SalePrice, int StockQuantity, bool IsActive = true);

public sealed record ImageInput(string StorageKey, string? ColorCode, string AltText, int DisplayOrder, bool IsPrimary);

/// <summary>One description replacement: the text expected in the database now, and its new value.</summary>
public sealed record DescriptionChange(string Slug, string ExpectedDescriptionHe, string NewDescriptionHe);

/// <summary>Updated = descriptions replaced; AlreadyCurrent = already had the new text; DocumentsChanged = search documents with a new hash.</summary>
public sealed record DescriptionUpdateReport(int Updated, int AlreadyCurrent, int DocumentsChanged);

public sealed record CreateProductCommand(
    string Slug,
    string PrimaryCategorySlug,
    IReadOnlyList<string> AdditionalCategorySlugs,
    string NameHe,
    string DescriptionHe,
    ProductAttributes Attributes,
    IReadOnlyList<VariantInput> Variants,
    IReadOnlyList<ImageInput> Images,
    bool Publish);

/// <summary>
/// Product write use cases. Every operation that touches more than one row runs in one transaction
/// under the catalog write lock, re-validates the product against the current rules
/// (<see cref="CatalogConsistency"/>) and refreshes its search document in the same commit.
/// Contracts use stable codes (slugs, SKUs, color codes, size system + label), never database ids.
/// </summary>
public sealed class ProductService(ICatalogStore store, SearchDocumentService documents, TimeProvider clock)
{
    /// <summary>Creates a product with its initial variants, images and memberships atomically. Returns its id.</summary>
    public async Task<long> CreateAsync(CreateProductCommand command, CancellationToken ct)
    {
        long id = 0;
        await store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var now = clock.GetUtcNow();
            var slug = CatalogFormats.Slug(command.Slug, "Product slug");
            if (await store.ProductSlugExistsAsync(slug, tx))
                throw new DomainRuleException("duplicate_product_slug", $"Product '{slug}' already exists.");

            var primary = snapshot.RequireCategory(command.PrimaryCategorySlug);
            var product = new Product(slug, primary.Id, command.NameHe, command.DescriptionHe, command.Attributes, now);

            foreach (var additionalSlug in command.AdditionalCategorySlugs)
                product.AddAdditionalCategory(snapshot.RequireCategory(additionalSlug).Id, now);

            var skus = command.Variants.Select(v => CatalogFormats.Sku(v.Sku)).ToList();
            var takenSkus = await store.FindExistingSkusAsync(skus, tx);
            if (takenSkus.Count > 0)
                throw new DomainRuleException("duplicate_sku", $"SKU already exists: {string.Join(", ", takenSkus)}.");
            foreach (var variant in command.Variants) AddVariant(product, variant, snapshot, now);

            var keys = command.Images.Select(i => CatalogFormats.StorageKey(i.StorageKey)).ToList();
            var takenKeys = await store.FindExistingStorageKeysAsync(keys, tx);
            if (takenKeys.Count > 0)
                throw new DomainRuleException("duplicate_storage_key", $"Image already used: {string.Join(", ", takenKeys)}.");
            foreach (var image in command.Images) AddImage(product, image, snapshot);

            if (command.Publish) product.Publish(now);
            CatalogConsistency.EnsureValid(product, snapshot);

            store.Add(product);
            await store.SaveChangesAsync(tx); // assigns the product id
            await documents.RefreshAsync([product], snapshot, tx);
            await store.SaveChangesAsync(tx);
            id = product.Id;
        }, ct);
        return id;
    }

    /// <summary>Publication requires a complete, valid attribute set and at least one active variant.</summary>
    public Task PublishAsync(string slug, CancellationToken ct) =>
        MutateAsync(slug, (product, _, now) => product.Publish(now), ct);

    public Task UnpublishAsync(string slug, CancellationToken ct) =>
        MutateAsync(slug, (product, _, now) => product.Unpublish(now), ct);

    public Task UpdateDetailsAsync(string slug, string nameHe, string descriptionHe, CancellationToken ct) =>
        MutateAsync(slug, (product, _, now) => product.UpdateDetails(nameHe, descriptionHe, now), ct);

    /// <summary>
    /// Replaces the descriptions of many products in ONE transaction under the catalog write lock (all or none),
    /// e.g. a reviewed catalog release that changes only descriptionHe. Each change carries the description it
    /// expects to replace: a product whose current text is neither the expected nor the new text is rejected
    /// (<c>description_precondition_failed</c>), so a later manual edit is never overwritten silently. A product
    /// that already has the new text is counted as already current (re-runs change nothing). Search documents
    /// of the changed products are rebuilt in the same commit.
    /// </summary>
    public async Task<DescriptionUpdateReport> UpdateDescriptionsAsync(IReadOnlyList<DescriptionChange> changes, CancellationToken ct)
    {
        var duplicate = changes.GroupBy(c => c.Slug, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new DomainRuleException("duplicate_product_slug", $"Product '{duplicate.Key}' appears more than once.");

        DescriptionUpdateReport report = new(0, 0, 0);
        await store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var now = clock.GetUtcNow();
            var changed = new List<Product>();
            var alreadyCurrent = 0;
            foreach (var change in changes)
            {
                var product = await store.FindProductBySlugAsync(CatalogFormats.Slug(change.Slug, "Product slug"), tx)
                    ?? throw new DomainRuleException("product_not_found", $"Product '{change.Slug}' does not exist.");
                var target = CatalogFormats.RequiredText(change.NewDescriptionHe, "Product description", Product.DescriptionMaxLength);
                if (product.DescriptionHe == target) { alreadyCurrent++; continue; }
                var expected = CatalogFormats.RequiredText(change.ExpectedDescriptionHe, "Product description", Product.DescriptionMaxLength);
                if (product.DescriptionHe != expected)
                    throw new DomainRuleException("description_precondition_failed",
                        $"Product '{product.Slug}' has a description that is neither the expected old text nor the new text; nothing was changed.");

                product.UpdateDetails(product.NameHe, target, now);
                CatalogConsistency.EnsureValid(product, snapshot);
                changed.Add(product);
            }

            var before = (await store.FindSearchDocumentsAsync(changed.Select(p => p.Id).ToList(), tx))
                .ToDictionary(d => d.Key, d => d.Value.ContentHash);
            await documents.RefreshAsync(changed, snapshot, tx);
            var after = await store.FindSearchDocumentsAsync(changed.Select(p => p.Id).ToList(), tx);
            var documentsChanged = changed.Count(p => !before.TryGetValue(p.Id, out var hash) || after[p.Id].ContentHash != hash);
            await store.SaveChangesAsync(tx);
            report = new DescriptionUpdateReport(changed.Count, alreadyCurrent, documentsChanged);
        }, ct);
        return report;
    }

    public Task SetAttributesAsync(string slug, ProductAttributes attributes, CancellationToken ct) =>
        MutateAsync(slug, (product, _, now) => product.SetAttributes(attributes, now), ct);

    /// <summary>
    /// Changes the primary category. The product is re-validated against the NEW category's effective
    /// attributes and size systems; an incompatible change is rejected rather than leaving an invalid product.
    /// </summary>
    public Task ChangePrimaryCategoryAsync(string slug, string categorySlug, CancellationToken ct) =>
        MutateAsync(slug, (product, snapshot, now) =>
            product.ChangePrimaryCategory(snapshot.RequireCategory(categorySlug).Id, now), ct);

    public Task AddAdditionalCategoryAsync(string slug, string categorySlug, CancellationToken ct) =>
        MutateAsync(slug, (product, snapshot, now) =>
            product.AddAdditionalCategory(snapshot.RequireCategory(categorySlug).Id, now), ct);

    public Task RemoveAdditionalCategoryAsync(string slug, string categorySlug, CancellationToken ct) =>
        MutateAsync(slug, (product, snapshot, now) =>
            product.RemoveAdditionalCategory(snapshot.RequireCategory(categorySlug).Id, now), ct);

    public async Task AddVariantAsync(string slug, VariantInput variant, CancellationToken ct)
    {
        var sku = CatalogFormats.Sku(variant.Sku);
        await MutateAsync(slug, async (product, snapshot, now, tx) =>
        {
            if ((await store.FindExistingSkusAsync([sku], tx)).Count > 0)
                throw new DomainRuleException("duplicate_sku", $"SKU {sku} already exists.");
            AddVariant(product, variant, snapshot, now);
        }, ct);
    }

    public async Task AddImageAsync(string slug, ImageInput image, CancellationToken ct)
    {
        var key = CatalogFormats.StorageKey(image.StorageKey);
        await MutateAsync(slug, async (product, snapshot, _, tx) =>
        {
            if ((await store.FindExistingStorageKeysAsync([key], tx)).Count > 0)
                throw new DomainRuleException("duplicate_storage_key", $"Image {key} is already used.");
            AddImage(product, image, snapshot);
        }, ct);
    }

    /// <summary>Deactivating the last active variant of a published product is rejected.</summary>
    public async Task SetVariantActiveAsync(string sku, bool isActive, CancellationToken ct)
    {
        await store.InTransactionAsync(async tx =>
        {
            var product = await store.FindProductBySkuAsync(CatalogFormats.Sku(sku), tx)
                ?? throw new DomainRuleException("variant_not_found", $"SKU {sku} does not exist.");
            product.SetVariantActive(sku, isActive, clock.GetUtcNow());
            await store.SaveChangesAsync(tx);
        }, ct);
    }

    /// <summary>
    /// Price changes touch one row and are protected by CHECK constraints; they do not change the
    /// search document, so no lock and no re-embedding.
    /// </summary>
    public async Task UpdateVariantPricingAsync(string sku, decimal price, decimal? salePrice, CancellationToken ct)
    {
        var product = await store.FindProductBySkuAsync(CatalogFormats.Sku(sku), ct)
            ?? throw new DomainRuleException("variant_not_found", $"SKU {sku} does not exist.");
        product.GetVariant(sku).SetPricing(price, salePrice, clock.GetUtcNow());
        await store.SaveChangesAsync(ct);
    }

    public async Task SetVariantStockAsync(string sku, int quantity, CancellationToken ct)
    {
        var product = await store.FindProductBySkuAsync(CatalogFormats.Sku(sku), ct)
            ?? throw new DomainRuleException("variant_not_found", $"SKU {sku} does not exist.");
        product.GetVariant(sku).SetStock(quantity, clock.GetUtcNow());
        await store.SaveChangesAsync(ct);
    }

    private Task MutateAsync(string slug, Action<Product, CatalogSnapshot, DateTimeOffset> change, CancellationToken ct) =>
        MutateAsync(slug, (product, snapshot, now, _) =>
        {
            change(product, snapshot, now);
            return Task.CompletedTask;
        }, ct);

    /// <summary>Load → change → validate against current rules → refresh document → save, in one transaction.</summary>
    private Task MutateAsync(string slug, Func<Product, CatalogSnapshot, DateTimeOffset, CancellationToken, Task> change, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var product = await store.FindProductBySlugAsync(CatalogFormats.Slug(slug, "Product slug"), tx)
                ?? throw new DomainRuleException("product_not_found", $"Product '{slug}' does not exist.");

            await change(product, snapshot, clock.GetUtcNow(), tx);
            CatalogConsistency.EnsureValid(product, snapshot);
            await documents.RefreshAsync([product], snapshot, tx);
            await store.SaveChangesAsync(tx);
        }, ct);

    private static void AddVariant(Product product, VariantInput input, CatalogSnapshot snapshot, DateTimeOffset now)
    {
        var color = input.ColorCode is null ? null : snapshot.RequireColor(input.ColorCode);
        Size? size = null;
        if (input.SizeSystem is not null || input.SizeLabel is not null)
        {
            if (input.SizeSystem is null || input.SizeLabel is null)
                throw new DomainRuleException("invalid_size", "A size needs both a size system and a label.");
            size = snapshot.RequireSize(input.SizeSystem, input.SizeLabel);
            var allowed = snapshot.Tree.AllowedSizeSystems(product.PrimaryCategoryId);
            if (!allowed.Contains(size.SizeSystem))
                throw new DomainRuleException("size_system_not_allowed",
                    $"Size system '{size.SizeSystem}' is not allowed for this product's primary category.");
        }
        product.AddVariant(input.Sku, color, size, input.Price, input.SalePrice, input.StockQuantity, input.IsActive, now);
    }

    private static void AddImage(Product product, ImageInput input, CatalogSnapshot snapshot)
    {
        var colorId = input.ColorCode is null ? (long?)null : snapshot.RequireColor(input.ColorCode).Id;
        product.AddImage(input.StorageKey, colorId, input.AltText, input.DisplayOrder, input.IsPrimary);
    }
}
