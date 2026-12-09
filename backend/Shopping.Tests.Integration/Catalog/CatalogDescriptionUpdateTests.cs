using Shopping.Application.Catalog;
using Shopping.CatalogTool;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;
using ChangelogProduct = Shopping.CatalogTool.Commands.ChangelogProduct;
using DescriptionChangelog = Shopping.CatalogTool.Commands.DescriptionChangelog;
using FieldChange = Shopping.CatalogTool.Commands.FieldChange;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>
/// Description-only releases (R2.2) on a real database: one transaction, precondition on the old text, search documents
/// rebuilt in the same commit, nothing else touched, idempotent re-run, and the update-descriptions tool path.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class CatalogDescriptionUpdateTests(PostgresFixture postgres)
{
    private const string Shoe = "city-running-shoe";
    private const string Coat = "wool-winter-coat";
    private const string NewShoe = "נעלי ריצה עירוניות לנשים ולגברים, לריצת בוקר בעיר ולאימון קצר אחרי העבודה.";
    private const string NewCoat = "מעיל צמר חם לימי חורף קרים, עם מקום לסוודר מתחת ולמראה מסודר בדרך לעבודה.";

    // Everything of the catalog except products.description_he / updated_at and the search documents.
    private const string OtherDataFingerprint = """
        SELECT md5(concat_ws('|',
          (SELECT string_agg(concat_ws(',', slug, name_he, primary_category_id, attributes::text, is_active, created_at), ';' ORDER BY slug) FROM products),
          (SELECT string_agg(concat_ws(',', sku, product_id, color_id, size_id, price, sale_price, stock_quantity, is_active, updated_at), ';' ORDER BY sku) FROM product_variants),
          (SELECT string_agg(concat_ws(',', storage_key, product_id, color_id, alt_text, display_order, is_primary), ';' ORDER BY storage_key) FROM product_images),
          (SELECT string_agg(concat_ws(',', product_id, category_id), ';' ORDER BY product_id, category_id) FROM product_categories),
          (SELECT string_agg(concat_ws(',', slug, name_he, description_he, is_active, display_order), ';' ORDER BY slug) FROM categories),
          (SELECT count(*) FROM attribute_definitions), (SELECT count(*) FROM category_attributes),
          (SELECT count(*) FROM colors), (SELECT count(*) FROM sizes)))
        """;

    private static Task<string> Description(CatalogDatabase db, string slug) =>
        db.ScalarAsync<string>("SELECT description_he FROM products WHERE slug = $1", slug);

    private static Task<string> DocumentHash(CatalogDatabase db, string slug) =>
        db.ScalarAsync<string>("SELECT d.content_hash FROM product_search_documents d JOIN products p ON p.id = d.product_id WHERE p.slug = $1", slug);

    private static Task<string> DocumentText(CatalogDatabase db, string slug) =>
        db.ScalarAsync<string>("SELECT d.document_text FROM product_search_documents d JOIN products p ON p.id = d.product_id WHERE p.slug = $1", slug);

    private static Task<DescriptionUpdateReport> Update(CatalogDatabase db, params DescriptionChange[] changes) =>
        db.RunAsync<ProductService, DescriptionUpdateReport>(s => s.UpdateDescriptionsAsync(changes, Ct));

    [Fact]
    public async Task Descriptions_change_atomically_documents_follow_and_nothing_else_changes()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogDescriptionUpdateTests) + "_ok");
        var (oldShoe, oldCoat) = (await Description(db, Shoe), await Description(db, Coat));
        var (shoeHash, coatHash) = (await DocumentHash(db, Shoe), await DocumentHash(db, Coat));
        var fingerprint = await db.ScalarAsync<string>(OtherDataFingerprint);

        var report = await Update(db, new DescriptionChange(Shoe, oldShoe, NewShoe), new DescriptionChange(Coat, oldCoat, NewCoat));

        Assert.Equal(new DescriptionUpdateReport(2, 0, 2), report);
        Assert.Equal(NewShoe, await Description(db, Shoe));
        Assert.Equal(NewCoat, await Description(db, Coat));
        Assert.NotEqual(shoeHash, await DocumentHash(db, Shoe));
        Assert.NotEqual(coatHash, await DocumentHash(db, Coat));
        Assert.Contains("תיאור: " + NewShoe, (await DocumentText(db, Shoe)).Split('\n'));
        Assert.Equal("pending", await db.ScalarAsync<string>(
            "SELECT d.index_status FROM product_search_documents d JOIN products p ON p.id = d.product_id WHERE p.slug = $1", Shoe));
        Assert.Equal(fingerprint, await db.ScalarAsync<string>(OtherDataFingerprint));

        var again = await Update(db, new DescriptionChange(Shoe, oldShoe, NewShoe), new DescriptionChange(Coat, oldCoat, NewCoat));
        Assert.Equal(new DescriptionUpdateReport(0, 2, 0), again);
    }

    [Fact]
    public async Task A_product_whose_text_is_not_the_expected_one_rolls_back_every_change()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogDescriptionUpdateTests) + "_pre");
        var oldShoe = await Description(db, Shoe);
        var shoeHash = await DocumentHash(db, Shoe);

        await Rejects("description_precondition_failed", () => Update(db,
            new DescriptionChange(Shoe, oldShoe, NewShoe),
            new DescriptionChange(Coat, "טקסט שאינו התיאור הנוכחי של המעיל.", NewCoat)));
        await Rejects("product_not_found", () => Update(db,
            new DescriptionChange(Shoe, oldShoe, NewShoe),
            new DescriptionChange("no-such-product", "ישן.", "חדש.")));

        Assert.Equal(oldShoe, await Description(db, Shoe)); // the first, valid change was rolled back too
        Assert.Equal(shoeHash, await DocumentHash(db, Shoe));
    }

    [Fact]
    public async Task The_tool_checks_the_changelog_dry_runs_and_verifies_after_commit()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogDescriptionUpdateTests) + "_tool");
        var oldShoe = await Description(db, Shoe);
        var release = new Dictionary<string, string> { [Shoe] = NewShoe };
        DescriptionChangelog Changelog(params ChangelogProduct[] products) =>
            new("R2.1", "R2.2", "2.1", "changed products only", new Dictionary<string, string>(), [], 0, 0, 0, false, products);
        ChangelogProduct Change(string path, string old, string value) =>
            new("F-RUN-0001", Shoe, [new FieldChange("replace", path, old, value)], ["test"]);

        Task<Commands.DescriptionUpdateOutcome> Run(DescriptionChangelog changelog, bool dryRun) =>
            Commands.UpdateDescriptionsCoreAsync(db.Factory.Services, changelog, "R2.2", release, "catalog-changelog-r2.1-r2.2.json", dryRun, Ct);

        var otherField = await Run(Changelog(Change("/nameHe", "ישן", "חדש")), dryRun: false);
        Assert.Contains(otherField.Issues, i => i.RuleId == "CHG-01" && i.Path!.EndsWith(".productFieldChanges", StringComparison.Ordinal));
        var notTheRelease = await Run(Changelog(Change("/descriptionHe", oldShoe, "טקסט אחר.")), dryRun: false);
        Assert.Contains(notTheRelease.Issues, i => i.RuleId == "CHG-01" && i.Message.Contains("differs from the release", StringComparison.Ordinal));

        var dry = await Run(Changelog(Change("/descriptionHe", oldShoe, NewShoe)), dryRun: true);
        Assert.Equal(1, dry.Report!.Updated);
        Assert.Equal(oldShoe, await Description(db, Shoe)); // rolled back

        var real = await Run(Changelog(Change("/descriptionHe", oldShoe, NewShoe)), dryRun: false);
        Assert.Null(real.Failure);
        Assert.Equal(1, real.Report!.Updated);
        Assert.Equal(1, real.Verification!["descriptionEqualsRelease"]);
        Assert.Equal(1, real.Verification["documentContainsDescription"]);
        Assert.Equal(1, real.Verification["documentHashMatchesText"]);
        Assert.Equal(NewShoe, await Description(db, Shoe));

        var rerun = await Run(Changelog(Change("/descriptionHe", oldShoe, NewShoe)), dryRun: false);
        Assert.Equal(1, rerun.Report!.AlreadyCurrent);
        Assert.Equal(0, rerun.Report.Updated);
    }
}
