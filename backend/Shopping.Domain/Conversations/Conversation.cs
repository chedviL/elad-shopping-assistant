namespace Shopping.Domain.Conversations;

/// <summary>
/// One chat conversation, owned by one owner (P0: an anonymous owner issued by the server in a signed cookie; P1: a user
/// account). The conversation context the AI needs between turns (active search, products shown) lives here, on the
/// server: the browser never sends it. One turn runs at a time: <see cref="TurnLockToken"/> is claimed by a short atomic
/// update before the AI call and released when the turn is saved (no transaction is held during the AI call).
/// </summary>
public sealed class Conversation
{
    public const int OwnerMaxLength = 64;

    public Guid Id { get; private set; }
    public string OwnerId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Server-side context for the next turn (JSON, never returned to the browser).</summary>
    public string? StateJson { get; private set; }

    /// <summary>Optimistic concurrency token: bumped on every saved turn.</summary>
    public int Version { get; private set; }

    public int MessageCount { get; private set; }
    public Guid? TurnLockToken { get; private set; }
    public DateTimeOffset? TurnLockedUntil { get; private set; }
    public string? TurnClientMessageId { get; private set; }

    private Conversation() { } // EF Core

    public Conversation(Guid id, string ownerId, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(ownerId) || ownerId.Length > OwnerMaxLength)
            throw new ArgumentException("Owner id is required.", nameof(ownerId));
        Id = id;
        OwnerId = ownerId;
        CreatedAt = now;
        UpdatedAt = now;
    }

    /// <summary>Records a completed turn (two messages) and the context for the next one; releases the turn.</summary>
    public void CompleteTurn(string? stateJson, DateTimeOffset now)
    {
        StateJson = stateJson;
        MessageCount += 2;
        Version++;
        UpdatedAt = now;
        TurnLockToken = null;
        TurnLockedUntil = null;
        TurnClientMessageId = null;
    }
}
