using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Shopping.Infrastructure.Persistence;

/// <summary>
/// Used only by `dotnet ef migrations add`, which does not connect to a database.
/// Keeps migration authoring independent of API startup configuration and secrets.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ShoppingDbContext>
{
    public ShoppingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ShoppingDbContext>()
            .UseNpgsql("Host=design-time-only", npgsql => npgsql.UseVector())
            .Options;
        return new ShoppingDbContext(options);
    }
}
