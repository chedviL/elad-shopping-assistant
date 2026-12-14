namespace Shopping.Infrastructure.Identity;

/// <summary>
/// One signed-in browser session. The authentication cookie carries its id (claim <c>forma_sid</c>); every request
/// checks that the row still exists and has not expired, so signing out (row deleted) revokes that cookie on every
/// instance at once, while other sessions of the same account stay signed in.
/// </summary>
public sealed class AuthSession
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Absolute end of the session, whatever the cookie's sliding expiry says.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    private AuthSession() { } // EF Core

    public AuthSession(Guid userId, DateTimeOffset now, TimeSpan lifetime)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        CreatedAt = now;
        ExpiresAt = now + lifetime;
    }
}
