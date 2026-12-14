using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Shopping.Tests.Integration.Infrastructure;

namespace Shopping.Tests.Integration;

/// <summary>Test/diagnostic routes must not be reachable in a public deployment.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DeploymentSafetyTests(PostgresFixture postgres)
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Diagnostics_routes_do_not_exist_when_disabled()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString,
            overrides: new Dictionary<string, string?> { ["Diagnostics:Enabled"] = "false" });
        using var client = factory.CreateClient();
        using var signedIn = await factory.SignedInAsync(Ct);

        Assert.Equal(HttpStatusCode.NotFound, (await signedIn.Http.GetAsync("/api/system/status", Ct)).StatusCode);

        // Even with a valid service token, the test tools are gone.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/tools/skeleton/lookup-sku")
        {
            Content = JsonContent.Create(new { sku = "SKL-001" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiFactory.ToolsToken);
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(request, Ct)).StatusCode);

        // Health stays available.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live", Ct)).StatusCode);
    }

    [Fact]
    public void Production_refuses_to_start_with_diagnostics_enabled()
    {
        using var factory = new ApiFactory(postgres.ConnectionString, environment: "Production",
            overrides: new Dictionary<string, string?> { ["InternalAuth:StaticToken"] = "" });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("development-only", ex.ToString());
    }

    [Fact]
    public void Production_refuses_to_start_with_a_static_service_token()
    {
        using var factory = new ApiFactory(postgres.ConnectionString, environment: "Production",
            overrides: new Dictionary<string, string?> { ["Diagnostics:Enabled"] = "false" });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("Static service tokens are development-only", ex.ToString());
    }

    [Fact]
    public void Production_refuses_to_apply_migrations_on_startup()
    {
        using var factory = new ApiFactory(postgres.ConnectionString, environment: "Production",
            overrides: new Dictionary<string, string?> { ["Diagnostics:Enabled"] = "false", ["InternalAuth:StaticToken"] = "" });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("Automatic migrations on startup are development-only", ex.ToString());
    }

    [Fact]
    public void Production_refuses_to_seed_the_development_catalog()
    {
        using var factory = new ApiFactory(postgres.ConnectionString, environment: "Production",
            overrides: new Dictionary<string, string?>
            {
                ["Diagnostics:Enabled"] = "false",
                ["InternalAuth:StaticToken"] = "",
                ["Database:ApplyMigrationsOnStartup"] = "false",
                ["Database:SeedDevelopmentCatalog"] = "true",
            });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("development catalog seed is development-only", ex.ToString());
    }
    [Fact]
    public void Production_refuses_to_start_without_google_id_tokens_between_services_or_a_data_protection_certificate()
    {
        var safe = new Dictionary<string, string?>
        {
            ["Diagnostics:Enabled"] = "false",
            ["InternalAuth:StaticToken"] = "",
            ["Database:ApplyMigrationsOnStartup"] = "false",
        };
        using (var factory = new ApiFactory(postgres.ConnectionString, environment: "Production", overrides: safe))
            Assert.Contains("InternalAuth:Mode=google", Assert.ThrowsAny<Exception>(() => factory.CreateClient()).ToString());

        var google = new Dictionary<string, string?>(safe)
        {
            ["InternalAuth:Mode"] = "google",
            ["InternalAuth:Google:Audience"] = "https://api.example.test",
            ["InternalAuth:Google:AllowedServiceAccount"] = "ai@example.iam.gserviceaccount.com",
        };
        using (var factory = new ApiFactory(postgres.ConnectionString, environment: "Production", overrides: google))
            Assert.Contains("AiService:AuthMode=google", Assert.ThrowsAny<Exception>(() => factory.CreateClient()).ToString());

        google["AiService:AuthMode"] = "google";
        google["AiService:Audience"] = "https://ai.example.test";
        using (var factory = new ApiFactory(postgres.ConnectionString, environment: "Production", overrides: google))
            Assert.Contains("DataProtection:KeyCertificate is required", Assert.ThrowsAny<Exception>(() => factory.CreateClient()).ToString());

        google["DataProtection:KeyCertificate"] = TestCertificates.DataProtectionPfxBase64();
        google["PublicApi:SecureCookie"] = "false";
        using (var factory = new ApiFactory(postgres.ConnectionString, environment: "Production", overrides: google))
            Assert.Contains("must be Secure", Assert.ThrowsAny<Exception>(() => factory.CreateClient()).ToString());
    }
}
