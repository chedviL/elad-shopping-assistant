using System.Text.Json;
using System.Text.RegularExpressions;
using Shopping.Application.Abstractions;
using Shopping.Application.Common;
using Shopping.Domain.Conversations;

namespace Shopping.Application.Conversations;

public sealed class ConversationOptions
{
    public const string SectionName = "Conversations";

    /// <summary>How long a claimed turn blocks the conversation if the instance dies mid-turn (then it can be claimed again).</summary>
    public int TurnLockSeconds { get; set; } = 90;
}

/// <summary>
/// The public chat use cases. The browser sends only its message and an idempotency id; everything the AI needs between
/// turns (recent messages, the active search, the products shown) is read here from the server, for this owner only.
/// One turn runs at a time per conversation; a retried send returns the stored turn; no transaction is held during the AI call.
/// </summary>
public sealed partial class ConversationService(
    IConversationStore store, IAiServiceClient ai, TimeProvider clock, ConversationOptions options,
    IProductImageLookup images, IImageUrlSigner signer)
{
    public const int MaxMessageLength = 2000; // the AI service rejects longer messages
    private const int RecentMessages = 8;     // the AI service accepts at most 8
    private const int MaxDisplayed = 20;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    public async Task<ConversationDto> CreateAsync(Guid userId, CancellationToken ct)
    {
        var conversation = new Conversation(Guid.NewGuid(), userId, clock.GetUtcNow());
        await store.AddAsync(conversation, ct);
        return new ConversationDto(conversation.Id, conversation.CreatedAt, conversation.UpdatedAt, [], Title: null);
    }

    public async Task<ConversationDto?> GetAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var conversation = await store.FindAsync(id, userId, ct);
        if (conversation is null) return null;
        var messages = await store.MessagesAsync(id, ct);
        return new ConversationDto(conversation.Id, conversation.CreatedAt, conversation.UpdatedAt, await ToDtosAsync(messages, ct),
            ConversationState.Parse(conversation.StateJson).ActiveListMessageId, conversation.Title);
    }

    /// <summary>The user's history, most recently updated first, one page at a time (no messages are read).</summary>
    public async Task<ConversationListDto> ListAsync(Guid userId, string? cursor, int? limit, CancellationToken ct)
    {
        var take = limit ?? DefaultPageSize;
        if (take is < 1 or > MaxPageSize)
            throw new RequestValidationException("invalid_limit", $"limit must be 1-{MaxPageSize}.");
        var after = cursor is null ? null : ConversationCursorCodec.Decode(cursor)
            ?? throw new RequestValidationException("invalid_cursor", "The cursor is not valid.");
        var rows = await store.ListAsync(userId, after, take + 1, ct);
        var page = rows.Take(take).Select(c => new ConversationSummaryDto(c.Id, c.Title, c.CreatedAt, c.UpdatedAt, c.MessageCount)).ToList();
        var next = rows.Count > take ? ConversationCursorCodec.Encode(new ConversationCursor(page[^1].UpdatedAt, page[^1].Id)) : null;
        return new ConversationListDto(page, next);
    }

    /// <summary>
    /// Deletes one conversation of the user. A turn running at that moment never brings it back: its save finds no
    /// conversation and writes nothing (<see cref="SendAsync"/> then answers "not found").
    /// </summary>
    public Task<bool> DeleteAsync(Guid id, Guid userId, CancellationToken ct) => store.DeleteAsync(id, userId, ct);

    public Task<int> DeleteAllAsync(Guid userId, CancellationToken ct) => store.DeleteAllAsync(userId, ct);

    /// <summary>Null = no such conversation for this user (the caller answers 404, never revealing it exists).</summary>
    public async Task<TurnDto?> SendAsync(Guid id, Guid userId, SendMessageRequest request, string correlationId, CancellationToken ct)
    {
        var (clientMessageId, text) = Validate(request);
        var conversation = await store.FindAsync(id, userId, ct);
        if (conversation is null) return null;

        // Idempotent retry: the same client id returns the turn that was already saved.
        var stored = await store.FindTurnAsync(id, clientMessageId, ct);
        if (stored is { } done)
            return await TurnAsync(id, done.User, done.Assistant, ConversationState.Parse(conversation.StateJson).ActiveListMessageId, ct);

        var now = clock.GetUtcNow();
        var token = Guid.NewGuid();
        if (!await store.TryClaimTurnAsync(id, userId, token, clientMessageId, now, now.AddSeconds(options.TurnLockSeconds), ct))
        {
            // Deleted between the read above and the claim: the same answer as for any missing conversation.
            if (await store.FindAsync(id, userId, ct) is null) return null;
            var sameMessage = conversation.TurnClientMessageId == clientMessageId;
            throw new ConflictException(sameMessage ? "turn_in_progress" : "conversation_busy",
                sameMessage ? "This message is still being answered." : "Another message of this conversation is being answered.");
        }

        AiChatResponse reply;
        IReadOnlyList<ConversationMessage> history;
        ConversationState state;
        try
        {
            history = await store.MessagesAsync(id, ct);
            state = ConversationState.Parse(conversation.StateJson);
            reply = await ai.ChatAsync(BuildRequest(clientMessageId, text, history, state), correlationId, ct);
        }
        catch
        {
            await store.ReleaseTurnAsync(id, token, CancellationToken.None);
            throw;
        }

        var savedAt = clock.GetUtcNow();
        var sequence = conversation.MessageCount + 1;
        var user = ConversationMessage.FromUser(id, sequence, text, clientMessageId, savedAt);
        var cards = PublicCards(reply.Products);
        var replacesList = reply.ReplyKind != "technical_error" && ConversationState.ReplacesList(reply);
        var snapshot = new StoredReply(reply.ReplyKind, reply.Verification, reply.ResultStatus, cards, await ImagesAsync(cards, ct),
            replacesList ? ListReplace : ListKeep, ValidBlocks(reply, cards));
        var assistant = ConversationMessage.FromAssistant(id, sequence + 1, reply.Text, JsonSerializer.Serialize(snapshot, Json), savedAt);
        var next = reply.ReplyKind == "technical_error" ? state : state.After(reply, assistant.Id);

        if (!await store.SaveTurnAsync(id, token, conversation.Version, user, assistant, next.ToJson(), savedAt, ct))
        {
            // Deleted while the AI was answering: nothing was written and the conversation stays deleted.
            if (await store.FindAsync(id, userId, CancellationToken.None) is null) return null;
            throw new ConflictException("turn_expired", "The conversation changed while the message was being answered. Please send it again.");
        }
        return await TurnAsync(id, user, assistant, next.ActiveListMessageId, ct);
    }

    private async Task<TurnDto> TurnAsync(Guid id, ConversationMessage user, ConversationMessage assistant, Guid? activeList, CancellationToken ct)
    {
        var dtos = await ToDtosAsync([user, assistant], ct);
        return new TurnDto(id, dtos[0], dtos[1], activeList);
    }

    private static (string ClientMessageId, string Text) Validate(SendMessageRequest request)
    {
        var clientMessageId = request.ClientMessageId?.Trim() ?? string.Empty;
        if (!ClientId().IsMatch(clientMessageId))
            throw new RequestValidationException("invalid_client_message_id", "clientMessageId must be 1-64 letters, digits or '-'.");
        var text = request.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
            throw new RequestValidationException("empty_message", "The message is empty.");
        if (text.Length > MaxMessageLength)
            throw new RequestValidationException("message_too_long", $"The message is longer than {MaxMessageLength} characters.");
        return (clientMessageId, text);
    }

    private static AiChatRequest BuildRequest(string clientMessageId, string text, IReadOnlyList<ConversationMessage> history, ConversationState state)
    {
        var recent = history.TakeLast(RecentMessages)
            .Select(m => new AiRecentMessage(m.Role, Truncate(m.Text, MaxMessageLength), m.Id.ToString("N")))
            .ToList();
        return new AiChatRequest(
            RequestId: $"req-{Guid.NewGuid():N}"[..24],
            OriginalMessageId: clientMessageId,
            Message: text,
            RecentMessages: recent,
            ActiveSearch: state.ActiveSearch,
            DisplayedProducts: state.Displayed);
    }

    private static List<ProductCardDto> PublicCards(IReadOnlyList<AiProductCard>? cards) =>
        (cards ?? []).Where(c => !string.IsNullOrEmpty(c.NameHe)).Select(c => new ProductCardDto(
            c.ProductId, c.ProductSlug, c.NameHe!, c.Category, c.VariantId, c.Sku, c.ColorName, c.SizeLabel,
            c.EffectivePrice, c.RegularPrice, OnSale: c.RegularPrice is not null, c.MatchClass)).ToList();

    /// <summary>Per card, the chosen image of its SKU (stored as a key; the URL is signed on every read).</summary>
    private async Task<List<CardImage?>> ImagesAsync(List<ProductCardDto> cards, CancellationToken ct)
    {
        var ids = cards.Select(c => long.TryParse(c.VariantId, out var v) ? v : (long?)null).ToList();
        var found = await images.ForVariantsAsync(ids.OfType<long>().Distinct().ToList(), ct);
        return ids.Select(v => v is { } id && found.TryGetValue(id, out var image) ? image : null).ToList();
    }

    /// <summary>Maps messages for the browser; every image key they hold is signed first, in one batch.</summary>
    private async Task<List<MessageDto>> ToDtosAsync(IReadOnlyList<ConversationMessage> messages, CancellationToken ct)
    {
        var replies = messages
            .Select(m => m.Role == ConversationMessage.UserRole ? null : JsonSerializer.Deserialize<StoredReply>(m.ResponseJson!, Json)!)
            .ToList();
        var keys = replies.SelectMany(r => r?.Images ?? []).OfType<CardImage>().Select(i => i.StorageKey).Distinct().ToList();
        await signer.PrepareAsync(keys, ct);
        return messages.Select((m, i) => ToDto(m, replies[i])).ToList();
    }

    private MessageDto ToDto(ConversationMessage m, StoredReply? reply)
    {
        if (reply is null)
            return new MessageDto(m.Id, m.Role, m.Text, m.CreatedAt, m.ClientMessageId, null, null, null, []);
        var products = reply.Products.Select((card, i) =>
            reply.Images is { } stored && i < stored.Count && stored[i] is { } image
                ? card with { Image = new ProductImageDto(signer.Sign(image.StorageKey), image.AltText) }
                : card with { Image = null }).ToList();
        return new MessageDto(m.Id, m.Role, m.Text, m.CreatedAt, null, reply.Kind, reply.Verification, reply.ResultStatus, products,
            reply.ListUpdate ?? ListKeep, reply.Blocks);
    }

    /// <summary>
    /// The blocks are only a layout of the verified reply, never new content: kept when their text is exactly the reply's
    /// text and their cards are exactly the public cards, each once and in the same order (so "the second one" is the
    /// second card on screen). Anything else is dropped and the client shows the text, then the cards.
    /// </summary>
    private static List<AnswerBlockDto>? ValidBlocks(AiChatResponse reply, List<ProductCardDto> cards)
    {
        if (reply.Blocks is not { Count: > 0 } blocks || cards.Count == 0 || reply.ReplyKind == "technical_error"
            || reply.Text.Length > ConversationMessage.TextMaxLength)
            return null;
        var texts = new List<string>();
        var shown = new List<(string, string?)>();
        var result = new List<AnswerBlockDto>();
        foreach (var block in blocks)
        {
            if (block is { Kind: "text", Text: { Length: > 0 } text })
            {
                texts.Add(text);
                result.Add(new AnswerBlockDto("text", text, null, null));
            }
            else if (block is { Kind: "product", ProductId: { Length: > 0 } productId })
            {
                shown.Add((productId, block.VariantId));
                result.Add(new AnswerBlockDto("product", null, productId, block.VariantId));
            }
            else return null;
        }
        return string.Join("\n\n", texts) == reply.Text && shown.SequenceEqual(cards.Select(c => (c.ProductId, c.VariantId))) ? result : null;
    }

    private static string Truncate(string text, int max) => text.Length > max ? text[..max] : text;

    [GeneratedRegex("^[A-Za-z0-9-]{1,64}$")]
    private static partial Regex ClientId();

    /// <summary>The public snapshot stored with an assistant message (what the customer saw).</summary>
    private sealed record StoredReply(
        string Kind, string Verification, string? ResultStatus, List<ProductCardDto> Products, List<CardImage?>? Images = null,
        string? ListUpdate = null, List<AnswerBlockDto>? Blocks = null);

    private const string ListReplace = "replace";
    private const string ListKeep = "keep";

    /// <summary>Server-side context between turns. Never sent to the browser.</summary>
    private sealed record ConversationState(JsonElement? ActiveSearch, List<AiDisplayedProduct> Displayed)
    {
        public static ConversationState Parse(string? json) =>
            json is null ? new ConversationState(null, []) : JsonSerializer.Deserialize<ConversationState>(json, Json)!;

        /// <summary>
        /// The active search follows the AI's reply. The products the customer can refer to ("the second one") change
        /// only when the reply shows a new search list (DisplayedList = "replace"), in the order it was shown; details
        /// of one product, a thank-you or a reply without cards keep the previous list.
        /// </summary>
        /// <summary>The assistant message whose products are the active list (null = none yet). For the browser.</summary>
        public Guid? ActiveListMessageId =>
            Displayed.FirstOrDefault()?.MessageId is { } m && Guid.TryParseExact(m, "N", out var id) ? id : null;

        /// <summary>True when <see cref="After"/> makes this reply's products the new list (one rule for state and contract).</summary>
        public static bool ReplacesList(AiChatResponse reply) =>
            reply.DisplayedList == ListReplace && (reply.Products ?? []).Any(p => !string.IsNullOrEmpty(p.NameHe));

        public ConversationState After(AiChatResponse reply, Guid assistantMessageId)
        {
            var shown = (reply.Products ?? []).Where(p => !string.IsNullOrEmpty(p.NameHe)).Take(MaxDisplayed).ToList();
            var displayed = !ReplacesList(reply)
                ? Displayed
                : shown.Select((p, i) => new AiDisplayedProduct(i + 1, $"d{i + 1}", p.ProductId, p.VariantId, p.NameHe!, null,
                    p.EffectivePrice, assistantMessageId.ToString("N"))).ToList();
            return new ConversationState(reply.ActiveSearch is { ValueKind: JsonValueKind.Object } a ? a : null, displayed);
        }

        public string ToJson() => JsonSerializer.Serialize(this, Json);
    }
}
