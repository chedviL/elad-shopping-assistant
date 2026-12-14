using System.Text.Json.Serialization;

namespace Shopping.Application.Search.Structured;

// ======================================================================================================
// Wire contract (search spec §6.2–6.5, lean tool shape chosen in G0). camelCase JSON, unknown fields are
// rejected, numbers/booleans travel as strings inside `values`. Python validates the same shape with
// Pydantic before calling; .NET validates again and never trusts the caller for business meaning.
// ======================================================================================================

/// <summary>One hard condition: <c>{field, operator, values[], sourceText, unit?}</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WireClause(string Field, string Operator, IReadOnlyList<string> Values, string SourceText, string? Unit = null);

/// <summary>AND of clauses; all of them must hold for the same product and the same SKU.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WireBranch(IReadOnlyList<WireClause> Must);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WireOptions(string? SortBy = null, string? SortAttribute = null);

/// <summary>Arguments of <c>search_products</c> (lean). Branches are OR-ed (1–2).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchArguments(
    IReadOnlyList<WireBranch> Branches,
    IReadOnlyList<WireClause>? Preferences = null,
    string? SemanticQuery = null,
    WireOptions? Options = null,
    WireReference? Reference = null,
    string? RelativePrice = null,
    string? RelativePriceSource = null);

/// <summary>A product reference as the model writes it (position / previous_ref). Python resolves it from trusted context
/// and sends the result as <see cref="SearchToolRequest.RelativeTo"/>; .NET never resolves the model's words itself.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WireReference(string Kind, string Value);

/// <summary>One change of <c>refine_search</c>: add / replace / remove / expand the conditions on one field.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WireDelta(string Operation, string Field, IReadOnlyList<WireClause> Clauses, string SourceText);

/// <summary>Arguments of <c>refine_search</c> (lean): changes applied to the active search.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RefineArguments(
    IReadOnlyList<WireDelta> Changes,
    bool? Alternatives = null,
    IReadOnlyList<WireClause>? Preferences = null,
    IReadOnlyList<string>? RemovePreferenceFields = null,
    string? SemanticQuery = null,
    WireOptions? Options = null,
    WireReference? Reference = null,
    string? RelativePrice = null,
    string? RelativePriceSource = null);

/// <summary>
/// Authenticated envelope for <c>POST /internal/tools/search</c>. Exactly one of <see cref="Search"/> (new search) or
/// <see cref="Refine"/> (+ <see cref="ActiveSearch"/>, the effective arguments of the previous search kept by Python).
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchToolRequest(
    string ContractVersion,
    string RequestId,
    string ToolCallId,
    string? OriginalMessageId,
    string? OriginalMessage,
    string? SchemaVersion,
    SearchArguments? Search,
    RefineArguments? Refine,
    SearchArguments? ActiveSearch,
    int? Limit = null,
    IReadOnlyList<QueryEmbedding>? QueryEmbeddings = null,
    IReadOnlyList<ContextMessage>? ContextMessages = null,
    ResolvedReference? RelativeTo = null);

/// <summary>
/// An earlier CUSTOMER message of the same conversation, from the trusted context (spec §5.2: a quote is checked against the
/// message or the trusted context). Lets a turn such as the answer to a clarifying question restate conditions the customer
/// gave one message earlier. A condition quoted from here keeps that message id and origin <c>context</c>.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ContextMessage(string MessageId, string Text);

/// <summary>
/// A query vector computed by Python for a semantic query that <c>search/prepare</c> returned (spec §6.5). Model, dimensions
/// and profile together identify the embedding space; vectors are compared only within the same space.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QueryEmbedding(string QueryKey, string Model, int Dimensions, string Profile, float[] Vector);

/// <summary>The residual semantic need derived by code from the validated intent (never chosen by the model).</summary>
public sealed record SemanticQueryText(string QueryKey, string Text, string Source);

public sealed record EmbeddingSpaceView(string Model, int Dimensions, string Profile);

/// <summary>Output of <c>POST /internal/tools/search/prepare</c>: what to embed (if anything) before executing the search.</summary>
public sealed record SearchPreparation(
    string ContractVersion,
    string RequestId,
    string ToolCallId,
    string Status,
    string SchemaVersion,
    string IntentFingerprint,
    string RetrievalMode,
    IReadOnlyList<SemanticQueryText> SemanticQueries,
    EmbeddingSpaceView EmbeddingSpace,
    IReadOnlyList<string> Warnings,
    NormalizedIntent NormalizedIntent);

// ======================================================================================================
// Canonical, typed intent (spec §7.1). Built by .NET only; scope is derived from the key, never from the model.
// ======================================================================================================

public static class RequirementScopes
{
    public const string Product = "product";
    public const string Sku = "sku";
    public const string Derived = "derived";
    public const string Text = "text";
}

