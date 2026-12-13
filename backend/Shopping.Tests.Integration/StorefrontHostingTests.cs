using System.Net;
using System.Text.Json;
using Shopping.Tests.Integration.Infrastructure;

namespace Shopping.Tests.Integration;

/// <summary>
/// The container serves the Angular build (wwwroot) next to the API (master document §15.2). Deep links get index.html,
/// hashed assets are cached for a year, and an unknown API path is a JSON 404, never the SPA page.
/// Every response carries baseline security headers; the HTML page carries the Content-Security-Policy.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class StorefrontHostingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly string _webRoot = Directory.CreateTempSubdirectory("forma-wwwroot-").FullName;
    private ApiFactory _factory = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "index.html"), "<!doctype html><title>FORMA</title><app-root></app-root>", Ct);
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "main-ABCD1234.js"), "console.log(1)", Ct);
        var connection = await postgres.CreateDatabaseAsync($"t_host_{Guid.NewGuid():N}"[..30]);
        _factory = new ApiFactory(connection, webRoot: _webRoot);
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        Directory.Delete(_webRoot, recursive: true);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/p/city-running-shoe")]
    [InlineData("/c/footwear?page=2")]
    public async Task Deep_links_get_the_storefront_page_with_its_security_policy(string path)
    {
        var response = await _client.GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<app-root>", await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var csp = string.Join(' ', response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("script-src 'self'", csp);
        Assert.Contains("img-src 'self' data: https://storage.googleapis.com", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Hashed_assets_are_cached_and_a_missing_file_is_404_not_the_page()
    {
        var asset = await _client.GetAsync("/main-ABCD1234.js", Ct);
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        Assert.Equal("public, max-age=31536000, immutable", asset.Headers.CacheControl?.ToString());

        var missing = await _client.GetAsync("/missing-file.js", Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Theory]
    [InlineData("/api/does-not-exist")]
    [InlineData("/api/catalog/nothing/here")]
    [InlineData("/internal/whatever")]
    [InlineData("/health/unknown")]
    public async Task An_unknown_api_path_is_a_json_404_never_the_storefront(string path)
    {
        var response = await _client.GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("not_found", body.RootElement.GetProperty("code").GetString());
        Assert.False(response.Headers.Contains("Content-Security-Policy"));
    }

    [Fact]
    public async Task Api_responses_carry_the_baseline_security_headers()
    {
        var response = await _client.GetAsync("/health/live", Ct);

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
    }
}
