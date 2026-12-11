using System.Text.Json;
using Shopping.Application.Catalog.Import;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Search;

/// <summary>
/// The real R2.2 demo catalog (300 products, 2068 SKUs) imported into a throwaway Testcontainers database through the
/// normal import use case, once per test run. The files are local only (catalog-data/ is git-ignored); scripts/dotnet.ps1
/// mounts them read-only. Without them the R2.2 tests are reported as skipped with the reason — never as passed.
/// </summary>
internal static class R22Catalog
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly Dictionary<string, CatalogDatabase> Databases = [];
    private static R22Oracle? _oracle;

    public static string? DataDirectory
    {
        get
        {
            var fromEnvironment = Environment.GetEnvironmentVariable("CATALOG_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(fromEnvironment)) return Directory.Exists(fromEnvironment) ? fromEnvironment : null;
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                if (Directory.Exists(Path.Combine(dir.FullName, "catalog-data"))) return Path.Combine(dir.FullName, "catalog-data");
            return null;
        }
    }

    private static string RegistryPath(string root) => Path.Combine(root, "registry", "contract-2.1", "catalog-registry.json");
    private static string ProductsPath(string root) => Path.Combine(root, "releases", "r2.2", "catalog-products-r2.2.json");

    /// <summary>The R2.2 catalog in database <paramref name="name"/>, imported once per name (separate names = isolated index state).</summary>
    public static async Task<(CatalogDatabase Db, R22Oracle Oracle)> LoadAsync(PostgresFixture postgres, string name = "r22_search")
    {
        var root = DataDirectory;
        if (root is null || !File.Exists(RegistryPath(root)) || !File.Exists(ProductsPath(root)))
        {
            // scripts/dotnet.ps1 sets REQUIRE_R22_CATALOG=1 whenever it mounts catalog-data/: from then on a missing file
            // is a failure, so a broken mount can never turn the R2.2 suite into a silent skip.
            if (Environment.GetEnvironmentVariable("REQUIRE_R22_CATALOG") == "1")
                Assert.Fail("REQUIRE_R22_CATALOG=1 but the R2.2 catalog files were not found under CATALOG_DATA_DIR.");
            Assert.Skip("R2.2 catalog files are not available (catalog-data/ is local only; see scripts/dotnet.ps1).");
        }

        await Gate.WaitAsync();
        try
        {
            if (!Databases.TryGetValue(name, out var database))
            {
                var db = await postgres.CatalogDatabaseAsync(name, seed: false);
                foreach (var path in new[] { RegistryPath(root), ProductsPath(root) })
                {
                    await using var stream = File.OpenRead(path);
                    var file = await CatalogImportJson.ReadAsync(stream, Ct);
                    await db.RunAsync<CatalogImportService, CatalogImportReport>(s => s.ImportAsync(file, Ct));
                }
                _oracle ??= R22Oracle.Load(RegistryPath(root), ProductsPath(root));
                Databases[name] = database = db;
            }
            return (database, _oracle!);
        }
        finally
        {
            Gate.Release();
        }
    }
}

/// <summary>
/// Independent truth for the search tests, computed from the raw release files (not from the database and not from the
/// production compiler/evaluator). Deliberately simple: plain loops over products × SKUs with the documented rules
/// (visibility through every ancestor, effective price = sale ?? price, recommendable = active SKU with stock ≥ 1).
/// </summary>
internal sealed class R22Oracle
{
    public sealed record Category(string Slug, string? Parent, bool Active);

    public sealed record Variant(string Sku, string? Color, string? Family, string? Size, decimal Price, decimal? Sale, int Stock, bool Active)
    {
        public decimal Effective => Sale ?? Price;
        public bool OnSale => Sale is { } s && s < Price;
        public bool Recommendable => Active && Stock >= 1;
    }

    public sealed record Product(string Slug, string Primary, IReadOnlyList<string> Additional, JsonElement Attributes, bool Active, IReadOnlyList<Variant> Variants)
    {
        public bool Has(string key) => Attributes.TryGetProperty(key, out _);
        public string? Str(string key) => Attributes.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        public bool? Bool(string key) => Attributes.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
        public decimal? Num(string key) => Attributes.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
        public IReadOnlyList<string>? List(string key) => Attributes.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(e => e.GetString()!).ToList() : null;
    }

    public sealed record Attribute(string Key, string Type, IReadOnlyList<string> Allowed, bool Filterable);

