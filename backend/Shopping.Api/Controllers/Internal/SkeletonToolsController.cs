using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shopping.Api.Authentication;
using Shopping.Api.Diagnostics;
using Shopping.Application.Skeleton;

namespace Shopping.Api.Controllers.Internal;

/// <summary>
/// TEMPORARY internal endpoints that only the Python service may call (service-token policy).
/// The route prefix "internal" is a naming convention, not a security boundary — the
/// [Authorize] policy is. These are test tools, not the final search_products/get_products contract.
/// </summary>
[ApiController]
[Authorize(Policy = InternalServiceAuthentication.Policy)]
[DiagnosticsOnly]
[Route("internal")]
public sealed class SkeletonToolsController(SkeletonToolService tools) : ControllerBase
{
    /// <summary>Test tool the LLM can request (via Python): live facts for one SKU from PostgreSQL.</summary>
    [HttpPost("tools/skeleton/lookup-sku")]
    public Task<SkuLookupResult> LookupSku([FromBody] LookupSkuRequest request, CancellationToken ct) =>
        tools.LookupSkuAsync(request, ct);

    /// <summary>pgvector cosine-distance query with a query vector computed by Python.</summary>
    [HttpPost("tools/skeleton/nearest")]
    public Task<NearestResult> Nearest([FromBody] NearestRequest request, CancellationToken ct) =>
        tools.FindNearestAsync(request, ct);

    /// <summary>Indexing path (not exposed to the model): texts that still need an embedding for <paramref name="model"/>.</summary>
    [HttpGet("index/skeleton/documents")]
    public Task<IndexDocumentsResult> Documents([FromQuery] string model, CancellationToken ct) =>
        tools.ListDocumentsForIndexingAsync(model, ct);

    /// <summary>Indexing path: store one embedding computed by Python.</summary>
    [HttpPut("index/skeleton/documents/{id:long}/embedding")]
    public async Task<IActionResult> SaveEmbedding(long id, [FromBody] SaveEmbeddingRequest request, CancellationToken ct)
    {
        await tools.SaveEmbeddingAsync(id, request, ct);
        return NoContent();
    }
}
