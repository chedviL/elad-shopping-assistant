using Shopping.Application.Search;
using Shopping.Domain.Catalog;
using Shopping.Domain.Common;

namespace Shopping.Application.Catalog;

public sealed record CreateCategoryCommand(
    string Slug,
    string? ParentSlug,
    string NameHe,
    string? DescriptionHe,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyList<string>? AllowedSizeSystems);

/// <summary>
/// Category hierarchy use cases. Changes that alter what a product inherits (move, size systems)
/// re-validate every affected product and are rejected if any would become invalid. Changes that
/// alter document text (name, move) refresh the affected search documents in the same commit.
/// Deactivation hides the category (and its subtree) from navigation without touching products.
/// </summary>
public sealed class CategoryService(ICatalogStore store, SearchDocumentService documents)
{
    public async Task<long> CreateAsync(CreateCategoryCommand command, CancellationToken ct)
    {
        long id = 0;
        await store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var slug = CatalogFormats.Slug(command.Slug, "Category slug");
            if (snapshot.Categories.Any(c => c.Slug == slug))
                throw new DomainRuleException("duplicate_category_slug", $"Category '{slug}' already exists.");

            long? parentId = command.ParentSlug is null ? null : snapshot.RequireCategory(command.ParentSlug).Id;
            var category = new Category(slug, command.NameHe, command.DescriptionHe, command.DisplayOrder, parentId,
                command.AllowedSizeSystems, command.IsActive);
            store.Add(category);
            await store.SaveChangesAsync(tx);
            id = category.Id;
        }, ct);
        return id;
    }

    /// <summary>Renaming changes category paths in search documents of the whole subtree.</summary>
    public Task UpdateAsync(string slug, string nameHe, string? descriptionHe, int displayOrder, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var category = snapshot.RequireCategory(slug);
            var renamed = category.NameHe != CatalogFormats.RequiredText(nameHe, "Category name", Category.NameMaxLength);
            category.Rename(nameHe);
            category.SetDescription(descriptionHe);
            category.SetDisplayOrder(displayOrder);

            if (renamed)
            {
                var affected = await store.ListProductsInCategoriesAsync(snapshot.Tree.SelfAndDescendants(category.Id), tx);
                await documents.RefreshAsync(affected, snapshot, tx);
            }
            await store.SaveChangesAsync(tx);
        }, ct);

    public Task SetActiveAsync(string slug, bool isActive, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            snapshot.RequireCategory(slug).SetActive(isActive);
            await store.SaveChangesAsync(tx);
        }, ct);

    /// <summary>
    /// Moves a category (with its subtree) under a new parent (null = root).
    /// Safe-move rules: no self-parenting, no move under a descendant (cycle), every product whose
    /// primary category is in the subtree must stay valid under the NEW inherited attributes and size
    /// systems, and affected search documents become pending in the same transaction.
    /// </summary>
    public Task MoveAsync(string slug, string? newParentSlug, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var category = snapshot.RequireCategory(slug);
            long? newParentId = newParentSlug is null ? null : snapshot.RequireCategory(newParentSlug).Id;

            snapshot.Tree.EnsureCanMove(category.Id, newParentId);
            category.MoveTo(newParentId);
            snapshot.RebuildTree();

            var subtree = snapshot.Tree.SelfAndDescendants(category.Id);
            CatalogConsistency.EnsureStillValid(await store.ListProductsByPrimaryCategoryAsync(subtree, tx), snapshot);
            await documents.RefreshAsync(await store.ListProductsInCategoriesAsync(subtree, tx), snapshot, tx);
            await store.SaveChangesAsync(tx);
        }, ct);

    /// <summary>NULL = inherit from the parent; empty = no sizes allowed.</summary>
    public Task SetAllowedSizeSystemsAsync(string slug, IReadOnlyList<string>? sizeSystems, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var category = snapshot.RequireCategory(slug);
            category.SetAllowedSizeSystems(sizeSystems);
            snapshot.RebuildTree();

            var subtree = snapshot.Tree.SelfAndDescendants(category.Id);
            CatalogConsistency.EnsureStillValid(await store.ListProductsByPrimaryCategoryAsync(subtree, tx), snapshot);
            await store.SaveChangesAsync(tx);
        }, ct);

    /// <summary>
    /// Physical deletion is only for mistakes: a category with children, products (primary or additional)
    /// or attribute links is never deleted (the foreign keys are RESTRICT as a second line of defense).
    /// Retire categories with <see cref="SetActiveAsync"/> instead.
    /// </summary>
    public Task DeleteAsync(string slug, CancellationToken ct) =>
        store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var category = snapshot.RequireCategory(slug);
            if (snapshot.Tree.SelfAndDescendants(category.Id).Count > 1)
                throw new DomainRuleException("category_has_children", "Move or delete the child categories first.");
            if ((await store.ListProductsInCategoriesAsync([category.Id], tx)).Count > 0)
                throw new DomainRuleException("category_has_products", "The category still has products; deactivate it instead.");
            if (snapshot.Links.Any(l => l.CategoryId == category.Id))
                throw new DomainRuleException("category_has_attributes", "Remove the category's attribute links first.");
            store.Remove(category);
            await store.SaveChangesAsync(tx);
        }, ct);
}
