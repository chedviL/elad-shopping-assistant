using Shopping.Domain.Common;

namespace Shopping.Domain.Catalog;

/// <summary>
/// A sellable SKU. Price and stock exist ONLY here (never on the product): a match on color, size,
/// effective price, stock and active status must always be satisfied by one and the same SKU.
/// Color and size define the SKU's identity and are immutable after creation.
/// </summary>
public sealed class ProductVariant
{
    public const string Currency = "ILS"; // single currency in the MVP

    public long Id { get; private set; }
    public long ProductId { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public long? ColorId { get; private set; }
    public Color? Color { get; private set; }
    public long? SizeId { get; private set; }
    public Size? Size { get; private set; }
    public decimal Price { get; private set; }
    public decimal? SalePrice { get; private set; }
    public int StockQuantity { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private ProductVariant() { } // EF Core

    internal ProductVariant(string sku, Color? color, Size? size, decimal price, decimal? salePrice, int stockQuantity,
        bool isActive, DateTimeOffset now)
    {
        Sku = CatalogFormats.Sku(sku);
        Color = color;
        ColorId = color?.Id;
        Size = size;
        SizeId = size?.Id;
        IsActive = isActive;
        SetPricing(price, salePrice, now);
        SetStock(stockQuantity, now);
    }

    /// <summary>The price a customer pays: sale price when set, otherwise the regular price. Computed, never stored.</summary>
    public decimal EffectivePrice => SalePrice ?? Price;

    /// <summary>Can be recommended as available: active and in stock. (The product must also be visible.)</summary>
    public bool IsAvailable => IsActive && StockQuantity > 0;

    public void SetPricing(decimal price, decimal? salePrice, DateTimeOffset now)
    {
        CatalogFormats.Money(price, "Price");
        if (salePrice is not null)
        {
            CatalogFormats.Money(salePrice.Value, "Sale price");
            if (salePrice > price)
                throw new DomainRuleException("invalid_sale_price", "Sale price cannot exceed the regular price.");
        }
        Price = price;
        SalePrice = salePrice;
        UpdatedAt = now;
    }

    public void SetStock(int quantity, DateTimeOffset now)
    {
        StockQuantity = CatalogFormats.NonNegative(quantity, "Stock quantity", "invalid_stock");
        UpdatedAt = now;
    }

    internal void SetActive(bool isActive, DateTimeOffset now)
    {
        IsActive = isActive;
        UpdatedAt = now;
    }
}