/// <summary>Typed value of a requirement or fact: <c>{kind, value}</c> (spec §7.1 TypedValue).</summary>
[JsonConverter(typeof(TypedValueJsonConverter))]
public sealed record TypedValue(string Kind, object? Value)
{
    public static TypedValue Code(string code) => new("code", code);
    public static TypedValue Codes(IReadOnlyList<string> codes) => new("codes", codes);
    public static TypedValue Decimal(decimal value) => new("decimal", value);
    public static TypedValue Integer(long value) => new("integer", value);
    public static TypedValue Boolean(bool value) => new("boolean", value);
    public static TypedValue Text(string value) => new("text", value);
    public static TypedValue Size(SizeKey size) => new("size", size);
    public static TypedValue Sizes(IReadOnlyList<SizeKey> sizes) => new("sizes", sizes);
    public static TypedValue None { get; } = new("none", null);

    public IReadOnlyList<string> AsCodes() => Value switch
    {
        string s => [s],
        IReadOnlyList<string> list => list,
        _ => throw new InvalidOperationException($"TypedValue {Kind} is not a code list."),
    };

    public IReadOnlyList<SizeKey> AsSizes() => Value switch
    {
        SizeKey s => [s],
        IReadOnlyList<SizeKey> list => list,
        _ => throw new InvalidOperationException($"TypedValue {Kind} is not a size list."),
    };

    public decimal AsDecimal() => Value switch
    {
        decimal d => d,
        long l => l,
        _ => throw new InvalidOperationException($"TypedValue {Kind} is not numeric."),
    };

    public bool AsBoolean() => Value as bool? ?? throw new InvalidOperationException($"TypedValue {Kind} is not boolean.");
}

public sealed record SizeKey(string System, string Label)
{
    public override string ToString() => $"{System}:{Label}";
}

public sealed record RequirementSource(string? MessageId, string Quote, string Origin);

/// <summary>One canonical requirement. <see cref="Key"/> has no prefix (material, not attribute.material).</summary>
public sealed record Requirement(
    string RequirementId,
    string Scope,
    string Key,
    string Operator,
    TypedValue Value,
    string Importance,
    RequirementSource Source,
    string EvidencePolicy);

public sealed record IntentBranch(string BranchId, IReadOnlyList<Requirement> Requirements, int RequestedQuantity);

public sealed record IntentSort(string By, string? AttributeKey);

public sealed record SearchPolicy(string Availability, string Visibility, int DefaultQuantity);

public sealed record NormalizedIntent(
    string SchemaVersion,
    string SemanticRulesVersion,
    IReadOnlyList<IntentBranch> Branches,
    IReadOnlyList<Requirement> Preferences,
    string? SemanticQuery,
    IntentSort Sort,
    SearchPolicy Policy,
    IReadOnlyList<string> SourceMessageIds,
    string Fingerprint);

// ======================================================================================================
// Result (spec §13.1–13.3), structured route only. Money is a decimal string ("249.00"); ids are strings.
// ======================================================================================================

public static class SearchStatuses
{
    public const string Success = "success";
    public const string NoMatches = "no_matches";
    public const string InsufficientEvidence = "insufficient_evidence";
    public const string IncompleteSearch = "incomplete_search";
}

public static class RetrievalModes
{
    public const string Structured = "structured";
    public const string Semantic = "semantic";
    public const string Hybrid = "hybrid_structured_semantic";
}

public static class MatchClasses
{
    /// <summary>Every hard requirement of a branch is verified on the same SKU.</summary>
    public const string StructuredPass = "structured_pass";
    /// <summary>Structured requirements verified; a hard text requirement is not assessed yet (never presented as met).</summary>
    public const string TextPending = "text_pending";
}

/// <summary>Where a candidate stands on the semantic axis. Similarity orders candidates; it never proves a requirement.</summary>
public static class SemanticStatuses
{
    public const string NotRequested = "not_requested";
    public const string Ranked = "ranked";
    /// <summary>No valid vector of the current space for this product: not comparable, kept apart, never scored as 0 or 1.</summary>
    public const string Unindexed = "unindexed";
    /// <summary>Semantic ranking was requested but no query vector was available (provider failure).</summary>
    public const string Unavailable = "unavailable";
}

public static class TruthStatuses
{
    public const string Verified = "verified";
    public const string Contradicted = "contradicted";
    public const string Unknown = "unknown";
    public const string Pending = "pending";
}

public sealed record VariantView(
    string VariantId,
    string Sku,
    string? ColorCode,
    string? ColorNameHe,
    SizeKey? Size,
    string Price,
    string? SalePrice,
    string EffectivePrice,
    int StockQuantity,
    bool IsActive,
    string Availability,
    IReadOnlyList<string> MatchedBranchIds,
    string VariantVersion);

