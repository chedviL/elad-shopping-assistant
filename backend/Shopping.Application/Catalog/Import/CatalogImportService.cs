using System.Diagnostics;
using Shopping.Domain.Common;

namespace Shopping.Application.Catalog.Import;

/// <summary>
/// Imports a catalog file through the SAME use cases (and therefore the same validation) as every
/// other write. Properties:
/// - Atomic: the whole file is one transaction; any invalid entity rolls back everything.
/// - Idempotent and insert-only: an entity whose natural key already exists is skipped and reported,
///   never updated or deleted. Re-running the same file changes nothing; data edited in the database
///   after a previous import is never reset.
/// - Product granularity: an existing product slug skips the whole product (its variants and images too).
/// - Dry run (<see cref="DryRunAsync"/>): the real import of several files in ONE transaction under the
///   catalog lock, always rolled back. It proves the files load against the target database and measures time.
/// </summary>
public sealed class CatalogImportService(
    ICatalogStore store,
    CategoryService categories,
    AttributeRegistryService registry,
    ProductService products)
{
    public async Task<CatalogImportReport> ImportAsync(CatalogImportFile file, CancellationToken ct)
    {
        if (file.FormatVersion != CatalogImportFile.SupportedFormatVersion)
            throw new DomainRuleException("unsupported_format_version",
                $"Import format version {file.FormatVersion} is not supported (expected {CatalogImportFile.SupportedFormatVersion}).");

        int colors = 0, sizes = 0, attributes = 0, categoriesCreated = 0, links = 0, productsCreated = 0;
        var skipped = new List<string>();
        var stages = new List<ImportStageTiming>();
        var clock = Stopwatch.StartNew();
        void Stage(string name, int created)
        {
            stages.Add(new ImportStageTiming(name, created, clock.ElapsedMilliseconds));
            clock.Restart();
        }

        await store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);

            foreach (var c in file.Colors ?? [])
            {
                if (snapshot.Colors.Any(x => x.Code == c.Code.Trim())) { skipped.Add($"color:{c.Code}"); continue; }
                var color = new Domain.Catalog.Color(c.Code, c.NameHe, c.ColorFamily, c.HexCode);
                store.Add(color);
                snapshot.Colors.Add(color);
                colors++;
            }

            foreach (var s in file.Sizes ?? [])
            {
                var size = new Domain.Catalog.Size(s.SizeSystem, s.Label, s.SortOrder);
                if (snapshot.Sizes.Any(x => x.SizeSystem == size.SizeSystem && x.Label == size.Label))
                {
                    skipped.Add($"size:{size.SizeSystem}/{size.Label}");
                    continue;
                }
                store.Add(size);
                snapshot.Sizes.Add(size);
                sizes++;
            }
            await store.SaveChangesAsync(tx);
            Stage("colors_and_sizes", colors + sizes);

            foreach (var a in file.AttributeDefinitions ?? [])
            {
                if (snapshot.Definitions.Any(x => x.Key == a.Key.Trim())) { skipped.Add($"attribute:{a.Key}"); continue; }
                await registry.CreateDefinitionAsync(new CreateAttributeCommand(a.Key, a.LabelHe, a.Description, a.DataType,
                    a.AllowedValues, a.Unit, a.Synonyms, a.IsFilterable, a.IsSearchable), tx);
                attributes++;
            }
            Stage("attribute_definitions", attributes);

            foreach (var c in file.Categories ?? [])
            {
                snapshot = await store.LoadSnapshotAsync(tx);
                if (snapshot.Categories.Any(x => x.Slug == c.Slug.Trim()))
                    skipped.Add($"category:{c.Slug}");
                else
                {
                    await categories.CreateAsync(new CreateCategoryCommand(c.Slug, c.ParentSlug, c.NameHe, c.DescriptionHe,
                        c.DisplayOrder, c.IsActive, c.AllowedSizeSystems), tx);
                    categoriesCreated++;
                    snapshot = await store.LoadSnapshotAsync(tx);
                }

                var category = snapshot.RequireCategory(c.Slug);
                foreach (var link in c.Attributes ?? [])
                {
                    var definition = snapshot.RequireDefinition(link.Key);
                    if (snapshot.Links.Any(l => l.CategoryId == category.Id && l.AttributeId == definition.Id))
                    {
                        skipped.Add($"category_attribute:{c.Slug}/{link.Key}");
                        continue;
                    }
                    await registry.AssignAsync(c.Slug, link.Key, link.IsRequired, link.DisplayOrder, tx);
                    links++;
                }
            }

            Stage("categories_and_links", categoriesCreated + links);

            foreach (var p in file.Products ?? [])
            {
                if (await store.ProductSlugExistsAsync(p.Slug.Trim(), tx)) { skipped.Add($"product:{p.Slug}"); continue; }
                await products.CreateAsync(new CreateProductCommand(
                    p.Slug,
                    p.PrimaryCategorySlug,
                    p.AdditionalCategorySlugs ?? [],
                    p.NameHe,
                    p.DescriptionHe,
                    AttributeJson.Parse(p.Attributes),
                    (p.Variants ?? []).Select(v => new VariantInput(v.Sku, v.ColorCode, v.SizeSystem, v.SizeLabel,
                        v.Price, v.SalePrice, v.StockQuantity, v.IsActive)).ToList(),
                    (p.Images ?? []).Select(i => new ImageInput(i.StorageKey, i.ColorCode, i.AltText, i.DisplayOrder, i.IsPrimary)).ToList(),
                    p.IsActive), tx);
                productsCreated++;
            }
            Stage("products", productsCreated);
        }, ct);

        return new CatalogImportReport(colors, sizes, attributes, categoriesCreated, links, productsCreated, skipped, stages);
    }

    /// <summary>
    /// Imports <paramref name="files"/> in order inside one rolled-back transaction (see the class remarks).
    /// The first rule violation throws, exactly as a real import would; nothing is ever committed.
    /// </summary>
    public async Task<IReadOnlyList<CatalogImportReport>> DryRunAsync(IReadOnlyList<CatalogImportFile> files, CancellationToken ct)
    {
        var reports = new List<CatalogImportReport>();
        await store.InRolledBackTransactionAsync(async tx =>
        {
            foreach (var file in files)
                reports.Add(await ImportAsync(file, tx));
        }, ct);
        return reports;
    }
}
