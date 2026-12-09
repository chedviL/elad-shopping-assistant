using Microsoft.Extensions.DependencyInjection;
using Shopping.Application.Catalog;
using Shopping.Application.Catalog.Import;
using Shopping.Infrastructure.Seed;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>Dry run = the real import in one transaction under the catalog lock, always rolled back.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CatalogDryRunTests(PostgresFixture postgres)
{
    private static readonly string[] CatalogTables =
    [
        "categories", "products", "product_categories", "product_variants", "colors", "sizes", "product_images",
        "attribute_definitions", "category_attributes", "product_search_documents",
    ];

    [Fact]
    public async Task A_dry_run_reports_what_would_be_created_and_commits_nothing()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogDryRunTests) + "_empty", seed: false);
        var file = await DevelopmentCatalogSeeder.LoadAsync(Ct);
        var before = await Counts(db);

        // Registry and products as two files, like a release: the second only works because the first
        // ran inside the same (rolled-back) transaction.
        var registry = file with { Products = [] };
        var products = file with { Colors = [], Sizes = [], AttributeDefinitions = [], Categories = [] };
        var reports = await db.RunAsync<CatalogImportService, IReadOnlyList<CatalogImportReport>>(
            s => s.DryRunAsync([registry, products], Ct));

        Assert.Equal(8, reports[1].ProductsCreated);
        Assert.Equal(file.Colors!.Count, reports[0].ColorsCreated);
        Assert.Equal(["colors_and_sizes", "attribute_definitions", "categories_and_links", "products"],
            reports[1].Stages.Select(s => s.Stage));
        Assert.All(reports.SelectMany(r => r.Stages), s => Assert.True(s.Milliseconds >= 0));
        Assert.Equal(before, await Counts(db));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM products"));

        // The same scope can run the real import afterwards: nothing stale was left in the change tracker.
        var real = await db.RunAsync<CatalogImportService, CatalogImportReport>(s => s.ImportAsync(file, Ct));
        Assert.Equal(8, real.ProductsCreated);
        Assert.Equal(8L, await db.ScalarAsync<long>("SELECT count(*) FROM products"));
    }

    [Fact]
    public async Task A_failing_dry_run_reports_the_rule_and_leaves_the_database_unchanged()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogDryRunTests) + "_fail", seed: false);
        var file = await DevelopmentCatalogSeeder.LoadAsync(Ct);
        var broken = file with
        {
            Products = [file.Products![0] with { PrimaryCategorySlug = "no-such-category" }],
        };
        var before = await Counts(db);

        await Rejects("category_not_found", () => db.RunAsync<CatalogImportService>(s => s.DryRunAsync([broken], Ct)));

        Assert.Equal(before, await Counts(db));
    }

    [Fact]
    public async Task A_dry_run_refuses_to_join_an_open_transaction()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogDryRunTests) + "_nested", seed: false);
        await db.RunAsync(async sp =>
        {
            var store = sp.GetRequiredService<ICatalogStore>();
            await store.InTransactionAsync(async tx =>
            {
                var error = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => store.InRolledBackTransactionAsync(_ => Task.CompletedTask, tx));
                Assert.Contains("cannot join", error.Message, StringComparison.Ordinal);
            }, Ct);
        });
    }

    private static async Task<string> Counts(CatalogDatabase db)
    {
        var parts = new List<string>();
        foreach (var table in CatalogTables) // fixed identifiers, never user input
            parts.Add($"{table}={await db.ScalarAsync<long>($"SELECT count(*) FROM {table}")}");
        return string.Join(",", parts);
    }
}