public sealed record RequirementMatch(string BranchId, string RequirementId, string ProductId, string? VariantId, string Status, string Reason);

public sealed record Fact(string FactId, string ProductId, string? VariantId, string Field, TypedValue Value, string? Unit, string SourceVersion);

public sealed record SearchCandidate(
    string ProductId,
    string ProductSlug,
    string NameHe,
    string PrimaryCategoryCode,
    string MatchClass,
    string ProductVersion,
    int MatchingVariantCount,
    bool MatchingVariantsTruncated,
    IReadOnlyList<VariantView> MatchingVariants,
    string RepresentativeVariantId,
    IReadOnlyList<RequirementMatch> RequirementMatches,
    IReadOnlyList<Fact> Facts,
    int Rank,
    int PreferencesMatched,
    CandidateRanking Ranking,
    string DescriptionHe);

/// <summary>
/// Ranking telemetry (spec §12.1, §13.1): ordering information, not facts and never a "suitability %". Components are null when
/// they did not take part. <c>SemanticDistance</c> is the exact pgvector cosine distance (smaller = closer).
/// </summary>
public sealed record CandidateRanking(
    string Basis,
    string SemanticStatus,
    double? SemanticDistance,
    double? SemanticComponent,
    double? PreferenceComponent,
    double? Score);

public sealed record SearchCoverage(
    bool StructuredSearchComplete,
    int StructuredEligibleProducts,
    int StructuredEligibleVariants,
    int StructuredUndecidedProducts,
    bool SemanticRequested,
    bool SemanticAvailable,
    int? IndexedEligibleProducts,
    bool? SemanticIndexComplete,
    int RetrievedEligibleProducts,
    bool AllEligibleCandidatesRetrieved,
    bool TextAssessmentComplete,
    bool HasMoreEligibleCandidates,
    int LimitApplied);

public sealed record SearchToolResult(
    string ContractVersion,
    string RequestId,
    string ToolCallId,
    string SearchId,
    string SchemaVersion,
    string IntentFingerprint,
    DateTimeOffset SnapshotAt,
    string Status,
    string RetrievalMode,
    SearchCoverage Coverage,
    IReadOnlyList<string> Warnings,
    NormalizedIntent NormalizedIntent,
    IReadOnlyList<SearchCandidate> Candidates,
    // The effective lean arguments of this search (after a refine: the active search with the changes applied). The caller
    // keeps them as the next activeSearch; they are re-validated by .NET on every use and never trusted as authority.
    SearchArguments EffectiveArguments);

// ------------------------------------------------------------------------------------------- get_products

/// <summary>A reference already resolved by Python from trusted context (never an id invented by the model).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ResolvedReference(string ProductId, string? VariantId, string? SourceMessageId, int? Position, string Origin);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GetProductsRequest(
    string ContractVersion,
    string RequestId,
    string ToolCallId,
    string? OriginalMessageId,
    string? OriginalMessage,
    string? SchemaVersion,
    IReadOnlyList<ResolvedReference> ResolvedReferences,
    string QuestionKind,
    IReadOnlyList<WireClause>? VariantConstraints = null,
    IReadOnlyList<ContextMessage>? ContextMessages = null);

public static class Availabilities
{
    public const string Available = "available";
    public const string OutOfStock = "out_of_stock";
    public const string NotCarried = "not_carried";
    public const string Unavailable = "unavailable";
}

/// <summary>What the variants of a get_products item are: the SKUs that answer the question, or, when no SKU matches the
/// asked combination (not_carried), the product's other active SKUs, so the answer can say what it does come in.
/// <c>shown_and_others</c>: a reference to the SKU that was shown, with no color/size asked. Availability is that SKU's;
/// the variants are every active SKU of the product, the shown one first, so "in what other colors?" is answered from the
/// whole product and never from the one SKU on the card.</summary>
public static class VariantScopes
{
    public const string Requested = "requested";
    public const string OtherOptions = "other_options";
    public const string ShownAndOthers = "shown_and_others";
}

public sealed record ProductItem(
    string ProductId,
    string? ProductVersion,
    string? ProductSlug,
    string? NameHe,
    string? DescriptionHe,
    string? PrimaryCategoryCode,
    string Availability,
    int VariantCount,
    bool VariantsTruncated,
    IReadOnlyList<VariantView> Variants,
    IReadOnlyList<Fact> Facts,
    string VariantScope = VariantScopes.Requested);

public sealed record GetProductsResult(
    string ContractVersion,
    string RequestId,
    string ToolCallId,
    string ResultId,
    string SchemaVersion,
    DateTimeOffset SnapshotAt,
    string Status,
    IReadOnlyList<ProductItem> Items,
    IReadOnlyList<string> Warnings);
