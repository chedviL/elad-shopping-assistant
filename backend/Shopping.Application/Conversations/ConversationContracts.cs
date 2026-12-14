namespace Shopping.Application.Conversations;

// Public contract of the chat API (Angular). Typed blocks only: plain text + product cards from server data.
// Never included: the internal trace, request-local refs (c1, d1), prompts, tool arguments, model drafts or audit output.

public sealed record SendMessageRequest(string? ClientMessageId, string? Text);

/// <summary>One SKU, as checked on live data in this turn. Prices are decimal strings ("279.90"), currency ILS.</summary>
public sealed record ProductCardDto(
    string ProductId,
    string? ProductSlug,
    string NameHe,
    string? Category,
    string? VariantId,
    string? Sku,
    string? ColorName,
    string? SizeLabel,
    string? EffectivePrice,
    string? RegularPrice,
    bool OnSale,
    string? MatchClass,
    ProductImageDto? Image = null);

/// <summary>
/// The SKU's color image (or a general image of the product; never another color's). Url null = show a placeholder.
/// Signed URLs expire (minutes): to refresh, read the conversation again.
/// </summary>
public sealed record ProductImageDto(string? Url, string AltText);

/// <summary>
/// One piece of an assistant answer, in display order. kind text: a paragraph of <c>text</c> (plain text, never HTML);
/// kind product: the card in <c>products</c> with this productId + variantId. Guarantees: the text blocks joined with a
/// blank line ("\n\n") are exactly the message text, and every card appears exactly once, in the order of <c>products</c>.
/// </summary>
public sealed record AnswerBlockDto(string Kind, string? Text, string? ProductId, string? VariantId);

/// <summary>
/// kind: answer | respond | clarify | unsupported | fallback | technical_error.
/// verification: verified | repaired | not_required | fallback | not_verified (how the text was checked before it was shown).
/// listUpdate (assistant only): replace = these products became the conversation's active list (the list the customer
/// refers to with "the second one", in this order); keep = the active list did not change (details of one product, a
/// thank-you, a clarification, no matches, a technical error). The server's own decision, never inferred from the text.
/// blocks (assistant only, may be null): the answer as paragraphs interleaved with its cards (opening, card, short
/// explanation, next card). Null = show the text, then the cards (older messages, fallbacks, replies without cards).
/// </summary>
public sealed record MessageDto(
    Guid Id,
    string Role,
    string Text,
    DateTimeOffset CreatedAt,
    string? ClientMessageId,
    string? Kind,
    string? Verification,
    string? ResultStatus,
    IReadOnlyList<ProductCardDto> Products,
    string? ListUpdate = null,
    IReadOnlyList<AnswerBlockDto>? Blocks = null);

/// <summary>
/// activeListMessageId: the assistant message whose products are the active list now; null = none yet.
/// title: from the first user message (plain text, never HTML); null until the first turn is saved.
/// </summary>
public sealed record ConversationDto(
    Guid Id, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, IReadOnlyList<MessageDto> Messages, Guid? ActiveListMessageId = null,
    string? Title = null);

/// <summary>One row of the history list (no messages). title null = a conversation without a saved turn yet.</summary>
public sealed record ConversationSummaryDto(Guid Id, string? Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int MessageCount);

/// <summary>nextCursor: pass it as ?cursor= for the next (older) page; null = this was the last page.</summary>
public sealed record ConversationListDto(IReadOnlyList<ConversationSummaryDto> Items, string? NextCursor);

public sealed record DeleteAllConversationsDto(int Deleted);

/// <summary>Opaque history cursor: base64url of "updatedAtUnixMicroseconds:id". Never trusted for ownership.</summary>
public static class ConversationCursorCodec
{
    public static string Encode(ConversationCursor cursor)
    {
        var micros = (cursor.UpdatedAt.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) / 10;
        var raw = System.Text.Encoding.ASCII.GetBytes($"{micros}:{cursor.Id:N}");
        return Convert.ToBase64String(raw).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static ConversationCursor? Decode(string value)
    {
        if (value.Length is 0 or > 100) return null;
        try
        {
            var padded = value.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - padded.Length % 4) % 4);
            var text = System.Text.Encoding.ASCII.GetString(Convert.FromBase64String(padded));
            var parts = text.Split(':');
            if (parts.Length != 2 || !long.TryParse(parts[0], out var micros) || micros < 0
                || !Guid.TryParseExact(parts[1], "N", out var id))
                return null;
            return new ConversationCursor(DateTimeOffset.UnixEpoch.AddTicks(micros * 10), id);
        }
        catch (FormatException)
        {
            return null;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}

public sealed record TurnDto(Guid ConversationId, MessageDto UserMessage, MessageDto AssistantMessage, Guid? ActiveListMessageId = null);
