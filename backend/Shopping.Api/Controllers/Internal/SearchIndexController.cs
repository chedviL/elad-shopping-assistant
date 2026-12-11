using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shopping.Api.Authentication;
using Shopping.Application.Search;

namespace Shopping.Api.Controllers.Internal;

/// <summary>
/// Catalog semantic index (spec §11.1), for the Python indexing job only (service-token policy). Python computes vectors
/// with the embedding provider; .NET stores a vector only for the configured space and the document's CURRENT content
/// (409 stale_index_result / embedding_space_mismatch otherwise). Never called from a chat request.
/// </summary>
[ApiController]
[Authorize(Policy = InternalServiceAuthentication.Policy)]
[Route("internal/index")]
public sealed class SearchIndexController(SearchIndexService index) : ControllerBase
{
    [HttpGet("documents")]
    public Task<IndexDocumentList> Pending([FromQuery] string? model, [FromQuery] int? dimensions, [FromQuery] string? profile,
        [FromQuery] int limit = 50, [FromQuery] bool includeFailed = false, CancellationToken ct = default) =>
        index.ListPendingAsync(model, dimensions, profile, limit, includeFailed, ct);

    [HttpPut("documents/{productId:long}/embedding")]
    public async Task<IActionResult> Save(long productId, [FromBody] IndexEmbeddingRequest request, CancellationToken ct)
    {
        await index.SaveAsync(productId, request, ct);
        return NoContent();
    }

    [HttpPost("documents/{productId:long}/failed")]
    public async Task<IActionResult> Failed(long productId, [FromBody] IndexFailureRequest request, CancellationToken ct)
    {
        await index.MarkFailedAsync(productId, request, ct);
        return NoContent();
    }

    [HttpGet("coverage")]
    public Task<IndexCoverage> Coverage(CancellationToken ct) => index.CoverageAsync(ct);
}
