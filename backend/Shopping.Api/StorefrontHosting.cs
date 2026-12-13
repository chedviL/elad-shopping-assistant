using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Shopping.Api.Middleware;

namespace Shopping.Api;

/// <summary>
/// Serves the Angular storefront from wwwroot when the image contains it (master document §15.2: one container for .NET and
/// Angular). The SPA fallback never hides an API error: an unknown path under /api, /internal or /health is a JSON 404.
/// Every response carries baseline security headers; the HTML page also carries a strict Content-Security-Policy.
/// </summary>
internal static class StorefrontHosting
{
    /// <summary>Scripts only from this origin; images also from Cloud Storage (signed URLs); no framing; no plugins.</summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https://storage.googleapis.com; "
        + "font-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    private static readonly string[] ApiPrefixes = ["/api", "/internal", "/health"];

    public static void UseSecurityHeaders(this WebApplication app) =>
        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers.XFrameOptions = "DENY";
                if (context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
                    headers.ContentSecurityPolicy = ContentSecurityPolicy;
                return Task.CompletedTask;
            });
            await next();
        });

    /// <summary>True when the build put the storefront in wwwroot (the container image); local API-only runs skip it.</summary>
    public static bool HasStorefront(this WebApplication app) =>
        app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists;

    public static void UseStorefrontFiles(this WebApplication app)
    {
        if (!app.HasStorefront()) return;
        app.UseStaticFiles(new StaticFileOptions
        {
            ContentTypeProvider = new FileExtensionContentTypeProvider { Mappings = { [".webmanifest"] = "application/manifest+json" } },
            OnPrepareResponse = ctx =>
                ctx.Context.Response.Headers.CacheControl = IsHashed(ctx.File.Name)
                    ? "public, max-age=31536000, immutable"
                    : "no-cache",
        });
    }

    public static void MapStorefrontFallback(this WebApplication app)
    {
        foreach (var prefix in ApiPrefixes)
            app.MapFallback(prefix + "/{**rest}", (HttpContext context) => NotFound(context));
        if (!app.HasStorefront()) return;
        app.MapFallback("{**path:nonfile}", async context =>
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.CacheControl = "no-cache";
            await context.Response.SendFileAsync(app.Environment.WebRootFileProvider.GetFileInfo("index.html"));
        });
    }

    private static IResult NotFound(HttpContext context) => Results.Problem(
        statusCode: StatusCodes.Status404NotFound, title: "Not found.",
        extensions: new Dictionary<string, object?> { ["code"] = "not_found", ["correlationId"] = CorrelationIdMiddleware.Get(context) });

    /// <summary>Angular's output names carry a content hash (main-ABCD1234.js); index.html and favicon do not.</summary>
    private static bool IsHashed(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, @"-[A-Z0-9]{8}\.(js|css|woff2?)$");
}
