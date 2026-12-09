using System.Globalization;
using Shopping.Application.Catalog;
using Shopping.Application.Catalog.Import;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;

namespace Shopping.CatalogTool.Validation;

/// <summary>
/// Rules against the TARGET database (read-only):
/// U-12 — every registry entity that already exists in the database is identical to the file (the import never
///        updates, so a difference would silently survive);
/// U-11 — products: all present = the file was imported before (skipped, info); some present = error.
/// </summary>
internal static class DatabaseChecks
{
    public sealed record Result(List<ValidationIssue> Issues, bool ProductsAlreadyImported, int ExistingRegistryEntities);

    public static async Task<Result> RunAsync(ICatalogStore store, CatalogImportFile registry, string registryName,
        CatalogImportFile products, string productsName, CancellationToken ct)
    {
        var issues = new List<ValidationIssue>();
        var snapshot = await store.LoadSnapshotAsync(ct);
        var existing = 0;
        void Differs(string entity, string what, string expected, string actual) =>
            issues.Add(new ValidationIssue("U-12", Severity.Error, registryName, null, entity,
                $"Registry in the database differs from the file ({what}); the import never updates existing entities.", expected, actual));

        foreach (var c in registry.Colors ?? [])
        {
            var db = snapshot.Colors.FirstOrDefault(x => x.Code == c.Code);
            if (db is null) continue;
            existing++;
            var file = new Color(c.Code, c.NameHe, c.ColorFamily, c.HexCode);
            if ((db.NameHe, db.ColorFamily, db.HexCode) != (file.NameHe, file.ColorFamily, file.HexCode))
                Differs($"color:{c.Code}", "color", $"{file.NameHe}|{file.ColorFamily}|{file.HexCode}", $"{db.NameHe}|{db.ColorFamily}|{db.HexCode}");
        }
        foreach (var s in registry.Sizes ?? [])
        {
            var db = snapshot.Sizes.FirstOrDefault(x => x.SizeSystem == s.SizeSystem && x.Label == s.Label);
            if (db is null) continue;
            existing++;
            if (db.SortOrder != s.SortOrder)
                Differs($"size:{s.SizeSystem}/{s.Label}", "sortOrder", s.SortOrder.ToString(CultureInfo.InvariantCulture), db.SortOrder.ToString(CultureInfo.InvariantCulture));
        }
        foreach (var a in registry.AttributeDefinitions ?? [])
        {
            var db = snapshot.Definitions.FirstOrDefault(x => x.Key == a.Key);
            if (db is null) continue;
            existing++;
            var file = new AttributeDefinition(a.Key, a.LabelHe, a.Description, AttributeDataTypes.Parse(a.DataType), a.AllowedValues, a.Unit,
                a.Synonyms, a.IsFilterable, a.IsSearchable);
            if (Describe(db) != Describe(file)) Differs($"attribute:{a.Key}", "attribute definition", Describe(file), Describe(db));
        }
        var byId = snapshot.Categories.ToDictionary(c => c.Id);
        foreach (var c in registry.Categories ?? [])
        {
            var db = snapshot.Categories.FirstOrDefault(x => x.Slug == c.Slug);
            if (db is null) continue;
            existing++;
            var dbParent = db.ParentId is { } pid ? byId[pid].Slug : null;
            var fileSystems = c.AllowedSizeSystems?.Distinct().Order(StringComparer.Ordinal).ToArray();
            string Text(string? parent, string name, string? desc, int order, bool active, string[]? systems) =>
                $"{parent}|{name}|{desc}|{order}|{active}|{(systems is null ? "null" : string.Join(",", systems))}";
            var expected = Text(c.ParentSlug, c.NameHe.Trim(), c.DescriptionHe, c.DisplayOrder, c.IsActive, fileSystems);
            var actual = Text(dbParent, db.NameHe, db.DescriptionHe, db.DisplayOrder, db.IsActive, db.AllowedSizeSystems);
            if (expected != actual) Differs($"category:{c.Slug}", "category", expected, actual);

            var dbLinks = snapshot.Links.Where(l => l.CategoryId == db.Id)
                .Select(l => $"{snapshot.DefinitionsById[l.AttributeId].Key}:{l.IsRequired}:{l.DisplayOrder}").Order(StringComparer.Ordinal).ToList();
            var fileLinks = (c.Attributes ?? []).Select(l => $"{l.Key}:{l.IsRequired}:{l.DisplayOrder}").Order(StringComparer.Ordinal).ToList();
            if (!dbLinks.SequenceEqual(fileLinks)) Differs($"category:{c.Slug}", "attribute assignments", string.Join(",", fileLinks), string.Join(",", dbLinks));
        }

        var slugs = (products.Products ?? []).Select(p => p.Slug.Trim()).ToList();
        var present = new List<string>();
        foreach (var slug in slugs)
            if (await store.ProductSlugExistsAsync(slug, ct)) present.Add(slug);
        var all = slugs.Count > 0 && present.Count == slugs.Count;
        if (present.Count > 0 && !all)
            issues.Add(new ValidationIssue("U-11", Severity.Error, productsName, null, "products",
                "Some products of this file already exist in the database (partial earlier import or a slug collision).",
                $"0 or {slugs.Count}", $"{present.Count}: {string.Join(",", present.Take(5))}"));
        return new Result(issues, all, existing);
    }

    private static string Describe(AttributeDefinition d) =>
        string.Join("|", d.LabelHe, d.Description, d.DataType, d.Unit ?? "null", d.IsFilterable, d.IsSearchable, d.IsActive,
            string.Join(",", (d.AllowedValues ?? []).Select(v => $"{v.Value}={v.LabelHe}")), string.Join(",", d.Synonyms));
}
