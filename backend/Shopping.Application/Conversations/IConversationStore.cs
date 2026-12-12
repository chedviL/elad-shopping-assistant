using Shopping.Domain.Conversations;

namespace Shopping.Application.Conversations;

/// <summary>Persistence of conversations. Every read and write is scoped to the owner: another owner's id behaves as missing.</summary>
public interface IConversationStore
{
    Task AddAsync(Conversation conversation, CancellationToken ct);

    Task<Conversation?> FindAsync(Guid id, string ownerId, CancellationToken ct);

    Task<IReadOnlyList<ConversationMessage>> MessagesAsync(Guid conversationId, CancellationToken ct);

    /// <summary>The stored turn of a client message id (user message + the assistant reply after it), or null.</summary>
    Task<(ConversationMessage User, ConversationMessage Assistant)?> FindTurnAsync(Guid conversationId, string clientMessageId, CancellationToken ct);

    /// <summary>
    /// Atomically claims the single running turn of the conversation (one short UPDATE; no transaction stays open).
    /// False when another turn holds an unexpired claim.
    /// </summary>
    Task<bool> TryClaimTurnAsync(Guid id, string ownerId, Guid token, string clientMessageId, DateTimeOffset now, DateTimeOffset until, CancellationToken ct);

    Task ReleaseTurnAsync(Guid id, Guid token, CancellationToken ct);

    /// <summary>
    /// Saves the two messages and the new context in one short transaction, only if the claim is still ours and the
    /// version is unchanged. False = the claim expired or the conversation was deleted meanwhile (nothing is written).
    /// </summary>
    Task<bool> SaveTurnAsync(Guid id, Guid token, int expectedVersion, ConversationMessage user, ConversationMessage assistant,
        string? stateJson, DateTimeOffset now, CancellationToken ct);
}
