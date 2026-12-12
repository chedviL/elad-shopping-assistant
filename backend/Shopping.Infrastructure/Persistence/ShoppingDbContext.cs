using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Conversations;
using Shopping.Domain.Search;
using Shopping.Domain.Skeleton;

namespace Shopping.Infrastructure.Persistence;

public sealed class ShoppingDbContext(DbContextOptions<ShoppingDbContext> options) : DbContext(options)
{
    // TEMPORARY (Phase 1). Kept until the product indexing path replaces the skeleton diagnostics (Phase 3).
    public DbSet<SkeletonItem> SkeletonItems => Set<SkeletonItem>();

    // Catalog
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<Color> Colors => Set<Color>();
    public DbSet<Size> Sizes => Set<Size>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();

    // Retrieval
    public DbSet<AttributeDefinition> AttributeDefinitions => Set<AttributeDefinition>();
    public DbSet<CategoryAttribute> CategoryAttributes => Set<CategoryAttribute>();
    public DbSet<ProductSearchDocument> ProductSearchDocuments => Set<ProductSearchDocument>();

    // Conversations (public chat API): server-side context per owner
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationMessage> ConversationMessages => Set<ConversationMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // No automatic index per foreign key: every index is declared explicitly and justified in the
        // configurations (several FKs are already covered by a composite key or unique index).
        configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // pgvector must exist before any vector column; the migration emits CREATE EXTENSION IF NOT EXISTS.
        modelBuilder.HasPostgresExtension("vector");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShoppingDbContext).Assembly);
        SnakeCaseNaming.Apply(modelBuilder, entity => entity.ClrType != typeof(SkeletonItem));
    }
}
