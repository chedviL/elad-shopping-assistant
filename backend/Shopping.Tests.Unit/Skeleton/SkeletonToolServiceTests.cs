using Shopping.Application.Abstractions;
using Shopping.Application.Common;
using Shopping.Application.Skeleton;
using Shopping.Domain.Skeleton;

namespace Shopping.Tests.Unit.Skeleton;

public sealed class SkeletonToolServiceTests
{
    private readonly FakeRepository _repository = new();
    private readonly SkeletonToolService _service;

    public SkeletonToolServiceTests()
    {
        _repository.Items.Add(new SkeletonItem(1, "SKL-001", "תיק", "תיאור", 249.90m, 7));
        _repository.Items.Add(new SkeletonItem(2, "SKL-002", "נעליים", "תיאור", 289m, 0));
        _service = new SkeletonToolService(_repository, TimeProvider.System);
    }

    [Fact]
    public async Task Lookup_normalizes_sku_and_returns_live_facts()
    {
        var result = await _service.LookupSkuAsync(new LookupSkuRequest("  skl-002 "), CancellationToken.None);

        Assert.Equal("found", result.Status);
        Assert.Equal(289m, result.Item!.Price);
        Assert.Equal("ILS", result.Item.Currency);
        Assert.False(result.Item.InStock);
    }

    [Fact]
    public async Task Lookup_of_unknown_sku_is_not_found_not_an_error()
    {
        var result = await _service.LookupSkuAsync(new LookupSkuRequest("NOPE-1"), CancellationToken.None);
        Assert.Equal("not_found", result.Status);
        Assert.Null(result.Item);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("THIS-SKU-IS-FAR-TOO-LONG-TO-BE-VALID-0001")]
    public async Task Lookup_rejects_invalid_sku(string sku)
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(
            () => _service.LookupSkuAsync(new LookupSkuRequest(sku), CancellationToken.None));
        Assert.Equal("invalid_sku", ex.Code);
    }

    [Fact]
    public async Task Nearest_rejects_wrong_dimensions()
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(
            () => _service.FindNearestAsync(new NearestRequest(new float[10], "m"), CancellationToken.None));
        Assert.Equal("invalid_dimensions", ex.Code);
    }

    [Fact]
    public async Task Nearest_rejects_non_finite_values()
    {
        var vector = UnitVector(0);
        vector[5] = float.NaN;
        var ex = await Assert.ThrowsAsync<RequestValidationException>(
            () => _service.FindNearestAsync(new NearestRequest(vector, "m"), CancellationToken.None));
        Assert.Equal("invalid_vector", ex.Code);
    }

    [Fact]
    public async Task Nearest_rejects_zero_vector()
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => _service.FindNearestAsync(
            new NearestRequest(new float[SkeletonItem.EmbeddingDimensions], "m"), CancellationToken.None));
        Assert.Equal("invalid_vector", ex.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(SkeletonToolService.MaxNearestLimit + 1)]
    public async Task Nearest_enforces_limit_bounds(int limit)
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(
            () => _service.FindNearestAsync(new NearestRequest(UnitVector(0), "m", limit), CancellationToken.None));
        Assert.Equal("invalid_limit", ex.Code);
    }

    [Fact]
    public async Task Save_embedding_for_missing_item_is_rejected()
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => _service.SaveEmbeddingAsync(
            99, new SaveEmbeddingRequest(UnitVector(0), "m"), CancellationToken.None));
        Assert.Equal("not_found", ex.Code);
    }

    [Fact]
    public async Task Save_embedding_stores_vector_and_model()
    {
        await _service.SaveEmbeddingAsync(1, new SaveEmbeddingRequest(UnitVector(3), "model-a"), CancellationToken.None);

        Assert.Equal("model-a", _repository.Items[0].EmbeddingModel);
        Assert.Equal(1, _repository.SaveCount);
    }

    private static float[] UnitVector(int axis)
    {
        var v = new float[SkeletonItem.EmbeddingDimensions];
        v[axis] = 1f;
        return v;
    }

    private sealed class FakeRepository : ISkeletonItemRepository
    {
        public List<SkeletonItem> Items { get; } = [];
        public int SaveCount { get; private set; }

        public Task<SkeletonItem?> FindBySkuAsync(string sku, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(i => i.Sku == sku));

        public Task<SkeletonItem?> FindByIdAsync(long id, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(i => i.Id == id));

        public Task<IReadOnlyList<SkeletonItem>> ListNeedingEmbeddingAsync(string model, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SkeletonItem>>(Items.Where(i => i.EmbeddingModel != model).ToList());

        public Task<IReadOnlyList<NearestItem>> FindNearestAsync(float[] q, string model, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NearestItem>>([]);

        public Task SaveChangesAsync(CancellationToken ct)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
