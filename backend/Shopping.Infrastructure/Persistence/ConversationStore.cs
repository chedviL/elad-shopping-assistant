using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shopping.Application.Common;
using Shopping.Application.Conversations;
using Shopping.Domain.Conversations;

namespace Shopping.Infrastructure.Persistence;

internal sealed class ConversationStore(ShoppingDbContext db) : IConversationStore
{
    public async Task AddAsync(Conversation conversation, CancellationToken ct)
    {
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(ct);
    }

    public Task<Conversation?> FindAsync(Guid id, string ownerId, CancellationToken ct) =>
        db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id && c.OwnerId == ownerId, ct);

    public async Task<IReadOnlyList<ConversationMessage>> MessagesAsync(Guid conversationId, CancellationToken ct) =>
        await db.ConversationMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.SequenceNumber)
            .ToListAsync(ct);

    public async Task<(ConversationMessage User, ConversationMessage Assistant)?> FindTurnAsync(
        Guid conversationId, string clientMessageId, CancellationToken ct)
    {
        var user = await db.ConversationMessages.AsNoTracking()
            .SingleOrDefaultAsync(m => m.ConversationId == conversationId && m.ClientMessageId == clientMessageId, ct);
        if (user is null) return null;
        var assistant = await db.ConversationMessages.AsNoTracking()
            .SingleAsync(m => m.ConversationId == conversationId && m.SequenceNumber == user.SequenceNumber + 1, ct);
        return (user, assistant);
    }

    public async Task<bool> TryClaimTurnAsync(
        Guid id, string ownerId, Guid token, string clientMessageId, DateTimeOffset now, DateTimeOffset until, CancellationToken ct)
    {
        // One atomic UPDATE: PostgreSQL row locking decides between concurrent sends; no transaction stays open afterwards.
        var claimed = await db.Conversations
            .Where(c => c.Id == id && c.OwnerId == ownerId && (c.TurnLockToken == null || c.TurnLockedUntil < now))
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.TurnLockToken, token)
                .SetProperty(c => c.TurnLockedUntil, until)
                .SetProperty(c => c.TurnClientMessageId, clientMessageId), ct);
        return claimed == 1;
    }

    public Task ReleaseTurnAsync(Guid id, Guid token, CancellationToken ct) =>
        db.Conversations
            .Where(c => c.Id == id && c.TurnLockToken == token)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.TurnLockToken, (Guid?)null)
                .SetProperty(c => c.TurnLockedUntil, (DateTimeOffset?)null)
                .SetProperty(c => c.TurnClientMessageId, (string?)null), ct);

    public async Task<bool> SaveTurnAsync(Guid id, Guid token, int expectedVersion, ConversationMessage user,
        ConversationMessage assistant, string? stateJson, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var conversation = await db.Conversations
            .FromSql($"SELECT * FROM conversations WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
        // Deleted meanwhile, or our claim expired and another turn took over: nothing is written (never resurrected).
        if (conversation is null || conversation.TurnLockToken != token || conversation.Version != expectedVersion)
            return false;

        conversation.CompleteTurn(stateJson, now);
        db.ConversationMessages.AddRange(user, assistant);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException("duplicate_message", "This message was already saved.", ex);
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
        await transaction.CommitAsync(ct);
        return true;
    }
}
