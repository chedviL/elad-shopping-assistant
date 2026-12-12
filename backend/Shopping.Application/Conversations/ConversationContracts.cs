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
/// kind: answer | respond | clarify | unsupported | fallback | technical_error.
/// verification: verified | repaired | not_required | fallback | not_verified (how the text was checked before it was shown).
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
    IReadOnlyList<ProductCardDto> Products);

public sealed record ConversationDto(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, IReadOnlyList<MessageDto> Messages);

public sealed record TurnDto(Guid ConversationId, MessageDto UserMessage, MessageDto AssistantMessage);
