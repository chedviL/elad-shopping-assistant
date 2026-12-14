namespace Shopping.Domain.Conversations;

/// <summary>
/// One chat conversation, owned by one signed-in user (<see cref="UserId"/>). The conversation context the AI needs
/// between turns (active search, products shown) lives here, on the server: the browser never sends it. One turn runs at
/// a time: <see cref="TurnLockToken"/> is claimed by a short atomic update before the AI call and released when the turn
/// is saved (no transaction is held during the AI call).
/// <para>
/// Legacy: conversations created before sign-in existed (Phase 5, anonymous signed-cookie owners) keep their old
/// <see cref="LegacyOwnerId"/> and have no user. Nothing can reach them any more: every read and write is scoped to a
/// user id (docs/AUTHENTICATION.md, "Legacy conversations").
/// </para>
/// </summary>
public sealed class Conversation
{
    public const int OwnerMaxLength = 64;
    public const int TitleMaxLength = 80;

    public Guid Id { get; private set; }

    /// <summary>The owning user. Null only for legacy anonymous conversations (unreachable).</summary>
    public Guid? UserId { get; private set; }

    /// <summary>Phase 5 anonymous owner ("anon:..."). Kept only on legacy rows; never set on new conversations.</summary>
    public string? LegacyOwnerId { get; private set; }

    /// <summary>Short title for the history list, taken from the first user message (no AI). Null until the first turn.</summary>
    public string? Title { get; private set; }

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

    public Conversation(Guid id, Guid userId, DateTimeOffset now)
    {
        if (userId == Guid.Empty) throw new ArgumentException("User id is required.", nameof(userId));
        Id = id;
        UserId = userId;
        CreatedAt = now;
        UpdatedAt = now;
    }

    /// <summary>Records a completed turn (two messages) and the context for the next one; releases the turn.</summary>
    public void CompleteTurn(string userText, string? stateJson, DateTimeOffset now)
    {
        Title ??= TitleFrom(userText);
        StateJson = stateJson;
        MessageCount += 2;
        Version++;
        UpdatedAt = now;
        TurnLockToken = null;
        TurnLockedUntil = null;
        TurnClientMessageId = null;
    }

    /// <summary>
    /// A deterministic title: the first user message on one line (whitespace collapsed), cut at a word boundary to at most
    /// <see cref="TitleMaxLength"/> characters with an ellipsis. Null for an empty message.
    /// </summary>
    public static string? TitleFrom(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length == 0) return null;
        if (line.Length <= TitleMaxLength) return line;
        var cut = line[..(TitleMaxLength - 1)];
        var space = cut.LastIndexOf(' ');
        if (space >= TitleMaxLength / 2) cut = cut[..space];
        return cut.TrimEnd() + "…";
    }
}
