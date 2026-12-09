using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Search;
using Shopping.Infrastructure.Persistence.Converters;

namespace Shopping.Infrastructure.Persistence.Configurations;

internal sealed class AttributeDefinitionConfiguration : IEntityTypeConfiguration<AttributeDefinition>
{
    public void Configure(EntityTypeBuilder<AttributeDefinition> b)
    {
        var types = string.Join(", ", AttributeDataTypes.AllCodes.Select(c => $"'{c}'"));
        b.ToTable("attribute_definitions", t =>
        {
            t.HasCheckConstraint("ck_attribute_definitions_key_format", $"key ~ '{CatalogFormats.CodePattern}'");
            t.HasCheckConstraint("ck_attribute_definitions_data_type", $"data_type IN ({types})");
            // Allowed values exist exactly for enum types, and are a JSON array.
            t.HasCheckConstraint("ck_attribute_definitions_allowed_values",
                "(data_type IN ('enum', 'enum_list')) = (allowed_values IS NOT NULL) "
                + "AND (allowed_values IS NULL OR jsonb_typeof(allowed_values) = 'array')");
            t.HasCheckConstraint("ck_attribute_definitions_unit_numeric_only", "unit IS NULL OR data_type IN ('integer', 'decimal')");
            t.HasCheckConstraint("ck_attribute_definitions_unit_supported", $"unit IS NULL OR unit IN ({Sql.UnitList})");
            t.HasCheckConstraint("ck_attribute_definitions_synonyms_array", "jsonb_typeof(synonyms) = 'array'");
            t.HasCheckConstraint("ck_attribute_definitions_label_not_blank", "btrim(label_he) <> ''");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).UseIdentityByDefaultColumn();
        b.Property(x => x.Key).HasMaxLength(CatalogFormats.CodeMaxLength).IsRequired();
        b.Property(x => x.LabelHe).HasMaxLength(AttributeDefinition.LabelMaxLength).IsRequired();
        b.Property(x => x.Description).HasMaxLength(AttributeDefinition.DescriptionMaxLength).IsRequired();
        b.Property(x => x.DataType).HasDataTypeCode().HasMaxLength(20).IsRequired();
        b.Property(x => x.AllowedValues).HasAllowedValuesJson();
        b.Property(x => x.Unit).HasMaxLength(AttributeDefinition.UnitMaxLength);
        b.Property(x => x.Synonyms).HasStringListJson().HasDbDefaultSql("'[]'::jsonb").IsRequired();
        b.Property(x => x.IsFilterable).HasDbDefault(false);
        b.Property(x => x.IsSearchable).HasDbDefault(false);
        b.Property(x => x.IsActive).HasDbDefault(true);

        b.HasIndex(x => x.Key).IsUnique();
    }
}

internal sealed class CategoryAttributeConfiguration : IEntityTypeConfiguration<CategoryAttribute>
{
    public void Configure(EntityTypeBuilder<CategoryAttribute> b)
    {
        b.ToTable("category_attributes", t =>
            t.HasCheckConstraint("ck_category_attributes_display_order_non_negative", "display_order >= 0"));

        b.HasKey(x => new { x.CategoryId, x.AttributeId });
        b.Property(x => x.IsRequired).HasDbDefault(false);
        b.Property(x => x.DisplayOrder).HasDbDefault(0);
        b.HasIndex(x => x.AttributeId); // "which categories use this attribute" + FK

        b.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AttributeDefinition>().WithMany().HasForeignKey(x => x.AttributeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductSearchDocumentConfiguration : IEntityTypeConfiguration<ProductSearchDocument>
{
    public void Configure(EntityTypeBuilder<ProductSearchDocument> b)
    {
        b.ToTable("product_search_documents", t =>
        {
            t.HasCheckConstraint("ck_product_search_documents_status", "index_status IN ('pending', 'ready', 'failed')");
            // ready <=> an embedding is present; an embedding always carries its model and timestamp.
            t.HasCheckConstraint("ck_product_search_documents_ready_has_embedding", "(index_status = 'ready') = (embedding IS NOT NULL)");
            t.HasCheckConstraint("ck_product_search_documents_embedding_metadata",
                "(embedding IS NULL) = (embedding_model IS NULL) AND (embedding IS NULL) = (embedded_at IS NULL)");
            // pgvector itself rejects NaN/Infinity and wrong dimensions; a zero vector has no cosine direction.
            t.HasCheckConstraint("ck_product_search_documents_embedding_non_zero", "embedding IS NULL OR vector_norm(embedding) > 0");
            t.HasCheckConstraint("ck_product_search_documents_hash_format", "content_hash ~ '^[0-9a-f]{64}$'");
            t.HasCheckConstraint("ck_product_search_documents_text_not_blank", "btrim(document_text) <> ''");
        });

        b.HasKey(x => x.ProductId);
        b.Property(x => x.ProductId).ValueGeneratedNever();
        b.Property(x => x.DocumentText).HasMaxLength(16000).IsRequired();
        // Concurrency tokens: an UPDATE only succeeds if hash and builder version are still what we read,
        // so a slow indexer can never overwrite a newer document (stale_index_result).
        b.Property(x => x.ContentHash).HasMaxLength(64).IsFixedLength().IsRequired().IsConcurrencyToken();
        b.Property(x => x.BuilderVersion).HasMaxLength(ProductSearchDocument.BuilderVersionMaxLength).IsRequired().IsConcurrencyToken();
        b.Property(x => x.Embedding).HasVector(ProductSearchDocument.EmbeddingDimensions);
        b.Property(x => x.EmbeddingModel).HasMaxLength(ProductSearchDocument.ModelMaxLength);
        b.Property(x => x.IndexStatus).HasIndexStatusCode().HasMaxLength(10).HasDbDefault(IndexStatus.Pending);

        // Derived, rebuildable data: the one place where a cascade is safe.
        b.HasOne<Product>().WithOne().HasForeignKey<ProductSearchDocument>(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        // No vector index on purpose: exact search is correct and fast enough for the MVP catalog size.
    }
}
