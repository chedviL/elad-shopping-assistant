using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Shopping.Api.Middleware;

/// <summary>
/// One correlation id per request, propagated .NET → Python → .NET tool callbacks and back,
/// so a single request can be followed across all logs. An incoming id is accepted only if it is
/// short and simple (it ends up in logs and headers); otherwise a new one is generated.
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";
    private const string ItemKey = "CorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        string? incoming = context.Request.Headers[HeaderName];
        var correlationId = incoming is not null && SafeId().IsMatch(incoming) ? incoming : Guid.NewGuid().ToString("N");

        context.Items[ItemKey] = correlationId;
        // Set just before headers are sent: the exception handler clears headers when it rewrites
        // an error response, and error responses are exactly where the id matters most.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        // Message-template scope: renders as "CorrelationId:<id>" in text logs and stays a structured
        // field in JSON logs. (A Dictionary scope prints its type name in the text console.)
        using (logger.BeginScope("CorrelationId:{CorrelationId}", correlationId))
        {
            var started = Stopwatch.GetTimestamp();
            try
            {
                await next(context);
            }
            finally
            {
                // One summary line per request: no bodies, query strings or headers (no private content or secrets).
                logger.LogInformation(
                    "HTTP {Method} {Path} -> {StatusCode} in {ElapsedMs:0.0} ms",
                    context.Request.Method,
                    context.Request.Path.Value,
                    context.Response.StatusCode,
                    Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
        }
    }

    public static string Get(HttpContext context) =>
        context.Items.TryGetValue(ItemKey, out var value) && value is string id ? id : Guid.NewGuid().ToString("N");

    [GeneratedRegex("^[A-Za-z0-9-]{1,64}$")]
    private static partial Regex SafeId();
}
