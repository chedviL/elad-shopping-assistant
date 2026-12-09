using System.Text.Json;
using Shopping.Domain.Attributes;

namespace Shopping.Application.Catalog.Import;

// -------------------------------------------------------------------------------------------------
// Catalog import / seed format, version 1 (camelCase JSON). Documented in docs/CATALOG_IMPORT.md.
// Every entity is identified by its stable natural key, never by a database id:
//   color.code, size.(sizeSystem,label), attribute.key, category.slug, product.slug, variant.sku,
//   image.storageKey.
// -------------------------------------------------------------------------------------------------

public sealed record CatalogImportFile(
    int FormatVersion,
    IReadOnlyList<ColorImport>? Colors,
    IReadOnlyList<SizeImport>? Sizes,
    IReadOnlyList<AttributeImport>? AttributeDefinitions,
    IReadOnlyList<CategoryImport>? Categories,
    IReadOnlyList<ProductImport>? Products)
{
    public const int SupportedFormatVersion = 1;
}

public sealed record ColorImport(string Code, string NameHe, string ColorFamily, string HexCode);

public sealed record SizeImport(string SizeSystem, string Label, int SortOrder);

public sealed record AttributeImport(
    string Key,
    string LabelHe,
    string Description,
    string DataType,
    IReadOnlyList<AllowedValue>? AllowedValues,
    string? Unit,
    IReadOnlyList<string>? Synonyms,
    bool IsFilterable,
    bool IsSearchable);

public sealed record CategoryAttributeImport(string Key, bool IsRequired, int DisplayOrder);

/// <param name="ParentSlug">Must refer to a category that already exists or appears EARLIER in the file.</param>
public sealed record CategoryImport(
    string Slug,
    string? ParentSlug,
    string NameHe,
    string? DescriptionHe,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyList<string>? AllowedSizeSystems,
    IReadOnlyList<CategoryAttributeImport>? Attributes);

public sealed record VariantImport(
    string Sku, string? ColorCode, string? SizeSystem, string? SizeLabel,
    decimal Price, decimal? SalePrice, int StockQuantity, bool IsActive);

public sealed record ImageImport(string StorageKey, string? ColorCode, string AltText, int DisplayOrder, bool IsPrimary);

/// <param name="Attributes">JSON object; omit a key when the value is unknown (null is rejected).</param>
/// <param name="IsActive">true = publish (requires an active variant and all required attributes).</param>
public sealed record ProductImport(
    string Slug,
    string PrimaryCategorySlug,
    IReadOnlyList<string>? AdditionalCategorySlugs,
    string NameHe,
    string DescriptionHe,
    JsonElement Attributes,
    bool IsActive,
    IReadOnlyList<VariantImport>? Variants,
    IReadOnlyList<ImageImport>? Images);

/// <summary>What an import run did. Existing natural keys are skipped, never overwritten.</summary>
public sealed record CatalogImportReport(
    int ColorsCreated,
    int SizesCreated,
    int AttributesCreated,
    int CategoriesCreated,
    int CategoryAttributesCreated,
    int ProductsCreated,
    IReadOnlyList<string> Skipped,
    IReadOnlyList<ImportStageTiming> Stages);

/// <summary>Wall-clock time of one import stage (inside the transaction) and how many entities it created.</summary>
public sealed record ImportStageTiming(string Stage, int Created, long Milliseconds);
