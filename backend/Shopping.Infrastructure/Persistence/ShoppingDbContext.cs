using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Conversations;
using Shopping.Domain.Search;
using Shopping.Domain.Skeleton;
using Shopping.Infrastructure.Identity;
using Shopping.Infrastructure.Persistence.Configurations;

namespace Shopping.Infrastructure.Persistence;

/// <summary>
/// The one database of the API. Identity's user tables (no roles) and the Data Protection key ring live here too, so
/// every API instance shares the same accounts, sessions and cookie keys (docs/AUTHENTICATION.md).
/// </summary>
public sealed class ShoppingDbContext(DbContextOptions<ShoppingDbContext> options)
    : IdentityUserContext<AppUser, Guid>(options), IDataProtectionKeyContext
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

    // Authentication: server-side sessions (revocation) and the shared ASP.NET Core Data Protection key ring.
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // No automatic index per foreign key: every index is declared explicitly and justified in the
        // configurations (several FKs are already covered by a composite key or unique index).
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // pgvector must exist before any vector column; the migration emits CREATE EXTENSION IF NOT EXISTS.
        modelBuilder.HasPostgresExtension("vector");
        base.OnModelCreating(modelBuilder); // Identity's model first; the names below override its defaults
        IdentityModel.Apply(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShoppingDbContext).Assembly);
        SnakeCaseNaming.Apply(modelBuilder, entity => entity.ClrType != typeof(SkeletonItem));
    }
}
