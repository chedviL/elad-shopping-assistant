using Shopping.Domain.Conversations;

namespace Shopping.Application.Conversations;

/// <summary>
/// Persistence of conversations. Every read and write of a conversation is scoped to its owning user: another user's id
/// behaves exactly like a missing one. Messages are only read after the conversation itself was found for that user.
/// </summary>
public interface IConversationStore
{
    Task AddAsync(Conversation conversation, CancellationToken ct);

    Task<Conversation?> FindAsync(Guid id, Guid userId, CancellationToken ct);

    /// <summary>
    /// One page of the user's conversations, most recently updated first (keyset: strictly after <paramref name="after"/>).
    /// Reads only the conversation rows, never their messages.
    /// </summary>
    Task<IReadOnlyList<Conversation>> ListAsync(Guid userId, ConversationCursor? after, int take, CancellationToken ct);

    /// <summary>Deletes one conversation of the user (its messages cascade). False = no such conversation for this user.</summary>
    Task<bool> DeleteAsync(Guid id, Guid userId, CancellationToken ct);

    /// <summary>Deletes every conversation of the user and nothing else. Returns how many were deleted.</summary>
    Task<int> DeleteAllAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<ConversationMessage>> MessagesAsync(Guid conversationId, CancellationToken ct);

    /// <summary>The stored turn of a client message id (user message + the assistant reply after it), or null.</summary>
    Task<(ConversationMessage User, ConversationMessage Assistant)?> FindTurnAsync(Guid conversationId, string clientMessageId, CancellationToken ct);

    /// <summary>
    /// Atomically claims the single running turn of the conversation (one short UPDATE; no transaction stays open).
    /// False when another turn holds an unexpired claim.
    /// </summary>
    Task<bool> TryClaimTurnAsync(Guid id, Guid userId, Guid token, string clientMessageId, DateTimeOffset now, DateTimeOffset until, CancellationToken ct);

    Task ReleaseTurnAsync(Guid id, Guid token, CancellationToken ct);

    /// <summary>
    /// Saves the two messages and the new context in one short transaction, only if the claim is still ours and the
    /// version is unchanged. False = the claim expired or the conversation was deleted meanwhile (nothing is written).
    /// </summary>
    Task<bool> SaveTurnAsync(Guid id, Guid token, int expectedVersion, ConversationMessage user, ConversationMessage assistant,
        string? stateJson, DateTimeOffset now, CancellationToken ct);
}

/// <summary>Keyset position in the history list (updated_at desc, id desc).</summary>
public sealed record ConversationCursor(DateTimeOffset UpdatedAt, Guid Id);
