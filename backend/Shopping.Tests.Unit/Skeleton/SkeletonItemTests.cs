using Shopping.Domain.Skeleton;

namespace Shopping.Tests.Unit.Skeleton;

public sealed class SkeletonItemTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Price_must_be_positive(decimal price) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkeletonItem(1, "SKU", "n", "d", price, 1));

    [Fact]
    public void Stock_cannot_be_negative() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkeletonItem(1, "SKU", "n", "d", 10m, -1));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void In_stock_means_positive_quantity(int stock, bool expected) =>
        Assert.Equal(expected, new SkeletonItem(1, "SKU", "n", "d", 10m, stock).IsInStock);

    [Fact]
    public void Search_document_excludes_price_and_stock()
    {
        var item = new SkeletonItem(1, "SKU", "שם", "תיאור", 123.45m, 9);
        Assert.Equal("שם\nתיאור", item.SearchDocument);
    }

    [Fact]
    public void Embedding_must_match_the_table_dimension()
    {
        var item = new SkeletonItem(1, "SKU", "n", "d", 10m, 1);
        Assert.Throws<ArgumentException>(() => item.SetEmbedding(new float[3], "m", DateTimeOffset.UnixEpoch));

        item.SetEmbedding(new float[SkeletonItem.EmbeddingDimensions], "m", DateTimeOffset.UnixEpoch);
        Assert.Equal("m", item.EmbeddingModel);
    }
}
