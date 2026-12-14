using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shopping.Application.Skeleton;
using Shopping.Domain.Skeleton;
using Shopping.Tests.Integration.Infrastructure;

namespace Shopping.Tests.Integration;

/// <summary>
/// Proves .NET ↔ PostgreSQL (migrations, seed, pgvector distance) and the protection of
/// internal routes, through the real HTTP pipeline.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class SkeletonApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private ApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = new ApiFactory(postgres.ConnectionString);
        _client = (await _factory.SignedInAsync(Ct)).Http; // the diagnostics page is behind sign-in too
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Liveness_and_readiness_are_healthy_with_real_postgres_and_pgvector()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/live", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/ready", Ct)).StatusCode);
    }

    [Fact]
    public async Task Internal_tool_without_token_is_rejected()
    {
        var response = await _client.PostAsJsonAsync("/internal/tools/skeleton/lookup-sku", new { sku = "SKL-001" }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Internal_tool_with_wrong_token_is_rejected()
    {
        using var request = ToolRequest(HttpMethod.Post, "/internal/tools/skeleton/lookup-sku", new { sku = "SKL-001" }, "wrong-token");
        var response = await _client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Lookup_returns_live_facts_from_the_seeded_database()
    {
        var found = await SendToolAsync<SkuLookupResult>(HttpMethod.Post, "/internal/tools/skeleton/lookup-sku", new { sku = "SKL-001" });
        Assert.Equal("found", found.Status);
        Assert.Equal(249.90m, found.Item!.Price);
        Assert.Equal(7, found.Item.StockQuantity);
        Assert.True(found.Item.InStock);

        var outOfStock = await SendToolAsync<SkuLookupResult>(HttpMethod.Post, "/internal/tools/skeleton/lookup-sku", new { sku = "skl-002" });
        Assert.False(outOfStock.Item!.InStock);

        var missing = await SendToolAsync<SkuLookupResult>(HttpMethod.Post, "/internal/tools/skeleton/lookup-sku", new { sku = "NOPE-404" });
        Assert.Equal("not_found", missing.Status);
    }

    [Fact]
    public async Task Pgvector_cosine_ranking_works_through_ef_core_and_npgsql()
    {
        // Unique model name isolates this test's vectors from any other data in the shared DB.
        var model = $"test-model-{Guid.NewGuid():N}";
        for (var id = 1; id <= 3; id++)
        {
            using var put = ToolRequest(HttpMethod.Put, $"/internal/index/skeleton/documents/{id}/embedding",
                new SaveEmbeddingRequest(Axis(id), model));
            Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(put, Ct)).StatusCode);
        }

        // Query mostly along axis 2, a little along axis 3 → expected order: item 2, item 3, item 1.
        var query = new float[SkeletonItem.EmbeddingDimensions];
        query[2] = 0.9f;
        query[3] = 0.3f;
        var result = await SendToolAsync<NearestResult>(HttpMethod.Post, "/internal/tools/skeleton/nearest",
            new NearestRequest(query, model, 3));

        Assert.Equal([2L, 3L, 1L], result.Items.Select(i => i.Id));
        Assert.True(result.Items[0].Distance < result.Items[1].Distance);
        Assert.Equal(1.0, result.Items[2].Distance, precision: 5); // orthogonal → cosine distance 1

        // Vectors from another model are never compared.
        var otherModel = await SendToolAsync<NearestResult>(HttpMethod.Post, "/internal/tools/skeleton/nearest",
            new NearestRequest(query, "some-other-model", 3));
        Assert.Empty(otherModel.Items);
    }

    [Fact]
    public async Task Documents_for_indexing_lists_items_missing_an_embedding_for_the_model()
    {
        var result = await SendToolAsync<IndexDocumentsResult>(HttpMethod.Get,
            $"/internal/index/skeleton/documents?model=never-used-{Guid.NewGuid():N}", null);
        Assert.Equal(SkeletonItem.EmbeddingDimensions, result.Dimensions);
        Assert.Equal(4, result.Documents.Count);
        Assert.Contains("תיק גב שחור", result.Documents[0].Text);
    }

    [Fact]
    public async Task Wrong_vector_dimension_is_a_validation_error_with_a_code()
    {
        using var request = ToolRequest(HttpMethod.Post, "/internal/tools/skeleton/nearest",
            new NearestRequest(new float[5], "m", 3));
        var response = await _client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("invalid_dimensions", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Unreachable_ai_service_is_reported_as_503_not_as_an_empty_answer()
    {
        var response = await _client.PostAsJsonAsync("/api/skeleton/run", new { message = "שלום" }, Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("ai_service_unavailable", problem.GetProperty("code").GetString());
        Assert.True(response.Headers.Contains("X-Correlation-Id"));
    }

    [Fact]
    public async Task Status_reports_database_ok_and_ai_service_down()
    {
        var status = await _client.GetFromJsonAsync<JsonElement>("/api/system/status", Ct);
        Assert.True(status.GetProperty("database").GetProperty("ok").GetBoolean());
        Assert.StartsWith("17.", status.GetProperty("databaseInfo").GetProperty("serverVersion").GetString());
        Assert.False(string.IsNullOrEmpty(status.GetProperty("databaseInfo").GetProperty("pgvectorVersion").GetString()));
        Assert.False(status.GetProperty("aiService").GetProperty("ok").GetBoolean());
    }

    private async Task<T> SendToolAsync<T>(HttpMethod method, string url, object? body)
    {
        using var request = ToolRequest(method, url, body, ApiFactory.ToolsToken);
        var response = await _client.SendAsync(request, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private static HttpRequestMessage ToolRequest(HttpMethod method, string url, object? body, string token = ApiFactory.ToolsToken)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);
        return request;
    }

    private static float[] Axis(int axis)
    {
        var v = new float[SkeletonItem.EmbeddingDimensions];
        v[axis] = 1f;
        return v;
    }
}
