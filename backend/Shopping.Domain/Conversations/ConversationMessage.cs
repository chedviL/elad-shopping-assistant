namespace Shopping.Domain.Conversations;

/// <summary>
/// One message of a conversation. A user message carries the client's idempotency id (a retry with the same id returns
/// the stored turn instead of running it twice); an assistant message carries the public response snapshot
/// (text, verification, product cards) exactly as it was shown — never the internal trace.
/// </summary>
public sealed class ConversationMessage
{
    public const int TextMaxLength = 4000;
    public const int ClientMessageIdMaxLength = 64;
    public const string UserRole = "user";
    public const string AssistantRole = "assistant";

    public Guid Id { get; private set; }
    public Guid ConversationId { get; private set; }
    public int SequenceNumber { get; private set; }
    public string Role { get; private set; } = string.Empty;
    public string Text { get; private set; } = string.Empty;
    public string? ClientMessageId { get; private set; }
    public string? ResponseJson { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private ConversationMessage() { } // EF Core

    private ConversationMessage(Guid conversationId, int sequence, string role, string text, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        ConversationId = conversationId;
        SequenceNumber = sequence;
        Role = role;
        Text = text.Length > TextMaxLength ? text[..TextMaxLength] : text;
        CreatedAt = now;
    }

    public static ConversationMessage FromUser(Guid conversationId, int sequence, string text, string clientMessageId, DateTimeOffset now) =>
        new(conversationId, sequence, UserRole, text, now) { ClientMessageId = clientMessageId };

    public static ConversationMessage FromAssistant(Guid conversationId, int sequence, string text, string responseJson, DateTimeOffset now) =>
        new(conversationId, sequence, AssistantRole, text, now) { ResponseJson = responseJson };
}
