using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Shopping.Infrastructure.Identity;
using Shopping.Infrastructure.Persistence;
using Shopping.Infrastructure.Seed;
using Shopping.Tests.Integration.Infrastructure;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>
/// The Phase 6 upgrade on a database as Phase 5 left it (catalog + anonymous conversations): nothing in the catalog
/// changes, legacy conversations and their messages are kept untouched but owned by no user, and the demo accounts are
/// then created once, however often seeding runs.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class AuthMigrationTests(PostgresFixture postgres)
{
    private const string Phase5Migration = "20261211092433_PublicConversations";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Upgrading_a_phase5_database_keeps_the_catalog_and_isolates_legacy_conversations()
    {
        var connection = await postgres.CreateDatabaseAsync($"t_authmig_{Guid.NewGuid():N}"[..30]);
        await using var factory = new ApiFactory(connection, overrides: new Dictionary<string, string?>
        {
            ["Database:ApplyMigrationsOnStartup"] = "false",
            ["DemoAccounts:Enabled"] = "false",
        });

        // 1. Phase 5: schema, catalog and an anonymous conversation with a turn.
        await WithContext(factory, db => db.GetService<IMigrator>().MigrateAsync(Phase5Migration, Ct));
        await DevelopmentCatalogSeeder.SeedAsync(factory.Services, Ct);
        var legacy = Guid.NewGuid();
        await Db.ExecuteAsync(connection, """
            INSERT INTO conversations (id, owner_id, created_at, updated_at, version, message_count) VALUES ($1, 'anon:old', now(), now(), 1, 2);
            """, legacy);
        await Db.ExecuteAsync(connection, """
            INSERT INTO conversation_messages (id, conversation_id, sequence_number, role, text, client_message_id, created_at)
            VALUES (gen_random_uuid(), $1, 1, 'user', 'שלום', 'm-1', now());
            """, legacy);
        var catalogBefore = await CatalogFingerprint(connection);

        // 2. Upgrade.
        await WithContext(factory, db => db.GetService<IMigrator>().MigrateAsync(null, Ct));
        await WithContext(factory, async db => Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct)));

        Assert.Equal(catalogBefore, await CatalogFingerprint(connection));
        Assert.Equal("anon:old", await Db.ScalarAsync<string>(connection, "SELECT owner_id FROM conversations WHERE id = $1", legacy));
        Assert.Equal(0L, await Db.ScalarAsync<long>(connection, "SELECT count(*) FROM conversations WHERE user_id IS NOT NULL"));
        Assert.Equal(1L, await Db.ScalarAsync<long>(connection, "SELECT count(*) FROM conversation_messages WHERE conversation_id = $1", legacy));

        // 3. Demo accounts: created once, a second run creates nothing and changes nothing.
        var options = new Dictionary<string, string?> { ["Database:ApplyMigrationsOnStartup"] = "false" };
        await using (var first = new ApiFactory(connection, overrides: options)) _ = first.Services;
        var hashes = await Db.ListAsync<string>(connection, "SELECT password_hash FROM users ORDER BY email");
        await using (var second = new ApiFactory(connection, overrides: options))
        {
            var report = await DemoAccountSeeder.SeedAsync(second.Services, Ct);
            Assert.Equal((0, 2), (report.Created, report.Existing));
        }
        Assert.Equal(hashes, await Db.ListAsync<string>(connection, "SELECT password_hash FROM users ORDER BY email"));
        Assert.Equal(2, hashes.Count);
        Assert.Equal(0L, await Db.ScalarAsync<long>(connection, "SELECT count(*) FROM conversations WHERE user_id IS NOT NULL"));
    }

    private static Task<string> CatalogFingerprint(string connection) => Db.ScalarAsync<string>(connection, """
        SELECT concat_ws('|',
          (SELECT md5(string_agg(p::text, ',' ORDER BY p.id)) FROM products p),
          (SELECT md5(string_agg(v::text, ',' ORDER BY v.id)) FROM product_variants v),
          (SELECT md5(string_agg(i::text, ',' ORDER BY i.id)) FROM product_images i),
          (SELECT md5(string_agg(c::text, ',' ORDER BY c.id)) FROM categories c),
          (SELECT md5(coalesce(string_agg(d::text, ',' ORDER BY d.product_id), '')) FROM product_search_documents d))
        """);

    private static async Task WithContext(ApiFactory factory, Func<ShoppingDbContext, Task> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<ShoppingDbContext>());
    }
}
