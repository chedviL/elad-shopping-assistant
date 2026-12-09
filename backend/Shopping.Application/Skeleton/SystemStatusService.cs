using Shopping.Application.Abstractions;

namespace Shopping.Application.Skeleton;

public sealed record ComponentStatus(bool Ok, string? Detail);

public sealed record SystemStatus(
    ComponentStatus Api,
    ComponentStatus Database,
    DatabaseProbeResult? DatabaseInfo,
    ComponentStatus AiService,
    AiServiceStatus? AiServiceInfo);

/// <summary>Aggregates the health of every hop .NET is responsible for: itself, PostgreSQL and the Python service.</summary>
public sealed class SystemStatusService(IDatabaseProbe databaseProbe, IAiServiceClient aiServiceClient)
{
    public async Task<SystemStatus> GetAsync(string correlationId, CancellationToken ct)
    {
        // Two independent probes; a failure in one must not hide the result of the other.
        var dbTask = ProbeDatabaseAsync(ct);
        var aiTask = ProbeAiServiceAsync(correlationId, ct);
        await Task.WhenAll(dbTask, aiTask);

        var (db, dbInfo) = await dbTask;
        var (ai, aiInfo) = await aiTask;
        return new SystemStatus(new ComponentStatus(true, null), db, dbInfo, ai, aiInfo);
    }

    private async Task<(ComponentStatus, DatabaseProbeResult?)> ProbeDatabaseAsync(CancellationToken ct)
    {
        try
        {
            var info = await databaseProbe.ProbeAsync(ct);
            return info.PgvectorVersion is null
                ? (new ComponentStatus(false, "pgvector extension is not installed"), info)
                : (new ComponentStatus(true, null), info);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return (new ComponentStatus(false, "database unreachable"), null);
        }
    }

    private async Task<(ComponentStatus, AiServiceStatus?)> ProbeAiServiceAsync(string correlationId, CancellationToken ct)
    {
        try
        {
            var info = await aiServiceClient.GetStatusAsync(correlationId, ct);
            return (new ComponentStatus(true, null), info);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return (new ComponentStatus(false, "AI service unreachable or rejected the request"), null);
        }
    }
}
