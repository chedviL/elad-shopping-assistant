namespace Shopping.Api.PublicApi;

public sealed class PublicApiOptions
{
    public const string SectionName = "PublicApi";

    /// <summary>
    /// Base64 HMAC key (≥ 32 bytes) that signs the anonymous owner cookie. Secret: from Secret Manager in GCP.
    /// Empty in Development = a random key per process (owners do not survive a restart). Required elsewhere (StartupGuards).
    /// </summary>
    public string OwnerCookieKey { get; set; } = string.Empty;

    /// <summary>Secure cookie (HTTPS only). Off only for local http development.</summary>
    public bool SecureCookie { get; set; } = true;

    /// <summary>Behind Cloud Run / a load balancer: take the client IP from X-Forwarded-For (rightmost hop only).</summary>
    public bool TrustForwardedHeaders { get; set; }

    public RateLimitOptions RateLimits { get; set; } = new();
}

/// <summary>
/// Per-instance limits (ASP.NET Core rate limiter). With several instances the effective limit is per instance:
/// a guard against abuse and runaway cost, not a global quota (provider quotas and budget alerts remain the backstop).
/// </summary>
public sealed class RateLimitOptions
{
    /// <summary>AI messages per owner (or per IP without an owner) per minute.</summary>
    public int MessagesPerMinute { get; set; } = 10;

    /// <summary>New conversations per client IP per minute.</summary>
    public int ConversationsPerMinute { get; set; } = 10;

    /// <summary>All /api requests per client IP per minute (also bounds owners created by dropping the cookie).</summary>
    public int RequestsPerMinutePerIp { get; set; } = 120;
}
