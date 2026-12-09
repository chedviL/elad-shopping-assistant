using Shopping.Application.Search;
using Shopping.Domain.Attributes;
using Shopping.Domain.Common;

namespace Shopping.Application.Catalog;

public sealed record CreateAttributeCommand(
    string Key,
    string LabelHe,
    string Description,
    string DataType,
    IReadOnlyList<AllowedValue>? AllowedValues,
    string? Unit,
    IReadOnlyList<string>? Synonyms,
    bool IsFilterable,
    bool IsSearchable);

/// <summary>
/// The effective definition of an attribute for one category, in the shape a future model-facing
/// schema tool (GET /internal/catalog/schema) will return. Stable keys and value codes only.
/// </summary>
public sealed record EffectiveAttributeInfo(
    string Key,
    string LabelHe,
    string Description,
    string DataType,
    IReadOnlyList<AllowedValue>? AllowedValues,
    string? Unit,
    IReadOnlyList<string> Synonyms,
    bool IsFilterable,
    bool IsSearchable,
    bool IsRequired,
    int DisplayOrder,
    string DeclaredInCategory);

/// <summary>
/// Attribute Registry use cases. Every change that could affect stored products is validated
/// against those products first; changes that affect document text refresh their search documents.
/// </summary>
public sealed class AttributeRegistryService(ICatalogStore store, SearchDocumentService documents)
{
    public async Task<long> CreateDefinitionAsync(CreateAttributeCommand command, CancellationToken ct)
    {
        long id = 0;
        await store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var definition = new AttributeDefinition(command.Key, command.LabelHe, command.Description,
                AttributeDataTypes.Parse(command.DataType), command.AllowedValues, command.Unit, command.Synonyms,
                command.IsFilterable, command.IsSearchable);
            if (snapshot.Definitions.Any(d => d.Key == definition.Key))
                throw new DomainRuleException("duplicate_attribute_key", $"Attribute '{definition.Key}' already exists.");
            store.Add(definition);
            await store.SaveChangesAsync(tx);
            id = definition.Id;
        }, ct);
        return id;
    }

    /// <summary>Label/searchability changes alter document text of every product that has the attribute.</summary>
    public Task UpdateMetadataAsync(string key, string labelHe, string description, IReadOnlyList<string>? synonyms,
        bool isFilterable, bool isSearchable, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            snapshot.RequireDefinition(key).UpdateMetadata(labelHe, description, synonyms, isFilterable, isSearchable);
            await documents.RefreshAsync(await store.ListProductsWithAttributeAsync(key, tx), snapshot, tx);
            await store.SaveChangesAsync(tx);
        }, ct);

    /// <summary>Rejected if any stored product value would stop being allowed.</summary>
    public Task SetAllowedValuesAsync(string key, IReadOnlyList<AllowedValue> values, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            snapshot.RequireDefinition(key).SetAllowedValues(values);
            var users = await store.ListProductsWithAttributeAsync(key, tx);
            CatalogConsistency.EnsureStillValid(users, snapshot);
            await documents.RefreshAsync(users, snapshot, tx);
            await store.SaveChangesAsync(tx);
        }, ct);

    /// <summary>Only an unused, unassigned attribute can be retired (so no product silently loses meaning).</summary>
    public Task DeactivateAsync(string key, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var definition = snapshot.RequireDefinition(key);
            if (snapshot.Links.Any(l => l.AttributeId == definition.Id))
                throw new DomainRuleException("attribute_in_use", "Unassign the attribute from all categories first.");
            if ((await store.ListProductsWithAttributeAsync(definition.Key, tx)).Count > 0)
                throw new DomainRuleException("attribute_in_use", "Products still store values for this attribute.");
            definition.Deactivate();
            await store.SaveChangesAsync(tx);
        }, ct);

    /// <summary>
    /// Links an attribute to a category (or updates the link). Products whose primary category is in the
    /// subtree are re-validated: making an attribute required is rejected while a published product lacks it.
    /// </summary>
    public Task AssignAsync(string categorySlug, string key, bool isRequired, int displayOrder, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var category = snapshot.RequireCategory(categorySlug);
            var definition = snapshot.RequireDefinition(key);
            if (!definition.IsActive)
                throw new DomainRuleException("inactive_attribute", $"Attribute '{key}' is not active.");

            var link = snapshot.Links.FirstOrDefault(l => l.CategoryId == category.Id && l.AttributeId == definition.Id);
            if (link is null)
            {
                link = new CategoryAttribute(category.Id, definition.Id, isRequired, displayOrder);
                snapshot.Links.Add(link);
                store.Add(link);
            }
            else
            {
                link.Update(isRequired, displayOrder);
            }

            var affected = await store.ListProductsByPrimaryCategoryAsync(snapshot.Tree.SelfAndDescendants(category.Id), tx);
            CatalogConsistency.EnsureStillValid(affected, snapshot);
            await documents.RefreshAsync(affected, snapshot, tx);
            await store.SaveChangesAsync(tx);
        }, ct);

    /// <summary>Rejected while a product in the subtree stores a value that would become inapplicable.</summary>
    public Task UnassignAsync(string categorySlug, string key, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var category = snapshot.RequireCategory(categorySlug);
            var definition = snapshot.RequireDefinition(key);
            var link = snapshot.Links.FirstOrDefault(l => l.CategoryId == category.Id && l.AttributeId == definition.Id)
                ?? throw new DomainRuleException("attribute_not_assigned", $"'{key}' is not assigned to '{categorySlug}'.");

            snapshot.Links.Remove(link);
            var affected = await store.ListProductsByPrimaryCategoryAsync(snapshot.Tree.SelfAndDescendants(category.Id), tx);
            CatalogConsistency.EnsureStillValid(affected, snapshot);
            store.Remove(link);
            await documents.RefreshAsync(affected, snapshot, tx);
            await store.SaveChangesAsync(tx);
        }, ct);

    /// <summary>Effective (inherited + resolved) attribute definitions of a category, in display order.</summary>
    public async Task<IReadOnlyList<EffectiveAttributeInfo>> GetEffectiveAttributesAsync(string categorySlug, CancellationToken ct)
    {
        var snapshot = await store.LoadSnapshotAsync(ct);
        var category = snapshot.RequireCategory(categorySlug);
        return snapshot.EffectiveAttributes(category.Id)
            .Select(e => new EffectiveAttributeInfo(
                e.Definition.Key, e.Definition.LabelHe, e.Definition.Description, e.Definition.DataType.ToCode(),
                e.Definition.AllowedValues, e.Definition.Unit, e.Definition.Synonyms, e.Definition.IsFilterable,
                e.Definition.IsSearchable, e.IsRequired, e.DisplayOrder, snapshot.Tree.Get(e.DeclaringCategoryId).Slug))
            .ToList();
    }
}
