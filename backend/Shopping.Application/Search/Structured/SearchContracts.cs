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

/// <summary>A product reference as the model writes it (position / previous_ref). Accepted on the wire, not yet executed.</summary>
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
    int? Limit = null);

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
    int PreferencesMatched);

public sealed record SearchCoverage(
    bool StructuredSearchComplete,
    int StructuredEligibleProducts,
    int StructuredEligibleVariants,
    int StructuredUndecidedProducts,
    bool SemanticRequested,
    bool SemanticAvailable,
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
    IReadOnlyList<SearchCandidate> Candidates);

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
    IReadOnlyList<WireClause>? VariantConstraints = null);

public static class Availabilities
{
    public const string Available = "available";
    public const string OutOfStock = "out_of_stock";
    public const string NotCarried = "not_carried";
    public const string Unavailable = "unavailable";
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
    IReadOnlyList<Fact> Facts);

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