    public required IReadOnlyDictionary<string, Category> Categories { get; init; }
    public required IReadOnlyDictionary<string, string> ColorFamilies { get; init; }
    public required IReadOnlyList<Attribute> Attributes { get; init; }
    public required IReadOnlyList<Product> Products { get; init; }

    public static R22Oracle Load(string registryPath, string productsPath)
    {
        using var registry = JsonDocument.Parse(File.ReadAllBytes(registryPath));
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(productsPath));
        var r = registry.RootElement;
        string? S(JsonElement e, string name) => e.GetProperty(name).ValueKind == JsonValueKind.Null ? null : e.GetProperty(name).GetString();

        var families = r.GetProperty("colors").EnumerateArray()
            .ToDictionary(c => c.GetProperty("code").GetString()!, c => c.GetProperty("colorFamily").GetString()!);
        return new R22Oracle
        {
            Categories = r.GetProperty("categories").EnumerateArray()
                .Select(c => new Category(c.GetProperty("slug").GetString()!, S(c, "parentSlug"), c.GetProperty("isActive").GetBoolean()))
                .ToDictionary(c => c.Slug),
            ColorFamilies = families,
            Attributes = r.GetProperty("attributeDefinitions").EnumerateArray().Select(a => new Attribute(
                a.GetProperty("key").GetString()!, a.GetProperty("dataType").GetString()!,
                a.GetProperty("allowedValues").ValueKind == JsonValueKind.Array
                    ? a.GetProperty("allowedValues").EnumerateArray().Select(v => v.GetProperty("value").GetString()!).ToList() : [],
                a.GetProperty("isFilterable").GetBoolean())).ToList(),
            Products = catalog.RootElement.GetProperty("products").EnumerateArray().Select(p => new Product(
                p.GetProperty("slug").GetString()!,
                p.GetProperty("primaryCategorySlug").GetString()!,
                p.GetProperty("additionalCategorySlugs").ValueKind == JsonValueKind.Array
                    ? p.GetProperty("additionalCategorySlugs").EnumerateArray().Select(x => x.GetString()!).ToList() : [],
                p.GetProperty("attributes").Clone(),
                p.GetProperty("isActive").GetBoolean(),
                p.GetProperty("variants").EnumerateArray().Select(v =>
                {
                    var color = S(v, "colorCode");
                    var system = S(v, "sizeSystem");
                    return new Variant(v.GetProperty("sku").GetString()!, color, color is null ? null : families[color],
                        system is null ? null : $"{system}:{v.GetProperty("sizeLabel").GetString()!.ToUpperInvariant()}",
                        v.GetProperty("price").GetDecimal(),
                        v.GetProperty("salePrice").ValueKind == JsonValueKind.Null ? null : v.GetProperty("salePrice").GetDecimal(),
                        v.GetProperty("stockQuantity").GetInt32(), v.GetProperty("isActive").GetBoolean());
                }).ToList())).ToList(),
        };
    }

    // ------------------------------------------------------------------------------------------------ catalog rules

    public bool Visible(string slug)
    {
        var seen = new HashSet<string>();
        for (string? current = slug; current is not null; current = Categories[current].Parent)
            if (!seen.Add(current) || !Categories[current].Active) return false;
        return true;
    }

    public bool IsPublic(Product p) => p.Active && Visible(p.Primary);

    public bool Under(string slug, string ancestor)
    {
        for (string? current = slug; current is not null; current = Categories[current].Parent)
            if (current == ancestor) return true;
        return false;
    }

    /// <summary>Category selector: primary or additional membership in a VISIBLE category of the requested subtree.</summary>
    public bool InCategory(Product p, string slug) =>
        p.Additional.Append(p.Primary).Any(c => Visible(c) && Under(c, slug));

    public IEnumerable<(Product P, Variant V)> RecommendableRows() =>
        Products.Where(IsPublic).SelectMany(p => p.Variants.Where(v => v.Recommendable).Select(v => (p, v)));

    /// <summary>Expected eligible (slug, sku) pairs for a simple two-valued predicate (used where missing values cannot occur).</summary>
    public HashSet<(string Slug, string Sku)> Eligible(Func<Product, Variant, bool> predicate) =>
        RecommendableRows().Where(x => predicate(x.P, x.V)).Select(x => (x.P.Slug, x.V.Sku)).ToHashSet();
}
