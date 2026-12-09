using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shopping.Application.Abstractions;

namespace Shopping.Infrastructure.Persistence;

internal sealed class DatabaseProbe(ShoppingDbContext db) : IDatabaseProbe
{
    public async Task<DatabaseProbeResult> ProbeAsync(CancellationToken ct)
    {
        var row = await db.Database.SqlQueryRaw<ProbeRow>("""
            SELECT current_setting('server_version') AS "ServerVersion",
                   (SELECT extversion FROM pg_extension WHERE extname = 'vector') AS "PgvectorVersion"
            """).SingleAsync(ct);
        return new DatabaseProbeResult(row.ServerVersion, row.PgvectorVersion);
    }

    private sealed class ProbeRow
    {
        public string ServerVersion { get; init; } = string.Empty;
        public string? PgvectorVersion { get; init; }
    }
}

/// <summary>Readiness: PostgreSQL reachable AND pgvector installed (the app cannot work without either).</summary>
internal sealed class DatabaseHealthCheck(IDatabaseProbe probe) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            var result = await probe.ProbeAsync(ct);
            return result.PgvectorVersion is null
                ? HealthCheckResult.Unhealthy("pgvector extension missing")
                : HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            // Exception kept for logs; health JSON only exposes the status.
            return HealthCheckResult.Unhealthy("database unreachable", ex);
        }
    }
}
