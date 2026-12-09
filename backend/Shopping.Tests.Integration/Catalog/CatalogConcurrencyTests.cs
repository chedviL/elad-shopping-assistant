using Microsoft.Extensions.DependencyInjection;
using Shopping.Application.Catalog;
using Shopping.Domain.Common;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>
/// Real concurrency against PostgreSQL: the catalog write lock (pg_advisory_xact_lock) serializes writers,
/// is released on rollback, never blocks readers, and turns read-check-write races into clean rejections.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class CatalogConcurrencyTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private CatalogDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await postgres.CatalogDatabaseAsync(nameof(CatalogConcurrencyTests));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Advisory locks currently granted in this test database.</summary>
    private Task<long> HeldAdvisoryLocks() => _db.ScalarAsync<long>("""
        SELECT count(*) FROM pg_locks
        WHERE locktype = 'advisory' AND granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
        """);

    /// <summary>Starts a catalog write in its own scope that holds the lock until <paramref name="release"/> completes.</summary>
    private Task HoldLock(TaskCompletionSource entered, Task release, bool fail = false) => Task.Run(async () =>
    {
        using var scope = _db.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ICatalogStore>().InTransactionAsync(async _ =>
        {
            entered.SetResult();
            await release;
            if (fail) throw new InvalidOperationException("simulated failure inside the transaction");
        }, Ct);
    });

    [Fact]
    public async Task A_second_writer_waits_for_the_first_and_readers_are_not_blocked()
    {
        var aEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var aRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var a = HoldLock(aEntered, aRelease.Task);
        await aEntered.Task.WaitAsync(Wait, Ct);
        Assert.Equal(1L, await HeldAdvisoryLocks());

        // Writer B (a real use case) must block on the lock while A holds it.
        var name = Unique("cat");
        var b = _db.RunAsync<CategoryService>(s => s.CreateAsync(
            new CreateCategoryCommand(name, null, "קטגוריית מקביליות", null, 99, true, null), Ct));
        await Task.Delay(TimeSpan.FromSeconds(1), Ct);
        Assert.False(b.IsCompleted, "the second writer must wait for the catalog lock");

        // Readers never take the lock: queries and registry reads complete while A is still holding it.
        var products = await _db.RunAsync<ICatalogQueries, IReadOnlyList<ProductMatch>>(q => q.FindAvailableProductsAsync(new ProductQuery(), Ct))
            .WaitAsync(Wait, Ct);
        Assert.NotEmpty(products);
        await _db.RunAsync<AttributeRegistryService, IReadOnlyList<EffectiveAttributeInfo>>(r => r.GetEffectiveAttributesAsync("backpacks", Ct))
            .WaitAsync(Wait, Ct);
        Assert.False(b.IsCompleted);

        aRelease.SetResult();
        await a.WaitAsync(Wait, Ct);
        await b.WaitAsync(Wait, Ct); // B proceeds as soon as A commits
        Assert.Equal(1L, await _db.ScalarAsync<long>("SELECT count(*) FROM categories WHERE slug = $1", name));
        Assert.Equal(0L, await HeldAdvisoryLocks());
    }

    [Fact]
    public async Task The_lock_is_released_when_the_transaction_fails()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failing = HoldLock(entered, release.Task, fail: true);
        await entered.Task.WaitAsync(Wait, Ct);

        release.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing.WaitAsync(Wait, Ct));
        Assert.Equal(0L, await HeldAdvisoryLocks());

        // A business-rule failure (rolled back) also releases it: the next writer is not blocked.
        await Rejects("category_cycle", () => _db.RunAsync<CategoryService>(s => s.MoveAsync("bags", "backpacks", Ct)));
        var name = Unique("cat");
        await _db.RunAsync<CategoryService>(s => s.CreateAsync(
            new CreateCategoryCommand(name, null, "אחרי כשל", null, 98, true, null), Ct)).WaitAsync(Wait, Ct);
        Assert.Equal(0L, await HeldAdvisoryLocks());
    }

    [Fact]
    public async Task Concurrent_opposite_moves_can_never_create_a_cycle()
    {
        for (var round = 0; round < 5; round++)
        {
            var x = Unique("cx");
            var y = Unique("cy");
            await _db.RunAsync<CategoryService>(s => s.CreateAsync(new CreateCategoryCommand(x, null, "X", null, 1, true, null), Ct));
            await _db.RunAsync<CategoryService>(s => s.CreateAsync(new CreateCategoryCommand(y, null, "Y", null, 2, true, null), Ct));

            // Each move alone is valid; both together would make X and Y each other's parent.
            var outcomes = await Task.WhenAll(
                Outcome(() => _db.RunAsync<CategoryService>(s => s.MoveAsync(x, y, Ct))),
                Outcome(() => _db.RunAsync<CategoryService>(s => s.MoveAsync(y, x, Ct))));

            Assert.Single(outcomes, o => o == "ok");
            Assert.Single(outcomes, o => o == "category_cycle");
            Assert.Equal(1L, await _db.ScalarAsync<long>(
                "SELECT count(*) FROM categories WHERE slug IN ($1, $2) AND parent_id IS NOT NULL", x, y));
        }
    }

    [Fact]
    public async Task Concurrent_creation_of_the_same_sku_lets_exactly_one_win()
    {
        var sku = UniqueSku("RACE");
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Outcome(() => _db.RunAsync<ProductService>(s =>
            s.CreateAsync(Shoe(Unique("race"), true, new VariantInput(sku, "black", "footwear_eu", "38", 100m, null, 1)), Ct)))));

        Assert.Single(outcomes, o => o == "ok");
        Assert.All(outcomes.Where(o => o != "ok"), o => Assert.Equal("duplicate_sku", o)); // a clean rule, not a 500
        Assert.Equal(1L, await _db.ScalarAsync<long>("SELECT count(*) FROM product_variants WHERE sku = $1", sku));
    }

    private static async Task<string> Outcome(Func<Task> action)
    {
        try
        {
            await action();
            return "ok";
        }
        catch (DomainRuleException ex)
        {
            return ex.Code;
        }
    }
}
