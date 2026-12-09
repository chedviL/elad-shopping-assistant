namespace Shopping.Application.Abstractions;

public sealed record DatabaseProbeResult(string ServerVersion, string? PgvectorVersion);

/// <summary>Cheap connectivity check used by health checks and the status page.</summary>
public interface IDatabaseProbe
{
    Task<DatabaseProbeResult> ProbeAsync(CancellationToken ct);
}
