using Shopping.Application.Search;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Common;
using Shopping.Domain.Search;
using static Shopping.Tests.Unit.TestData;

namespace Shopping.Tests.Unit.Search;

public sealed class SearchDocumentTests
{
    private static readonly string HashA = new('a', 64);
    private static readonly string HashB = new('b', 64);

    private static float[] Unit(int axis)
    {
        var v = new float[ProductSearchDocument.EmbeddingDimensions];
        v[axis] = 1f;
        return v;
    }

    private static string Code(Action a) => Assert.Throws<DomainRuleException>(a).Code;

    private static Product Backpack()
    {
        var product = new Product("urban-backpack", 2, "תיק גב", "תיאור התיק",
            Attrs(("material", AttributeValue.Of("nylon")), ("laptop_compartment", AttributeValue.Of(true)),
                  ("waterproof", AttributeValue.Of(false)), ("intended_use", AttributeValue.Of(["travel", "work"])),
                  ("capacity_liters", AttributeValue.Of(22.5m)), ("notes", AttributeValue.Of("הערה"))), Now).WithId(7);
        product.AddVariant("BAG-1", NewColor(20, "black", "black"), null, 249.90m, null, 7, true, Now);
        product.AddAdditionalCategory(5, Now);
        return product;
    }

    [Fact]
    public void A_new_document_is_pending_without_an_embedding()
    {
        var document = new ProductSearchDocument(1, "text", HashA, "v1");
        Assert.Equal(IndexStatus.Pending, document.IndexStatus);
        Assert.Null(document.Embedding);
    }

    [Fact]
    public void A_valid_embedding_makes_the_document_ready_for_that_model_only()
    {
        var document = new ProductSearchDocument(1, "text", HashA, "v1");
        document.AttachEmbedding(Unit(3), "model-a", HashA, "v1", Now);

        Assert.Equal(IndexStatus.Ready, document.IndexStatus);
        Assert.True(document.IsRetrievableWith("model-a", "v1"));
        Assert.False(document.IsRetrievableWith("model-b", "v1"));   // never compare across models
        Assert.False(document.IsRetrievableWith("model-a", "v2"));   // stale builder version
    }

    [Fact]
    public void Changed_content_invalidates_the_embedding()
    {
        var document = new ProductSearchDocument(1, "text", HashA, "v1");
        document.AttachEmbedding(Unit(3), "model-a", HashA, "v1", Now);

        Assert.False(document.Refresh("text", HashA, "v1")); // unchanged → embedding kept
        Assert.Equal(IndexStatus.Ready, document.IndexStatus);

        Assert.True(document.Refresh("new text", HashB, "v1"));
        Assert.Equal(IndexStatus.Pending, document.IndexStatus);
        Assert.Null(document.Embedding);
        Assert.Null(document.EmbeddingModel);
    }

    [Fact]
    public void A_result_computed_for_an_older_hash_or_builder_is_rejected()
    {
        var document = new ProductSearchDocument(1, "text", HashA, "v1");
        document.Refresh("newer", HashB, "v1");
        Assert.Equal("stale_index_result", Code(() => document.AttachEmbedding(Unit(1), "m", HashA, "v1", Now)));
        Assert.Equal("stale_index_result", Code(() => document.AttachEmbedding(Unit(1), "m", HashB, "v0", Now)));
        Assert.Equal("stale_index_result", Code(() => document.MarkFailed(HashA, "v1")));
        Assert.Equal(IndexStatus.Pending, document.IndexStatus);
    }

    [Fact]
    public void Invalid_vectors_are_rejected()
    {
        var document = new ProductSearchDocument(1, "text", HashA, "v1");
        var nan = Unit(0); nan[1] = float.NaN;
        var inf = Unit(0); inf[1] = float.PositiveInfinity;

        Assert.Equal("invalid_dimensions", Code(() => document.AttachEmbedding(new float[3], "m", HashA, "v1", Now)));
        Assert.Equal("invalid_vector", Code(() => document.AttachEmbedding(nan, "m", HashA, "v1", Now)));
        Assert.Equal("invalid_vector", Code(() => document.AttachEmbedding(inf, "m", HashA, "v1", Now)));
        Assert.Equal("invalid_vector", Code(() => document.AttachEmbedding(new float[ProductSearchDocument.EmbeddingDimensions], "m", HashA, "v1", Now)));
        Assert.Equal(IndexStatus.Pending, document.IndexStatus);
    }

    [Fact]
    public void Builder_is_deterministic_and_includes_only_stable_searchable_content()
    {
        var snapshot = TestData.Snapshot();
        var (text, hash) = SearchDocumentBuilder.Build(Backpack(), snapshot);

        Assert.Equal(
            "שם: תיק גב\n" +
            "קטגוריה: קטגוריה bags > קטגוריה backpacks\n" +
            "קטגוריות נוספות: קטגוריה travel\n" +
            "תיאור: תיאור התיק\n" +
            "תווית material: ת-nylon\n" +
            "תווית laptop_compartment: כן\n" +
            "תווית capacity_liters: 22.5 ליטר\n" +
            "תווית waterproof: לא\n" +
            "תווית intended_use: ת-work, ת-travel\n" +
            "תווית notes: הערה", text);
        Assert.DoesNotContain("249", text); // no price
        Assert.Equal(hash, SearchDocumentBuilder.Build(Backpack(), TestData.Snapshot()).ContentHash);
        Assert.Matches("^[0-9a-f]{64}$", hash);
    }

    [Fact]
    public void Price_and_stock_do_not_change_the_hash_but_descriptive_data_does()
    {
        var snapshot = TestData.Snapshot();
        var product = Backpack();
        var (_, before) = SearchDocumentBuilder.Build(product, snapshot);

        product.GetVariant("BAG-1").SetPricing(199m, 99m, Now);
        product.GetVariant("BAG-1").SetStock(0, Now);
        Assert.Equal(before, SearchDocumentBuilder.Build(product, snapshot).ContentHash);

        product.UpdateDetails("תיק גב חדש", "תיאור התיק", Now);
        Assert.NotEqual(before, SearchDocumentBuilder.Build(product, snapshot).ContentHash);
    }

    [Fact]
    public void Unknown_attributes_are_absent_from_the_document_never_written_as_no()
    {
        var snapshot = TestData.Snapshot();
        var product = Backpack();
        product.SetAttributes(product.Attributes.Without("waterproof"), Now);
        Assert.DoesNotContain("waterproof", SearchDocumentBuilder.Build(product, snapshot).Text);
    }
}
