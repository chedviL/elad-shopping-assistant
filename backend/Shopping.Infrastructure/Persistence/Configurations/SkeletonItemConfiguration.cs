using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pgvector;
using Shopping.Domain.Skeleton;

namespace Shopping.Infrastructure.Persistence.Configurations;

/// <summary>TEMPORARY table for the Phase 1 skeleton. Dropped when the real catalog arrives.</summary>
internal sealed class SkeletonItemConfiguration : IEntityTypeConfiguration<SkeletonItem>
{
    public void Configure(EntityTypeBuilder<SkeletonItem> b)
    {
        b.ToTable("skeleton_items", t =>
        {
            t.HasCheckConstraint("ck_skeleton_items_price_positive", "price > 0");
            t.HasCheckConstraint("ck_skeleton_items_stock_non_negative", "stock_quantity >= 0");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.Sku).HasColumnName("sku").HasMaxLength(32).IsRequired();
        b.HasIndex(x => x.Sku).IsUnique();
        b.Property(x => x.NameHe).HasColumnName("name_he").HasMaxLength(200).IsRequired();
        b.Property(x => x.DescriptionHe).HasColumnName("description_he").HasMaxLength(2000).IsRequired();
        b.Property(x => x.Price).HasColumnName("price").HasPrecision(12, 2); // numeric, never float, for money
        b.Property(x => x.StockQuantity).HasColumnName("stock_quantity");
        b.Property(x => x.EmbeddingModel).HasColumnName("embedding_model").HasMaxLength(100);
        b.Property(x => x.EmbeddedAt).HasColumnName("embedded_at");

        // The Domain keeps a plain float[] (no dependency on Pgvector); Infrastructure maps it to vector(768).
        b.Property(x => x.Embedding)
            .HasColumnName("embedding")
            .HasColumnType($"vector({SkeletonItem.EmbeddingDimensions})")
            .HasConversion(
                v => new Vector(v),
                v => v.ToArray(),
                new ValueComparer<float[]?>(
                    (a, c) => a == null ? c == null : c != null && a.SequenceEqual(c),
                    v => v == null ? 0 : v.Length,
                    v => v == null ? null : v.ToArray()));

        b.Ignore(x => x.IsInStock);
        b.Ignore(x => x.SearchDocument);

        // Minimal, deterministic test data — only to prove communication. SKL-002 is deliberately out of stock.
        b.HasData(
            new { Id = 1L, Sku = "SKL-001", NameHe = "תיק גב שחור לעבודה", DescriptionHe = "תיק גב שחור עם תא מרופד למחשב נייד, מתאים ליום עבודה במשרד.", Price = 249.90m, StockQuantity = 7 },
            new { Id = 2L, Sku = "SKL-002", NameHe = "נעלי ריצה לבנות", DescriptionHe = "נעלי ריצה קלות בצבע לבן עם סוליה גמישה לאימון יומיומי.", Price = 289.00m, StockQuantity = 0 },
            new { Id = 3L, Sku = "SKL-003", NameHe = "מעיל גשם כחול", DescriptionHe = "מעיל קל בצבע כחול עם ברדס. דוחה מים, מתאים לטפטוף קל.", Price = 349.00m, StockQuantity = 3 },
            new { Id = 4L, Sku = "SKL-004", NameHe = "צעיף צמר אפור", DescriptionHe = "צעיף חם ורך מצמר בצבע אפור לימי חורף קרים.", Price = 119.00m, StockQuantity = 12 });
    }
}
