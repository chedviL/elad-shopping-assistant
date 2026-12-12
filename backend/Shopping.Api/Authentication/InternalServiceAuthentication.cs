using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace Shopping.Api.Authentication;

/// <summary>
/// Authentication for /internal/* routes (Python → .NET callbacks).
///
/// Two modes (InternalAuth:Mode):
/// - "static" — LOCAL DEVELOPMENT ONLY: a static bearer token shared through .env. Fails closed: if no token is
///   configured, every internal request is rejected. Startup refuses it outside Development (StartupGuards).
/// - "google" — GCP: a Google-signed ID token (signature from Google's keys, issuer, audience = this service's URL,
///   expiry) whose verified email is the AI service's service account (architecture §15.3).
/// </summary>
public static class InternalServiceAuthentication
{
    public const string Scheme = "InternalService";
    public const string Policy = "InternalService";
    public const string ServiceClaim = "service_name";
    public const string AiServiceName = "ai-service";
    public const string ConfigSection = "InternalAuth";

    public const string GoogleMode = "google";

    public static IServiceCollection AddInternalServiceAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var mode = configuration[$"{ConfigSection}:Mode"] ?? "static";
        if (mode == GoogleMode)
        {
            var audience = configuration[$"{ConfigSection}:Google:Audience"];
            var caller = configuration[$"{ConfigSection}:Google:AllowedServiceAccount"];
            if (string.IsNullOrWhiteSpace(audience) || string.IsNullOrWhiteSpace(caller))
                throw new InvalidOperationException("InternalAuth:Google:Audience and AllowedServiceAccount are required in google mode.");
            services.AddAuthentication().AddJwtBearer(Scheme, o =>
            {
                o.Authority = "https://accounts.google.com"; // signing keys from Google's discovery document
                o.MapInboundClaims = false;
                o.TokenValidationParameters.ValidIssuers = ["https://accounts.google.com", "accounts.google.com"];
                o.TokenValidationParameters.ValidAudience = audience;
                o.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        var principal = context.Principal!;
                        var email = principal.FindFirst("email")?.Value;
                        var verified = principal.FindFirst("email_verified")?.Value;
                        if (!string.Equals(email, caller, StringComparison.OrdinalIgnoreCase) || verified != "true")
                        {
                            context.Fail("The caller is not the AI service account.");
                            return Task.CompletedTask;
                        }
                        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(ServiceClaim, AiServiceName));
                        return Task.CompletedTask;
                    },
                };
            });
        }
        else if (mode == "static")
        {
            services.AddAuthentication()
                .AddScheme<StaticServiceTokenOptions, StaticServiceTokenHandler>(Scheme, _ => { });
            services.AddOptions<StaticServiceTokenOptions>(Scheme).BindConfiguration(ConfigSection);
        }
        else
        {
            throw new InvalidOperationException($"Unknown InternalAuth:Mode '{mode}' (static | google).");
        }

        services.AddAuthorizationBuilder().AddPolicy(Policy, policy => policy
            .AddAuthenticationSchemes(Scheme)
            .RequireAuthenticatedUser()
            .RequireClaim(ServiceClaim, AiServiceName));

        return services;
    }
}

public sealed class StaticServiceTokenOptions : AuthenticationSchemeOptions
{
    /// <summary>Token Python must present (TOOLS_SERVICE_TOKEN in .env).</summary>
    public string StaticToken { get; set; } = string.Empty;
}

internal sealed class StaticServiceTokenHandler(
    IOptionsMonitor<StaticServiceTokenOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<StaticServiceTokenOptions>(options, logger, encoder)
{
    private const string BearerPrefix = "Bearer ";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (string.IsNullOrEmpty(Options.StaticToken))
            return Task.FromResult(AuthenticateResult.Fail("Internal service authentication is not configured."));

        string? header = Request.Headers.Authorization;
        if (header is null || !header.StartsWith(BearerPrefix, StringComparison.Ordinal))
            return Task.FromResult(AuthenticateResult.NoResult());

        var presented = Encoding.UTF8.GetBytes(header[BearerPrefix.Length..].Trim());
        var expected = Encoding.UTF8.GetBytes(Options.StaticToken);

        // Constant-time comparison: response timing must not reveal how much of the token matched.
        if (!CryptographicOperations.FixedTimeEquals(presented, expected))
            return Task.FromResult(AuthenticateResult.Fail("Invalid service token."));

        var identity = new ClaimsIdentity(
            [new Claim(InternalServiceAuthentication.ServiceClaim, InternalServiceAuthentication.AiServiceName)],
            Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
