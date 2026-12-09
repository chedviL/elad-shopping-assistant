namespace Shopping.Domain.Skeleton;

/// <summary>
/// TEMPORARY (Phase 1 walking skeleton). A minimal sellable item used only to prove that
/// Angular → .NET → Python → .NET tool → PostgreSQL works end to end, including pgvector.
/// It is NOT the catalog model (products / SKU variants / attributes) and will be removed
/// when the real catalog is built in Phase 2.
/// </summary>
public sealed class SkeletonItem
{
    /// <summary>Vector size of the skeleton table. The real catalog decides its own dimension later.</summary>
    public const int EmbeddingDimensions = 768;

    public long Id { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public string NameHe { get; private set; } = string.Empty;
    public string DescriptionHe { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public int StockQuantity { get; private set; }
    public float[]? Embedding { get; private set; }
    public string? EmbeddingModel { get; private set; }
    public DateTimeOffset? EmbeddedAt { get; private set; }

    private SkeletonItem() { } // EF Core

    public SkeletonItem(long id, string sku, string nameHe, string descriptionHe, decimal price, int stockQuantity)
    {
        if (string.IsNullOrWhiteSpace(sku)) throw new ArgumentException("SKU is required.", nameof(sku));
        if (price <= 0) throw new ArgumentOutOfRangeException(nameof(price), "Price must be positive.");
        if (stockQuantity < 0) throw new ArgumentOutOfRangeException(nameof(stockQuantity), "Stock cannot be negative.");

        Id = id;
        Sku = sku;
        NameHe = nameHe;
        DescriptionHe = descriptionHe;
        Price = price;
        StockQuantity = stockQuantity;
    }

    public bool IsInStock => StockQuantity > 0;

    /// <summary>Provider-neutral text that gets embedded. Price/stock are deliberately excluded (they change; meaning does not).</summary>
    public string SearchDocument => $"{NameHe}\n{DescriptionHe}";

    public void SetEmbedding(float[] vector, string model, DateTimeOffset embeddedAt)
    {
        if (vector.Length != EmbeddingDimensions)
            throw new ArgumentException($"Expected {EmbeddingDimensions} dimensions, got {vector.Length}.", nameof(vector));
        if (string.IsNullOrWhiteSpace(model))
            throw new ArgumentException("Embedding model is required.", nameof(model));

        Embedding = vector;
        EmbeddingModel = model;
        EmbeddedAt = embeddedAt;
    }
}
