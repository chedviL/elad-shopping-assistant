using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Shopping.Infrastructure.Identity;

namespace Shopping.Tests.Integration.Infrastructure;

/// <summary>
/// Clients that behave like the Angular app in a browser: a cookie jar, and the anti-forgery header copied from the
/// XSRF-TOKEN cookie on every state-changing request (what Angular's HttpClient does).
/// </summary>
public static class Browser
{
    public const string TestPassword = "Test-Passw0rd!";
    private static readonly Uri BaseAddress = new("http://localhost");

    /// <summary>A browser without a session that already fetched its anti-forgery token (GET /api/auth/me).</summary>
    public static async Task<BrowserClient> AnonymousAsync<TEntry>(this WebApplicationFactory<TEntry> factory, CancellationToken ct)
        where TEntry : class
    {
        var cookies = new CookieContainer();
        var client = factory.CreateDefaultClient(BaseAddress, new XsrfHandler(cookies), new CookieContainerHandler(cookies));
        var browser = new BrowserClient(client, cookies);
        (await client.GetAsync("/api/auth/me", ct)).EnsureSuccessStatusCode();
        return browser;
    }

    /// <summary>Signs a (new, unless named) user in through POST /api/auth/login.</summary>
    public static async Task<BrowserClient> SignedInAsync<TEntry>(this WebApplicationFactory<TEntry> factory, CancellationToken ct,
        string? email = null, string password = TestPassword) where TEntry : class
    {
        email ??= $"user-{Guid.NewGuid():N}@forma.test";
        await EnsureUserAsync(factory, email, password);
        var browser = await factory.AnonymousAsync(ct);
        var response = await browser.LoginAsync(email, password, ct);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException($"Sign-in failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(ct)}");
        return browser;
    }

    public static async Task EnsureUserAsync<TEntry>(WebApplicationFactory<TEntry> factory, string email, string password = TestPassword)
        where TEntry : class
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        if (await users.FindByEmailAsync(email) is not null) return;
        var result = await users.CreateAsync(new AppUser { UserName = email, Email = email, LockoutEnabled = true }, password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Code)));
    }

    private sealed class XsrfHandler(CookieContainer cookies) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head
                && !request.Headers.Contains("X-XSRF-TOKEN") && !request.Options.TryGetValue(BrowserClient.NoXsrf, out _)
                && cookies.GetCookies(BaseAddress)["XSRF-TOKEN"] is { } token)
                request.Headers.Add("X-XSRF-TOKEN", token.Value);
            return base.SendAsync(request, ct);
        }
    }
}

public sealed class BrowserClient(HttpClient client, CookieContainer cookies) : IDisposable
{
    /// <summary>Set on a request to send it without the anti-forgery header (a forged cross-site request).</summary>
    public static readonly HttpRequestOptionsKey<bool> NoXsrf = new("no-xsrf");

    public HttpClient Http { get; } = client;
    public CookieContainer Cookies { get; } = cookies;

    public Task<HttpResponseMessage> LoginAsync(string email, string password, CancellationToken ct) =>
        Http.PostAsJsonAsync("/api/auth/login", new { email, password }, ct);

    public Task<HttpResponseMessage> LogoutAsync(CancellationToken ct) => Http.PostAsync("/api/auth/logout", null, ct);

    public Cookie? Cookie(string name) => Cookies.GetCookies(new Uri("http://localhost"))[name];

    public void Dispose() => Http.Dispose();
}

/// <summary>Raw SQL against a test database (positional parameters $1, $2 ...), to inspect what the API really stored.</summary>
public static class Db
{
    public static async Task<T> ScalarAsync<T>(string connectionString, string sql, params object?[] args)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        foreach (var arg in args) command.Parameters.Add(new Npgsql.NpgsqlParameter { Value = arg ?? DBNull.Value });
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public static async Task<List<T>> ListAsync<T>(string connectionString, string sql, params object?[] args)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        foreach (var arg in args) command.Parameters.Add(new Npgsql.NpgsqlParameter { Value = arg ?? DBNull.Value });
        await using var reader = await command.ExecuteReaderAsync();
        var result = new List<T>();
        while (await reader.ReadAsync()) result.Add(reader.GetFieldValue<T>(0));
        return result;
    }

    public static async Task<int> ExecuteAsync(string connectionString, string sql, params object?[] args)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        foreach (var arg in args) command.Parameters.Add(new Npgsql.NpgsqlParameter { Value = arg ?? DBNull.Value });
        return await command.ExecuteNonQueryAsync();
    }
}
