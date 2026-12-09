using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shopping.Tests.Integration.Infrastructure;
using Testcontainers.PostgreSql;

// One PostgreSQL container for the whole assembly.
[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Shopping.Tests.Integration.Infrastructure;

/// <summary>Test classes in this collection run one after another (they share one database).</summary>
[CollectionDefinition(Name)]
public sealed class DatabaseCollection
{
    public const string Name = "database";
}

/// <summary>Real PostgreSQL 17 with pgvector — the same image Docker Compose uses (never EF InMemory).</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "pgvector/pgvector:1.0.0-pg17";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image)
        // Hard cap so tests cannot exhaust the developer machine's memory.
        .WithCreateParameterModifier(p =>
        {
            p.HostConfig ??= new();
            p.HostConfig.Memory = 512L * 1024 * 1024;
            p.HostConfig.MemorySwap = 512L * 1024 * 1024; // no swap beyond the cap
        })
        .WithLabel("elad-shopping.dev", "1")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}

/// <summary>Boots the real API (Program.cs) in memory with test configuration.</summary>
public sealed class ApiFactory(
    string connectionString,
    string environment = "Development",
    IReadOnlyDictionary<string, string?>? overrides = null,
    ILoggerProvider? extraLogger = null) : WebApplicationFactory<Program>
{
    public const string ToolsToken = "integration-test-tools-token";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);

        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Shopping"] = connectionString,
            ["InternalAuth:StaticToken"] = ToolsToken,
            // Nothing listens here: lets tests prove that a dead AI service yields 503, not an empty answer.
            ["AiService:BaseUrl"] = "http://127.0.0.1:9",
            ["AiService:TimeoutSeconds"] = "5",
            ["Diagnostics:Enabled"] = "true",
            ["Database:ApplyMigrationsOnStartup"] = "true",
        };
        foreach (var (key, value) in overrides ?? new Dictionary<string, string?>()) settings[key] = value;

        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
        if (extraLogger is not null) builder.ConfigureLogging(logging => logging.AddProvider(extraLogger));
    }
}
