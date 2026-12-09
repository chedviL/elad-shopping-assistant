using Microsoft.AspNetCore.Mvc;
using Shopping.Api.Diagnostics;
using Shopping.Api.Middleware;
using Shopping.Application.Skeleton;

namespace Shopping.Api.Controllers;

public sealed record SkeletonRunRequest(string? Message);

/// <summary>
/// TEMPORARY public endpoints used by the Angular diagnostics page (Phase 1).
/// Gated by Diagnostics:Enabled; never enabled in a public deployment.
/// </summary>
[ApiController]
[DiagnosticsOnly]
[Route("api")]
public sealed class SkeletonController(
    SystemStatusService statusService, SkeletonRunService runService) : ControllerBase
{
    /// <summary>Health of every hop .NET owns: API, PostgreSQL (+pgvector) and the Python AI service.</summary>
    [HttpGet("system/status")]
    public Task<SystemStatus> GetStatus(CancellationToken ct) =>
        statusService.GetAsync(CorrelationIdMiddleware.Get(HttpContext), ct);

    /// <summary>Full walking-skeleton request: Angular → .NET → Python → LLM → .NET tool → PostgreSQL.</summary>
    [HttpPost("skeleton/run")]
    public Task<AiSkeletonRunResult> Run([FromBody] SkeletonRunRequest request, CancellationToken ct) =>
        runService.RunAsync(request.Message, CorrelationIdMiddleware.Get(HttpContext), ct);

    /// <summary>Asks Python to embed the test items and store the vectors through the trusted indexing path.</summary>
    [HttpPost("skeleton/index")]
    public Task<AiSkeletonIndexResult> Index(CancellationToken ct) =>
        runService.IndexAsync(CorrelationIdMiddleware.Get(HttpContext), ct);
}
