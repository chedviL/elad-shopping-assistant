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

        if (app.Configuration[$"{InternalServiceAuthentication.ConfigSection}:Mode"] != InternalServiceAuthentication.GoogleMode)
            throw new InvalidOperationException("Outside Development, internal routes must use Google-signed ID tokens (InternalAuth:Mode=google).");
        if (app.Configuration["AiService:AuthMode"] != "google" || !string.IsNullOrEmpty(app.Configuration["AiService:ServiceToken"]))
            throw new InvalidOperationException("Outside Development, calls to the AI service must use Google-signed ID tokens (AiService:AuthMode=google).");
        if (app.Configuration["Images:Credentials"] is "adc-file" or "token-file")
            throw new InvalidOperationException("Images:Credentials adc-file/token-file (a developer's own login) are development-only; Cloud Run uses metadata.");
        if (!app.Configuration.GetValue("PublicApi:SecureCookie", true))
            throw new InvalidOperationException("Outside Development, session and anti-forgery cookies must be Secure (PublicApi:SecureCookie=true).");
        if (string.IsNullOrWhiteSpace(app.Configuration["DataProtection:KeyCertificate"]))
            throw new InvalidOperationException(
                "DataProtection:KeyCertificate is required outside Development (Secret Manager): it encrypts the shared cookie keys at rest.");
    }
}
