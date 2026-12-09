using Microsoft.Extensions.DependencyInjection;
using Shopping.Application.Catalog;
using Shopping.Application.Catalog.Import;
using Shopping.CatalogTool.Validation;
using Shopping.Infrastructure.Seed;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>U-11 / U-12 of the catalog tool against a real database that already holds the development catalog.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CatalogToolDatabaseChecksTests(PostgresFixture postgres)
{
    private static async Task<DatabaseChecks.Result> Check(CatalogDatabase db, CatalogImportFile registry, CatalogImportFile products) =>
        await db.RunAsync(sp => DatabaseChecks.RunAsync(sp.GetRequiredService<ICatalogStore>(), registry, "registry.json", products, "products.json", Ct));

    [Fact]
    public async Task An_identical_registry_and_an_already_imported_file_pass()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogToolDatabaseChecksTests) + "_same");
        var file = await DevelopmentCatalogSeeder.LoadAsync(Ct);

        var result = await Check(db, file with { Products = [] }, file);

        Assert.Empty(result.Issues);
        Assert.True(result.ProductsAlreadyImported); // U-11: all present = skipped, not an error
        Assert.True(result.ExistingRegistryEntities > 0);
    }

    [Fact]
    public async Task A_registry_that_differs_from_the_database_is_rejected()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogToolDatabaseChecksTests) + "_diff");
        var file = await DevelopmentCatalogSeeder.LoadAsync(Ct);
        var changed = file with
        {
            Products = [],
            Colors = [file.Colors![0] with { NameHe = "שחור עמוק" }, .. file.Colors.Skip(1)],
            AttributeDefinitions = [file.AttributeDefinitions![0] with { LabelHe = "תווית אחרת" }, .. file.AttributeDefinitions.Skip(1)],
            Categories = [file.Categories![0] with { DisplayOrder = 77 }, .. file.Categories.Skip(1)],
        };

        var result = await Check(db, changed, file with { Products = [] });

        Assert.Equal(3, result.Issues.Count(i => i.RuleId == "U-12"));
        Assert.Contains(result.Issues, i => i.Entity == $"color:{file.Colors[0].Code}");
    }

    [Fact]
    public async Task A_partially_imported_products_file_is_rejected()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogToolDatabaseChecksTests) + "_partial");
        var file = await DevelopmentCatalogSeeder.LoadAsync(Ct);
        var newProduct = file.Products![0] with { Slug = Unique("new-product") };

        var result = await Check(db, file with { Products = [] }, file with { Products = [file.Products[0], newProduct] });

        var issue = Assert.Single(result.Issues);
        Assert.Equal("U-11", issue.RuleId);
        Assert.False(result.ProductsAlreadyImported);
    }
}
