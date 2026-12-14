using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Shopping.Api.Middleware;

namespace Shopping.Api.PublicApi;

public static class PublicRateLimiting
{
    public const string Messages = "chat-messages";
    public const string Conversations = "conversations";
    public const string Login = "auth-login";

    public static IServiceCollection AddPublicRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            // Every /api request, per client IP. Internal service routes and health checks are not limited here.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                !context.Request.Path.StartsWithSegments("/api")
                    ? RateLimitPartition.GetNoLimiter("none")
                    : Window("ip:" + ClientIp(context), Limits(context).RequestsPerMinutePerIp));

            // AI turns are the expensive part: per client IP (accounts are shared and can be switched; the IP cannot).
            options.AddPolicy(Messages, context => Window("ip:" + ClientIp(context), Limits(context).MessagesPerMinute));
            options.AddPolicy(Login, context => Window("ip:" + ClientIp(context), Limits(context).LoginsPerMinute));
            options.AddPolicy(Conversations, context =>
                Window("ip:" + ClientIp(context), Limits(context).ConversationsPerMinute));

            options.OnRejected = async (rejected, ct) =>
            {
                var context = rejected.HttpContext;
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    context.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests. Please wait a moment and try again.",
                        Extensions = { ["code"] = "rate_limited", ["correlationId"] = CorrelationIdMiddleware.Get(context) },
                    },
                });
            };
        });
        return services;
    }

    private static RateLimitPartition<string> Window(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });

    private static RateLimitOptions Limits(HttpContext context) =>
        context.RequestServices.GetRequiredService<IOptions<PublicApiOptions>>().Value.RateLimits;

    private static string ClientIp(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
