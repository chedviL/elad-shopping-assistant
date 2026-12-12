using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Shopping.Api.PublicApi;

/// <summary>
/// P0 identity of the public chat: an anonymous owner issued by the server, in an HttpOnly, SameSite=Strict cookie signed
/// with HMAC-SHA256. It isolates conversations between browsers (another owner's conversation id answers 404). It is not
/// an account: P1 replaces it with real user accounts (architecture §6), keeping the same owner checks.
/// SameSite=Strict + JSON-only endpoints are the CSRF defence: a cross-site form cannot send the cookie or a JSON body.
/// </summary>
public sealed class OwnerCookie
{
    public const string Name = "elad_owner";
    private const string Prefix = "anon:";
    private readonly byte[] _key;
    private readonly bool _secure;

    public OwnerCookie(IOptions<PublicApiOptions> options, IHostEnvironment environment, ILogger<OwnerCookie> logger)
    {
        var configured = options.Value.OwnerCookieKey;
        if (!string.IsNullOrEmpty(configured))
        {
            _key = Convert.FromBase64String(configured);
            if (_key.Length < 32) throw new InvalidOperationException("PublicApi:OwnerCookieKey must be at least 32 bytes.");
        }
        else if (environment.IsDevelopment())
        {
            _key = RandomNumberGenerator.GetBytes(32);
            logger.LogWarning("PublicApi:OwnerCookieKey is not set: using a random key for this process (Development only).");
        }
        else
        {
            throw new InvalidOperationException("PublicApi:OwnerCookieKey is required outside Development.");
        }
        _secure = options.Value.SecureCookie;
    }

    /// <summary>The verified owner id, or null (no cookie, or a cookie this server did not sign).</summary>
    public string? Read(HttpContext context)
    {
        if (!context.Request.Cookies.TryGetValue(Name, out var value) || value is null) return null;
        var dot = value.IndexOf('.');
        if (dot <= 0 || dot == value.Length - 1) return null;
        var id = value[..dot];
        byte[] presented;
        try
        {
            presented = WebEncoders.Base64UrlDecode(value[(dot + 1)..]);
        }
        catch (FormatException)
        {
            return null;
        }
        return CryptographicOperations.FixedTimeEquals(presented, Sign(id)) ? Prefix + id : null;
    }

    /// <summary>The caller's owner id; issues a new owner cookie when there is no valid one.</summary>
    public string Ensure(HttpContext context)
    {
        var existing = Read(context);
        if (existing is not null) return existing;
        var id = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(16));
        context.Response.Cookies.Append(Name, $"{id}.{WebEncoders.Base64UrlEncode(Sign(id))}", new CookieOptions
        {
            HttpOnly = true,
            Secure = _secure,
            SameSite = SameSiteMode.Strict,
            Path = "/api",
            MaxAge = TimeSpan.FromDays(30),
            IsEssential = true,
        });
        return Prefix + id;
    }

    private byte[] Sign(string id) => HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes("owner:v1:" + id));
}
