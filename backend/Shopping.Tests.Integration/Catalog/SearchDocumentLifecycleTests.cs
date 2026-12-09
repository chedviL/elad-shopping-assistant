using Microsoft.Extensions.DependencyInjection;
using Shopping.Application.Catalog;
using Shopping.Application.Common;
using Shopping.Application.Search;
using Shopping.Domain.Search;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>Derived search documents: persistence, invalidation, stale-result protection and retrieval eligibility.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class SearchDocumentLifecycleTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CatalogDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await postgres.CatalogDatabaseAsync(nameof(SearchDocumentLifecycleTests));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static float[] Axis(int axis)
    {
        var v = new float[ProductSearchDocument.EmbeddingDimensions];
        v[axis] = 1f;
        return v;
    }

    private static string NewModel() => "test-model-" + Guid.NewGuid().ToString("N")[..8];

    private Task<long> ProductId(string slug) => _db.ScalarAsync<long>("SELECT id FROM products WHERE slug = $1", slug);

    private Task<string> Status(string slug) => _db.ScalarAsync<string>(
        "SELECT d.index_status FROM product_search_documents d JOIN products p ON p.id = d.product_id WHERE p.slug = $1", slug);

    private async Task<PendingDocument> Pending(string slug, string model)
    {
        var id = await ProductId(slug);
        var pending = await _db.RunAsync<SearchDocumentService, IReadOnlyList<PendingDocument>>(s => s.ListForEmbeddingAsync(model, 100, Ct));
        return Assert.Single(pending, d => d.ProductId == id);
    }

    /// <summary>Simulates the indexer: read the pending document, embed it, write the result back.</summary>
    private async Task Embed(string slug, string model, float[] vector)
    {
        var doc = await Pending(slug, model);
        await _db.RunAsync<SearchDocumentService>(s => s.SaveEmbeddingAsync(
            new SaveDocumentEmbedding(doc.ProductId, doc.ContentHash, doc.BuilderVersion, model, vector), Ct));
        Assert.Equal("ready", await Status(slug));
    }

    private Task<IReadOnlyList<NearestProduct>> Nearest(float[] vector, string model) =>
        _db.RunAsync<ICatalogQueries, IReadOnlyList<NearestProduct>>(q => q.FindNearestAsync(vector, model, 10, Ct));

    [Fact]
    public async Task Every_seeded_product_has_one_pending_document_built_from_catalog_data_only()
    {
        Assert.Equal(await _db.ScalarAsync<long>("SELECT count(*) FROM products"),
            await _db.ScalarAsync<long>("SELECT count(*) FROM product_search_documents"));

        var text = await _db.ScalarAsync<string>(
            "SELECT d.document_text FROM product_search_documents d JOIN products p ON p.id = d.product_id WHERE p.slug = 'urban-work-backpack'");
        Assert.StartsWith("שם: תיק גב עירוני לעבודה\nקטגוריה: תיקים > תיקי גב\nקטגוריות נוספות: טיולים ונסיעות\n", text);
        Assert.DoesNotContain("249", text);  // price
        Assert.DoesNotContain("199", text);  // sale price

        // Inactive products are not sent to the indexer.
        var retired = await ProductId("canvas-tote-retired");
        var pending = await _db.RunAsync<SearchDocumentService, IReadOnlyList<PendingDocument>>(s => s.ListForEmbeddingAsync(NewModel(), 100, Ct));
        Assert.DoesNotContain(pending, d => d.ProductId == retired);
        Assert.Equal(7, pending.Count);
    }

    [Fact]
    public async Task A_valid_vector_is_persisted_as_ready()
    {
        var model = NewModel();
        await Embed("leather-handbag", model, Axis(1));
        Assert.Equal(768, await _db.ScalarAsync<int>(
            "SELECT vector_dims(d.embedding) FROM product_search_documents d JOIN products p ON p.id = d.product_id WHERE p.slug = 'leather-handbag'"));
        var id = await ProductId("leather-handbag");
        Assert.Contains(await Nearest(Axis(1), model), n => n.ProductId == id);
    }

    [Fact]
    public async Task Invalid_vectors_are_rejected_and_the_document_stays_pending()
    {
        var model = NewModel();
        var doc = await Pending("classic-oxford-shirt", model);
        var nan = Axis(0); nan[5] = float.NaN;
        var inf = Axis(0); inf[5] = float.NegativeInfinity;

        foreach (var (code, vector) in new[] { ("invalid_dimensions", new float[5]), ("invalid_vector", nan), ("invalid_vector", inf),
                     ("invalid_vector", new float[ProductSearchDocument.EmbeddingDimensions]) })
        {
            await Rejects(code, () => _db.RunAsync<SearchDocumentService>(s => s.SaveEmbeddingAsync(
                new SaveDocumentEmbedding(doc.ProductId, doc.ContentHash, doc.BuilderVersion, model, vector), Ct)));
        }
        Assert.Equal("pending", await Status("classic-oxford-shirt"));
    }

    [Fact]
    public async Task Content_change_invalidates_the_embedding()
    {
        await Embed("light-rain-jacket", NewModel(), Axis(2));
        await _db.RunAsync<ProductService>(s => s.UpdateDetailsAsync("light-rain-jacket", "מעיל גשם קל ומתקפל",
            "מעיל קל עם ברדס, דוחה מים ומתאים לטפטוף קל באביב ובסתיו. מתקפל לכיס.", Ct));
        Assert.Equal("pending", await Status("light-rain-jacket"));
        Assert.Equal(0L, await _db.ScalarAsync<long>(
            "SELECT count(*) FROM product_search_documents WHERE product_id = $1 AND embedding IS NOT NULL", await ProductId("light-rain-jacket")));
    }

    [Fact]
    public async Task Price_and_stock_changes_do_not_invalidate_the_embedding()
    {
        await Embed("wool-winter-coat", NewModel(), Axis(3));
        await _db.RunAsync<ProductService>(s => s.UpdateVariantPricingAsync("COAT-WW-GRY-M", 650m, 590m, Ct));
        await _db.RunAsync<ProductService>(s => s.SetVariantStockAsync("COAT-WW-GRY-M", 4, Ct));
        Assert.Equal("ready", await Status("wool-winter-coat"));
    }

    [Fact]
    public async Task Category_rename_invalidates_the_documents_of_the_subtree()
    {
        await Embed("waterproof-hiking-boot", NewModel(), Axis(4));
        await _db.RunAsync<CategoryService>(s => s.UpdateAsync("boots", "מגפי שטח", null, 20, Ct));
        Assert.Equal("pending", await Status("waterproof-hiking-boot"));
        Assert.Contains("קטגוריה: הנעלה > מגפי שטח", await _db.ScalarAsync<string>(
            "SELECT document_text FROM product_search_documents WHERE product_id = $1", await ProductId("waterproof-hiking-boot")));
    }

    [Fact]
    public async Task Registry_change_invalidates_only_products_that_use_the_attribute()
    {
        var model = NewModel();
        await Embed("classic-oxford-shirt", model, Axis(5));   // has "season"
        await Embed("city-running-shoe", model, Axis(6));      // no "season"
        await _db.RunAsync<AttributeRegistryService>(r => r.UpdateMetadataAsync("season", "עונת שימוש",
            "Seasons the product is intended for.", ["עונתיות"], true, true, Ct));

        Assert.Equal("pending", await Status("classic-oxford-shirt"));
        Assert.Equal("ready", await Status("city-running-shoe"));
    }

    [Fact]
    public async Task An_old_indexing_result_cannot_overwrite_a_newer_document()
    {
        var model = NewModel();
        var old = await Pending("classic-oxford-shirt", model);
        await _db.RunAsync<ProductService>(s => s.UpdateDetailsAsync("classic-oxford-shirt", "חולצה מכופתרת קלאסית מכותנה",
            "חולצת אוקספורד מכופתרת מכותנה.", Ct));

        await Rejects("stale_index_result", () => _db.RunAsync<SearchDocumentService>(s => s.SaveEmbeddingAsync(
            new SaveDocumentEmbedding(old.ProductId, old.ContentHash, old.BuilderVersion, model, Axis(7)), Ct)));
        Assert.Equal("pending", await Status("classic-oxford-shirt"));
    }

    [Fact]
    public async Task A_concurrent_change_between_read_and_write_is_caught_by_the_database()
    {
        var model = NewModel();
        var id = await ProductId("city-running-shoe");
        var before = await Pending("city-running-shoe", model);

        // Indexer (scope A) has loaded the document; the catalog (scope B) changes it before A writes.
        using var indexerScope = _db.Factory.Services.CreateScope();
        var store = indexerScope.ServiceProvider.GetRequiredService<ICatalogStore>();
        var document = (await store.FindSearchDocumentAsync(id, Ct))!;
        await _db.RunAsync<ProductService>(s => s.UpdateDetailsAsync("city-running-shoe", "נעלי ריצה עירוניות קלות",
            "נעלי ריצה קלות עם רשת נושמת.", Ct));

        document.AttachEmbedding(Axis(8), model, before.ContentHash, before.BuilderVersion, DateTimeOffset.UtcNow); // passes in memory
        var ex = await Assert.ThrowsAsync<ConflictException>(() => store.SaveChangesAsync(Ct));        // the UPDATE matches no row
        Assert.Equal("concurrent_update", ex.Code);
        Assert.Equal("pending", await Status("city-running-shoe"));
    }

    [Fact]
    public async Task Incompatible_models_and_stale_or_pending_documents_are_never_retrieved()
    {
        var model = NewModel();
        var id = await ProductId("leather-handbag");
        await Embed("leather-handbag", model, Axis(9));

        Assert.Contains(await Nearest(Axis(9), model), n => n.ProductId == id);
        Assert.DoesNotContain(await Nearest(Axis(9), NewModel()), n => n.ProductId == id);       // other model

        // Simulate a document built by an older builder: excluded from retrieval until rebuilt and re-embedded.
        await _db.ExecuteAsync("UPDATE product_search_documents SET builder_version = 'catalog-doc-v0' WHERE product_id = $1", id);
        Assert.DoesNotContain(await Nearest(Axis(9), model), n => n.ProductId == id);
        var processed = await _db.RunAsync<SearchDocumentService, int>(s => s.RebuildAllAsync(Ct));
        Assert.True(processed >= 8);
        Assert.Equal("pending", await Status("leather-handbag"));
        Assert.Equal(SearchDocumentBuilder.Version, await _db.ScalarAsync<string>(
            "SELECT builder_version FROM product_search_documents WHERE product_id = $1", id));
        Assert.DoesNotContain(await Nearest(Axis(9), model), n => n.ProductId == id);             // pending

        await Assert.ThrowsAsync<Shopping.Domain.Common.DomainRuleException>(() => Nearest(new float[3], model)); // wrong query dims
    }
}
