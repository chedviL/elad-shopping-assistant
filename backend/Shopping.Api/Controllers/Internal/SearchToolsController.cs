using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shopping.Api.Authentication;
using Shopping.Application.Search.Structured;

namespace Shopping.Api.Controllers.Internal;

/// <summary>
/// The business search tools that only the Python AI service may call (service-token policy). Read-only.
/// Validation failures are 400 (shape) or 422 (requirement cannot be applied, with code and path); a stale schema is 409;
/// "nothing matches" is a 200 result with status no_matches, never an error and never an empty 500.
/// </summary>
[ApiController]
[Authorize(Policy = InternalServiceAuthentication.Policy)]
[Route("internal")]
public sealed class SearchToolsController(StructuredSearchService search, GetProductsService products, FinalizeService finalize) : ControllerBase
{
    /// <summary>CatalogSchemaSnapshot generated from the live Registry (visible categories only).</summary>
    [HttpGet("catalog/schema")]
    public Task<CatalogSchemaSnapshot> Schema(CancellationToken ct) => search.GetSchemaAsync(ct);

    /// <summary>Validates and normalizes a search without running it: route + the semantic query Python must embed (spec §6.5).</summary>
    [HttpPost("tools/search/prepare")]
    public Task<SearchPreparation> Prepare([FromBody] SearchToolRequest request, CancellationToken ct) => search.PrepareAsync(request, ct);

    /// <summary>search_products / refine_search: structured, semantic or hybrid (route decided by code), with optional query vector.</summary>
    [HttpPost("tools/search")]
    public Task<SearchToolResult> Search([FromBody] SearchToolRequest request, CancellationToken ct) => search.SearchAsync(request, ct);

    /// <summary>get_products for references resolved by Python from trusted context.</summary>
    [HttpPost("tools/get-products")]
    public Task<GetProductsResult> GetProducts([FromBody] GetProductsRequest request, CancellationToken ct) => products.GetAsync(request, ct);

    /// <summary>Final check of a draft answer on live rows: recommended SKUs, shown values and typed comparisons (spec §17.6).</summary>
    [HttpPost("tools/finalize")]
    public Task<FinalizeResult> Finalize([FromBody] FinalizeRequest request, CancellationToken ct) => finalize.FinalizeAsync(request, ct);
}
