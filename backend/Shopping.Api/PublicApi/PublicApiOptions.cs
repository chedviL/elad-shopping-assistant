namespace Shopping.Api.PublicApi;

public sealed class PublicApiOptions
{
    public const string SectionName = "PublicApi";

    /// <summary>Secure cookies (HTTPS only, __Host- names). Off only for local http development; required elsewhere.</summary>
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
    /// <summary>
    /// AI messages per client IP per minute. Per IP, not per account: the demo accounts are shared, and switching
    /// accounts or sessions must not buy a new allowance.
    /// </summary>
    public int MessagesPerMinute { get; set; } = 10;

    /// <summary>New conversations per client IP per minute.</summary>
    public int ConversationsPerMinute { get; set; } = 10;

    /// <summary>All /api requests per client IP per minute.</summary>
    public int RequestsPerMinutePerIp { get; set; } = 120;

    /// <summary>Sign-in attempts per client IP per minute (with Identity's short account lockout: brute force guard).</summary>
    public int LoginsPerMinute { get; set; } = 10;
}
