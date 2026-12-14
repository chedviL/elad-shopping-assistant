using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Shopping.Application.Catalog;
using Shopping.Application.Catalog.Import;
using Shopping.Infrastructure.Persistence;
using Shopping.Infrastructure.Seed;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>Migration upgrade path, seed repeatability and import atomicity.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class MigrationAndSeedTests(PostgresFixture postgres)
{
    private const string SkeletonMigration = "20261209004746_InitialSkeleton";
    private const string Phase2CatalogMigration = "20261209130705_CatalogSchema";

    private static readonly string[] CatalogTables =
    [
        "categories", "products", "product_categories", "product_variants", "colors", "sizes", "product_images",
        "attribute_definitions", "category_attributes", "product_search_documents",
    ];

    [Fact]
    public async Task Upgrading_a_phase1_database_keeps_its_data_and_adds_the_catalog()
    {
        var connectionString = await postgres.CreateDatabaseAsync($"t_upgrade_{Guid.NewGuid():N}"[..30]);
        await using var factory = new ApiFactory(connectionString, overrides: new Dictionary<string, string?>
        {
            ["Database:ApplyMigrationsOnStartup"] = "false",
            ["DemoAccounts:Enabled"] = "false", // the accounts table does not exist before the upgrade
        });

        // 1. The database as Phase 1 left it, with data changed by a user.
        await WithContext(factory, db => db.GetService<IMigrator>().MigrateAsync(SkeletonMigration, Ct));
        await WithContext(factory, db => db.Database.ExecuteSqlRawAsync(
            "UPDATE skeleton_items SET stock_quantity = 42 WHERE sku = 'SKL-001'", Ct));

        // 2. Upgrade to the latest schema.
        await WithContext(factory, db => db.GetService<IMigrator>().MigrateAsync(null, Ct));

        await WithContext(factory, async db =>
        {
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
            Assert.Equal(42, await db.Database.SqlQueryRaw<int>(
                "SELECT stock_quantity AS \"Value\" FROM skeleton_items WHERE sku = 'SKL-001'").SingleAsync(Ct));

            var tables = await db.Database.SqlQueryRaw<string>(
                "SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public'").ToListAsync(Ct);
            Assert.All(CatalogTables, t => Assert.Contains(t, tables));
        });

        // 3. The development catalog loads on the upgraded database.
        var report = await DevelopmentCatalogSeeder.SeedAsync(factory.Services, Ct);
        Assert.Equal(8, report.ProductsCreated);
        Assert.Empty(report.Skipped);
    }

    [Fact]
    public async Task Upgrading_a_phase2_catalog_keeps_its_data_and_accepts_kids_sizes_and_closed_units()
    {
        var connectionString = await postgres.CreateDatabaseAsync($"t_upgrade2_{Guid.NewGuid():N}"[..30]);
        await using var factory = new ApiFactory(connectionString, overrides: new Dictionary<string, string?>
        {
            ["Database:ApplyMigrationsOnStartup"] = "false",
            ["DemoAccounts:Enabled"] = "false", // the accounts table does not exist before the upgrade
        });

        // 1. A Phase 2 database with the development catalog and a user edit.
        await WithContext(factory, db => db.GetService<IMigrator>().MigrateAsync(Phase2CatalogMigration, Ct));
        Assert.Equal(8, (await DevelopmentCatalogSeeder.SeedAsync(factory.Services, Ct)).ProductsCreated);
        await WithContext(factory, db => db.Database.ExecuteSqlRawAsync(
            "UPDATE product_variants SET stock_quantity = 42 WHERE sku = 'BAG-LHB-001'", Ct));
        await WithContext(factory, async db =>
        {
            var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                "INSERT INTO sizes (label, size_system, sort_order) VALUES ('104', 'kids_eu', 104)", Ct));
            Assert.Equal("ck_sizes_system_supported", refused.ConstraintName); // the Phase 2 schema refuses kids_eu
        });

        // 2. Upgrade.
        await WithContext(factory, db => db.GetService<IMigrator>().MigrateAsync(null, Ct));

        await WithContext(factory, async db =>
        {
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
            Assert.Equal(42, await db.Database.SqlQueryRaw<int>(
                "SELECT stock_quantity AS \"Value\" FROM product_variants WHERE sku = 'BAG-LHB-001'").SingleAsync(Ct));
            Assert.Equal(8, await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM products").SingleAsync(Ct));
            Assert.Equal(1, await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO sizes (label, size_system, sort_order) VALUES ('104', 'kids_eu', 104)", Ct));
            Assert.Equal(1, await db.Database.ExecuteSqlRawAsync(
                "UPDATE categories SET allowed_size_systems = ARRAY['kids_eu'] WHERE slug = 'shirts'", Ct));
        });

        // 3. A second seed run is still a no-op.
        Assert.Equal(0, (await DevelopmentCatalogSeeder.SeedAsync(factory.Services, Ct)).ProductsCreated);
    }

    [Fact]
    public async Task Seeding_twice_changes_nothing_and_never_overwrites_edited_data()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(MigrationAndSeedTests) + "_seed");
        await db.RunAsync<ProductService>(s => s.UpdateVariantPricingAsync("BAG-LHB-001", 359m, null, Ct));
        await db.RunAsync<ProductService>(s => s.UpdateDetailsAsync("leather-handbag", "תיק יד מעור – מהדורה מעודכנת",
            "תיק יד מעור בעיצוב נקי עם סגירה מגנטית ושני תאים פנימיים.", Ct));
        await db.RunAsync<CategoryService>(s => s.SetActiveAsync("travel", false, Ct));
        var before = await Counts(db);

        var report = await DevelopmentCatalogSeeder.SeedAsync(db.Factory.Services, Ct);

        Assert.Equal((0, 0, 0, 0, 0, 0), (report.ColorsCreated, report.SizesCreated, report.AttributesCreated,
            report.CategoriesCreated, report.CategoryAttributesCreated, report.ProductsCreated));
        Assert.Contains("product:leather-handbag", report.Skipped);
        Assert.Equal(before, await Counts(db));

        Assert.Equal(359m, await db.ScalarAsync<decimal>("SELECT price FROM product_variants WHERE sku = 'BAG-LHB-001'"));
        Assert.Equal("תיק יד מעור – מהדורה מעודכנת", await db.ScalarAsync<string>("SELECT name_he FROM products WHERE slug = 'leather-handbag'"));
        Assert.False(await db.ScalarAsync<bool>("SELECT is_active FROM categories WHERE slug = 'travel'"));
    }

    [Fact]
    public async Task An_invalid_import_rolls_back_completely()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(MigrationAndSeedTests) + "_rollback");
        var color = "c_" + Guid.NewGuid().ToString("N")[..8];
        var category = Unique("cat");
        var before = await Counts(db);

        var file = new CatalogImportFile(1,
            [new ColorImport(color, "צבע בדיקה", "test", "#123456")],
            null, null,
            [new CategoryImport(category, "bags", "קטגוריית בדיקה", null, 90, true, null, null)],
            [
                new ProductImport(Unique("ok-bag"), category, null, "תיק תקין", "תיאור", Json("""{"material": "nylon"}"""), true,
                    [new VariantImport(UniqueSku("OK"), color, null, null, 100m, null, 1, true)], null),
                // Published without the required "material" (inherited from bags) -> the whole file must roll back.
                new ProductImport(Unique("bad-bag"), category, null, "תיק פגום", "תיאור", Json("{}"), true,
                    [new VariantImport(UniqueSku("BAD"), null, null, null, 100m, null, 1, true)], null),
            ]);

        await Rejects("missing_required_attribute", () => db.RunAsync<CatalogImportService>(s => s.ImportAsync(file, Ct)));

        Assert.Equal(before, await Counts(db));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM colors WHERE code = $1", color));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM categories WHERE slug = $1", category));
    }

    [Fact]
    public async Task Import_files_with_unknown_fields_or_wrong_types_are_rejected()
    {
        foreach (var json in new[]
                 {
                     """{"formatVersion": 1, "colours": []}""",                                                    // typo
                     """{"formatVersion": "1"}""",                                                                 // number as string
                     """{"formatVersion": 1, "colors": [{"code": "x", "nameHe": "x", "colorFamily": "x", "hexCode": null}]}""", // null
                 })
        {
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            await Rejects("invalid_import_file", () => CatalogImportJson.ReadAsync(stream, Ct));
        }

        var db = await postgres.CatalogDatabaseAsync(nameof(MigrationAndSeedTests) + "_rollback");
        await Rejects("unsupported_format_version", () => db.RunAsync<CatalogImportService>(s =>
            s.ImportAsync(new CatalogImportFile(2, null, null, null, null, null), Ct)));
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static async Task WithContext(ApiFactory factory, Func<ShoppingDbContext, Task> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<ShoppingDbContext>());
    }

    private static async Task<string> Counts(CatalogDatabase db)
    {
        var parts = new List<string>();
        foreach (var table in CatalogTables) // fixed identifiers, never user input
            parts.Add($"{table}={await db.ScalarAsync<long>($"SELECT count(*) FROM {table}")}");
        return string.Join(",", parts);
    }
}
