using System.Net;
using System.Net.Http.Json;
using Shopping.Tests.Integration.Infrastructure;

namespace Shopping.Tests.Integration;

/// <summary>
/// A request must be traceable in the logs by its correlation id (architecture §1168),
/// both as a structured field and in the text console output.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class CorrelationLoggingTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Request_summary_is_logged_with_the_correlation_id_and_without_the_body()
    {
        var logs = new CapturingLoggerProvider();
        await using var factory = new ApiFactory(postgres.ConnectionString, extraLogger: logs);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", ApiFactory.ToolsToken);
        client.DefaultRequestHeaders.Add("X-Correlation-Id", "it-log-1");

        var response = await client.PostAsJsonAsync(
            "/internal/tools/skeleton/lookup-sku", new { sku = "SKL-001" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var summary = Assert.Single(logs.Entries, e =>
            e.Category.EndsWith("CorrelationIdMiddleware", StringComparison.Ordinal)
            && e.Message.StartsWith("HTTP POST /internal/tools/skeleton/lookup-sku -> 200", StringComparison.Ordinal));
        Assert.Equal("it-log-1", summary.CorrelationId);                                 // structured field
        Assert.Contains(summary.Scopes, s => s?.ToString() == "CorrelationId:it-log-1"); // text console rendering
        Assert.DoesNotContain(logs.Entries, e => e.Message.Contains("SKL-001", StringComparison.Ordinal)); // no body
    }
}
