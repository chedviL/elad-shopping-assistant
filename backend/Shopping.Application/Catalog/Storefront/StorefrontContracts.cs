using Shopping.Application.Conversations;

namespace Shopping.Application.Catalog.Storefront;

// Public, read-only contract of the storefront (Angular). Everything comes from live catalog data: no ratings, badges,
// discounts or stock counts are invented. Prices are decimal strings in ILS ("279.90"), exactly like chat cards.
// Every price, color, size and image of one entry belongs to the SAME SKU.

public sealed record CategoryNodeDto(string Slug, string NameHe, int ProductCount, IReadOnlyList<CategoryNodeDto> Children);

public sealed record CategoryTreeDto(IReadOnlyList<CategoryNodeDto> Roots);

public sealed record CategoryRefDto(string Slug, string NameHe);

public sealed record ColorDto(string Code, string NameHe, string Hex);

/// <summary>
/// One storefront product card. <see cref="Variant"/> is the SKU the card shows (price, color and image of that SKU).
/// PriceFrom = the shown price is the lowest available price and other SKUs cost more ("החל מ־").
/// </summary>
public sealed record ProductSummaryDto(
    string ProductId,
    string Slug,
    string NameHe,
    string? Brand,
    string DescriptionHe,
    CategoryRefDto Category,
    ShownVariantDto Variant,
    bool PriceFrom,
    IReadOnlyList<ColorDto> Colors,
    bool InStock);

/// <summary>The SKU a card shows. RegularPrice only when the SKU is on sale.</summary>
public sealed record ShownVariantDto(
    string VariantId, string Sku, string? ColorCode, string? ColorName, string EffectivePrice, string? RegularPrice, bool OnSale,
    ProductImageDto? Image);

public sealed record ProductPageDto(
    IReadOnlyList<ProductSummaryDto> Items, int Page, int PageSize, int TotalCount, CategoryRefDto? Category);

public sealed record SizeDto(string Label, int SortOrder);

/// <summary>A SKU of the product page. InStock = active and stock &gt; 0 (the quantity itself is not published).</summary>
public sealed record VariantDto(
    string VariantId, string Sku, string? ColorCode, string? SizeLabel, string EffectivePrice, string? RegularPrice, bool OnSale, bool InStock);

/// <summary>An image of the product. ColorCode null = a general image that fits every color.</summary>
public sealed record ProductImageEntryDto(string? ColorCode, string? Url, string AltText, bool IsPrimary);

public sealed record ProductAttributeDto(string Key, string LabelHe, string Value);

/// <summary>
/// The product page. DefaultVariantId is the SKU shown when no variant was asked for (the card's SKU).
/// Sizes are in size order; Variants lists every active SKU, sold out ones included (InStock=false).
/// </summary>
public sealed record ProductDetailsDto(
    string ProductId,
    string Slug,
    string NameHe,
    string? Brand,
    string DescriptionHe,
    IReadOnlyList<CategoryRefDto> Breadcrumb,
    IReadOnlyList<ColorDto> Colors,
    IReadOnlyList<SizeDto> Sizes,
    string? SizeSystem,
    IReadOnlyList<VariantDto> Variants,
    IReadOnlyList<ProductImageEntryDto> Images,
    IReadOnlyList<ProductAttributeDto> Attributes,
    string DefaultVariantId);
