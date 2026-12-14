using Microsoft.EntityFrameworkCore;
using Shopping.Infrastructure.Persistence;

namespace Shopping.Infrastructure.Identity;

/// <summary>
/// Server-side session records in PostgreSQL (shared by every API instance). A session is valid only while its row
/// exists and has not expired; sign-out deletes the row, so the cookie that carried it is refused from then on.
/// </summary>
public sealed class AuthSessionStore(ShoppingDbContext db, TimeProvider clock)
{
    /// <summary>Starts a new session (a new id on every sign-in) and sweeps sessions that already expired.</summary>
    public async Task<AuthSession> StartAsync(Guid userId, TimeSpan lifetime, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.AuthSessions.Where(s => s.ExpiresAt < now).ExecuteDeleteAsync(ct);
        var session = new AuthSession(userId, now, lifetime);
        db.AuthSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return session;
    }

    /// <summary>True while the session exists, belongs to this user and has not expired (one primary-key lookup).</summary>
    public Task<bool> IsActiveAsync(Guid sessionId, Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.AuthSessions.AsNoTracking().AnyAsync(s => s.Id == sessionId && s.UserId == userId && s.ExpiresAt > now, ct);
    }

    public async Task RevokeAsync(Guid sessionId, CancellationToken ct) =>
        await db.AuthSessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync(ct);
}
