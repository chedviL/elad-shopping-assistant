using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Shopping.Api.Middleware;
using Shopping.Infrastructure.Identity;
using Shopping.Infrastructure.Persistence;

namespace Shopping.Api.Authentication;

/// <summary>
/// End-user authentication of the public API (docs/AUTHENTICATION.md): ASP.NET Core Identity accounts, an HttpOnly
/// SameSite=Strict session cookie, a server-side session record per sign-in (revocation), anti-forgery tokens in Angular's
/// XSRF convention, and a Data Protection key ring shared by every instance through PostgreSQL.
/// Separate from <see cref="InternalServiceAuthentication"/> (service-to-service, /internal only).
/// </summary>
public static class UserAuthentication
{
    public const string SessionClaim = "forma_sid";
    public const string XsrfCookie = "XSRF-TOKEN";   // readable by Angular's HttpClient (request token only)
    public const string XsrfHeader = "X-XSRF-TOKEN"; // Angular's default header name
    public const string ApplicationName = "forma-shopping";

    /// <summary>Idle timeout of the cookie (sliding): an active visitor stays signed in.</summary>
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(12);

    /// <summary>Absolute lifetime of one sign-in, enforced by the server-side session record.</summary>
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(7);

    public static string SessionCookieName(bool secure) => secure ? "__Host-forma_session" : "forma_session";

    private static bool Secure(IConfiguration configuration) => configuration.GetValue("PublicApi:SecureCookie", true);

    // Cookie settings are read when the options are first built; the Data Protection certificate at registration.
    public static IServiceCollection AddUserAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 10;
                // Proportionate lockout: public demo credentials must not let anyone lock an account for long.
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = 10;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(1);
            })
            .AddEntityFrameworkStores<ShoppingDbContext>()
            .AddSignInManager();
        // Identity v3 hashes: PBKDF2-HMAC-SHA512, 128-bit salt per password; work factor at the OWASP recommendation.
        services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);
        services.Configure<SecurityStampValidatorOptions>(o =>
        {
            o.ValidationInterval = TimeSpan.FromMinutes(30);
            // A refreshed principal keeps its session id (otherwise the session check below would sign it out).
            o.OnRefreshingPrincipal = context =>
            {
                if (context.CurrentPrincipal?.FindFirst(SessionClaim) is { } sid && context.NewPrincipal?.Identity is ClaimsIdentity identity)
                    identity.AddClaim(new Claim(SessionClaim, sid.Value));
                return Task.CompletedTask;
            };
        });

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme).Configure<IConfiguration>((o, configuration) =>
        {
            var secure = Secure(configuration);
            o.Cookie.Name = SessionCookieName(secure);
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = secure ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
            o.Cookie.Path = "/";     // host-only (no Domain): the __Host- prefix requires both
            o.ExpireTimeSpan = IdleTimeout;
            o.SlidingExpiration = true;
            // An API never redirects to a login page: 401/403 as ProblemDetails.
            o.Events.OnRedirectToLogin = context => WriteProblemAsync(context.HttpContext, StatusCodes.Status401Unauthorized,
                "Sign-in is required.", "not_authenticated");
            o.Events.OnRedirectToAccessDenied = context => WriteProblemAsync(context.HttpContext, StatusCodes.Status403Forbidden,
                "Access denied.", "forbidden");
            var validateStamp = o.Events.OnValidatePrincipal;
            o.Events.OnValidatePrincipal = async context =>
            {
                await validateStamp(context);
                if (context.Principal is not null) await ValidateSessionAsync(context);
            };
        });

        // Every /api endpoint requires a signed-in user unless it says [AllowAnonymous] (sign-in, health, the SPA shell).
        services.AddAuthorizationBuilder().SetFallbackPolicy(
            new AuthorizationPolicyBuilder(IdentityConstants.ApplicationScheme).RequireAuthenticatedUser().Build());

        services.AddAntiforgery();
        services.AddOptions<AntiforgeryOptions>().Configure<IConfiguration>((o, configuration) =>
        {
            var secure = Secure(configuration);
            o.HeaderName = XsrfHeader;
            o.Cookie.Name = secure ? "__Host-forma_af" : "forma_af";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = secure ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
            o.Cookie.Path = "/";
            o.SuppressXFrameOptionsHeader = true; // the security-headers middleware sends DENY
        });

        AddSharedDataProtection(services, configuration);
        return services;
    }

    /// <summary>
    /// One key ring for every instance, in PostgreSQL (survives restarts, scale-out and redeploys; never in the image or
    /// the container's file system). Outside Development the keys are encrypted at rest with a certificate from Secret
    /// Manager (StartupGuards). Production and development keep separate rings because they use separate databases.
    /// </summary>
    private static void AddSharedDataProtection(IServiceCollection services, IConfiguration configuration)
    {
        var builder = services.AddDataProtection()
            .SetApplicationName(ApplicationName)
            .PersistKeysToDbContext<ShoppingDbContext>();
        var value = configuration["DataProtection:KeyCertificate"];
        if (string.IsNullOrWhiteSpace(value)) return; // Development only (StartupGuards): keys stored unencrypted
        var cert = X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(value), password: null, X509KeyStorageFlags.EphemeralKeySet);
        if (!cert.HasPrivateKey) throw new InvalidOperationException("DataProtection:KeyCertificate must include its private key.");
        builder.ProtectKeysWithCertificate(cert).UnprotectKeysWithAnyCertificate(cert);
    }

    /// <summary>The cookie is valid only while its server-side session exists (sign-out anywhere revokes it everywhere).</summary>
    private static async Task ValidateSessionAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal!;
        var sessions = context.HttpContext.RequestServices.GetRequiredService<AuthSessionStore>();
        var valid = Guid.TryParse(principal.FindFirstValue(SessionClaim), out var sessionId)
            && Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            && await sessions.IsActiveAsync(sessionId, userId, context.HttpContext.RequestAborted);
        if (valid) return;
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
    }

    /// <summary>The signed-in user's id, from the server-validated cookie only (never from the request).</summary>
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new InvalidOperationException("The endpoint requires an authenticated user.");

    public static Guid? SessionId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(SessionClaim), out var id) ? id : null;

    /// <summary>
    /// Issues the anti-forgery pair for the CURRENT principal: the HttpOnly cookie token and the request token in
    /// XSRF-TOKEN, which Angular echoes in X-XSRF-TOKEN. Tokens are bound to the user, so they are renewed on sign-in/out.
    /// </summary>
    public static void IssueXsrfToken(HttpContext context)
    {
        var tokens = context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);
        var secure = Secure(context.RequestServices.GetRequiredService<IConfiguration>());
        context.Response.Cookies.Append(XsrfCookie, tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false,
            Secure = secure,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
        });
    }

    internal static Task WriteProblemAsync(HttpContext context, int status, string title, string code)
    {
        context.Response.StatusCode = status;
        return context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                Extensions = { ["code"] = code, ["correlationId"] = CorrelationIdMiddleware.Get(context) },
            },
        }).AsTask();
    }
}
