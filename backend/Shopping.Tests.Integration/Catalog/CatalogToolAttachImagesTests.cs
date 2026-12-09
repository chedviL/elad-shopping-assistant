using Shopping.CatalogTool;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;
using Attachment = Shopping.CatalogTool.Commands.Attachment;
using AttachmentsFile = Shopping.CatalogTool.Commands.AttachmentsFile;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>attach-images (contract §14.5) on a real database: all-or-nothing, idempotent, never updates.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CatalogToolAttachImagesTests(PostgresFixture postgres)
{
    private const string Slug = "city-running-shoe"; // dev seed: colors black + white, images 00 (general) and 01 (white)

    private static Attachment Black(string alt = "נעל ריצה בשחור, מבט צד") =>
        new(Slug, $"catalog/products/{Slug}/02-three_quarter-black.webp", "black", alt, 2, false);

    private static Task<Commands.AttachOutcome> Attach(CatalogDatabase db, bool dryRun, params Attachment[] attachments) =>
        Commands.AttachAsync(db.Factory.Services, new AttachmentsFile(1, attachments), "image-attachments.json", dryRun, Ct);

    private static Task<long> Images(CatalogDatabase db) =>
        db.ScalarAsync<long>("SELECT count(*) FROM product_images i JOIN products p ON p.id = i.product_id WHERE p.slug = $1", Slug);

    [Fact]
    public async Task Attachments_are_added_once_and_a_rerun_skips_them()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogToolAttachImagesTests) + "_add");
        var before = await Images(db);

        var dry = await Attach(db, dryRun: true, Black());
        Assert.Equal(1, dry.Added);
        Assert.Equal(before, await Images(db)); // dry run commits nothing

        var first = await Attach(db, dryRun: false, Black());
        Assert.Equal(1, first.Added);
        Assert.Empty(first.Issues);
        Assert.Equal(before + 1, await Images(db));

        var again = await Attach(db, dryRun: false, Black());
        Assert.Equal(0, again.Added);
        Assert.Equal(1, again.SkippedIdentical);
        Assert.Equal(before + 1, await Images(db));
    }

    [Fact]
    public async Task An_existing_key_with_different_data_is_an_error_and_nothing_is_written()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogToolAttachImagesTests) + "_diff");
        await Attach(db, dryRun: false, Black());
        var before = await Images(db);

        var changed = await Attach(db, dryRun: false, Black("טקסט אחר לגמרי"));

        Assert.Contains(changed.Issues, i => i.RuleId == "I-08" && i.Message.Contains("different data", StringComparison.Ordinal));
        Assert.Equal(before, await Images(db));
    }

    [Fact]
    public async Task One_invalid_attachment_blocks_the_whole_file()
    {
        var db = await postgres.CatalogDatabaseAsync(nameof(CatalogToolAttachImagesTests) + "_block");
        var before = await Images(db);

        var outcome = await Attach(db, dryRun: false,
            Black(),
            new Attachment(Slug, $"catalog/products/{Slug}/03-three_quarter-navy.webp", "navy", "נעל ריצה בכחול נייבי", 3, false), // navy is not a variant color
            new Attachment("no-such-product", "catalog/products/no-such-product/01-front-black.webp", "black", "מוצר", 1, false));

        Assert.Equal(2, outcome.Issues.Count(i => i.RuleId == "I-08"));
        Assert.Equal(0, outcome.Added);
        Assert.Equal(before, await Images(db));
    }
}
