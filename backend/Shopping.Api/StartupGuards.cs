using Microsoft.Extensions.Options;
using Shopping.Api.Authentication;
using Shopping.Api.Diagnostics;

namespace Shopping.Api;

/// <summary>
/// Refuses to start with development-only settings outside Development, so a misconfigured
/// public deployment fails loudly instead of exposing test routes or static-token auth.
/// </summary>
internal static class StartupGuards
{
    public static void Validate(WebApplication app)
    {
        if (app.Environment.IsDevelopment()) return;

        if (app.Services.GetRequiredService<IOptions<DiagnosticsOptions>>().Value.Enabled)
            throw new InvalidOperationException("Diagnostics endpoints are development-only and cannot be enabled here.");

        var staticToken = app.Configuration[$"{InternalServiceAuthentication.ConfigSection}:StaticToken"];
        if (!string.IsNullOrEmpty(staticToken))
            throw new InvalidOperationException(
                "Static service tokens are development-only. Cloud deployments must use Google-signed ID tokens.");

        // Schema changes and demo data are never applied implicitly by a public instance:
        // production migrations run as a separate, explicit step.
        if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
            throw new InvalidOperationException("Automatic migrations on startup are development-only.");
        if (app.Configuration.GetValue<bool>("Database:SeedDevelopmentCatalog"))
            throw new InvalidOperationException("The development catalog seed is development-only.");
    }
}
