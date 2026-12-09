using System.Text.Json;

namespace Shopping.Application.Skeleton;

// ---------------------------------------------------------------------------------------------
// TEMPORARY skeleton contracts (Phase 1). Wire format is camelCase JSON on both sides.
// These prove the plumbing; they are NOT the final search_products / get_products contracts.
// ---------------------------------------------------------------------------------------------

// ---- Python → .NET internal tool: look up one SKU ----
public sealed record LookupSkuRequest(string Sku);

public sealed record SkuFacts(long Id, string Sku, string NameHe, decimal Price, string Currency, int StockQuantity, bool InStock);

/// <param name="Status">"found" or "not_found".</param>
public sealed record SkuLookupResult(string Status, SkuFacts? Item);

// ---- Python → .NET internal tool: nearest items by vector ----
public sealed record NearestRequest(float[] Embedding, string Model, int Limit = 3);

public sealed record NearestItem(long Id, string Sku, string NameHe, double Distance);

public sealed record NearestResult(string Model, int Dimensions, IReadOnlyList<NearestItem> Items);

// ---- Python ↔ .NET trusted indexing path (not a model tool) ----
public sealed record IndexDocument(long Id, string Text);

public sealed record IndexDocumentsResult(int Dimensions, IReadOnlyList<IndexDocument> Documents);

public sealed record SaveEmbeddingRequest(float[] Embedding, string Model);

// ---- Python responses consumed by .NET ----
public sealed record AiServiceStatus(
    string Status,
    string LlmProvider,
    string LlmModel,
    string EmbeddingProvider,
    string EmbeddingModel,
    int EmbeddingDimensions);

public sealed record AiStep(string Name, string Status, double DurationMs, string? Detail);

public sealed record AiToolCallRecord(string Name, JsonElement Arguments, string Status, JsonElement? Result, string? Error);

public sealed record AiNearestOutcome(string Status, IReadOnlyList<NearestItem> Items, string? Error);

public sealed record AiSkeletonRunResult(
    string CorrelationId,
    string Answer,
    string LlmProvider,
    string LlmModel,
    int LlmCalls,
    string EmbeddingProvider,
    string EmbeddingModel,
    IReadOnlyList<AiToolCallRecord> ToolCalls,
    AiNearestOutcome Nearest,
    IReadOnlyList<AiStep> Steps);

public sealed record AiSkeletonIndexResult(string EmbeddingModel, int Requested, int Indexed);
