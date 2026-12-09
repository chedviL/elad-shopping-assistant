using Microsoft.EntityFrameworkCore;
using Shopping.Domain.Skeleton;

namespace Shopping.Infrastructure.Persistence;

public sealed class ShoppingDbContext(DbContextOptions<ShoppingDbContext> options) : DbContext(options)
{
    public DbSet<SkeletonItem> SkeletonItems => Set<SkeletonItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // pgvector must exist before any vector column; the migration emits CREATE EXTENSION IF NOT EXISTS.
        modelBuilder.HasPostgresExtension("vector");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShoppingDbContext).Assembly);
    }
}
