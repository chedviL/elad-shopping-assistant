using System.Text.Json;

namespace Shopping.Application.Conversations;

// .NET → Python `POST /internal/ai/chat` (ai-service/app/chat/schemas.py). .NET owns the conversation and sends the trusted
// context it keeps on the server; Python is stateless between turns. Property names serialize as camelCase.

public sealed record AiRecentMessage(string Role, string Text, string? MessageId);

public sealed record AiDisplayedProduct(
    int Position, string Ref, string ProductId, string? VariantId, string NameHe, string? ColorCode, string? EffectivePrice, string? MessageId);

public sealed record AiChatRequest(
    string RequestId,
    string OriginalMessageId,
    string Message,
    IReadOnlyList<AiRecentMessage> RecentMessages,
    JsonElement? ActiveSearch,
    IReadOnlyList<AiDisplayedProduct> DisplayedProducts);

/// <summary>A product card built by code from live data (never from the model's text): one SKU.</summary>
public sealed record AiProductCard(
    string ProductId,
    string? ProductSlug,
    string? NameHe,
    string? Category,
    string? EffectivePrice,
    string? RegularPrice,
    string? MatchClass,
    string? VariantId,
    string? Sku,
    string? ColorName,
    string? SizeLabel);

/// <summary>One piece of a verified answer in display order: a paragraph (text) or one card (product id + variant id).</summary>
public sealed record AiAnswerBlock(string Kind, string? Text, string? ProductId, string? VariantId);

/// <summary>
/// The fields .NET reads from Python's reply. DisplayedList: "replace" = Products is a newly shown search list and becomes
/// the reference list; anything else keeps the previous one.
/// </summary>
/// <remarks> The internal trace is deliberately not part of it: it never leaves .NET.</remarks>
public sealed record AiChatResponse(
    string RequestId,
    string ReplyKind,
    string Text,
    string Verification,
    IReadOnlyList<AiProductCard>? Products,
    string? ResultStatus,
    JsonElement? ActiveSearch,
    string? DisplayedList = null,
    IReadOnlyList<AiAnswerBlock>? Blocks = null);
