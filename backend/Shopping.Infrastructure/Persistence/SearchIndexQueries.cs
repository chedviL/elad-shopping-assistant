using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Shopping.Application.Search;

namespace Shopping.Infrastructure.Persistence;

/// <summary>Read-only index queries (parameterized). Writes go through the guarded Application service.</summary>
internal sealed class SearchIndexQueries(ShoppingDbContext db) : ISearchIndexQueries
{
    // "Needs a vector": current builder version, active product, and not ready in this space. Failed documents are skipped
    // unless asked for (bounded retries are an explicit choice of the indexing job, not an endless loop).
    private const string NeedsVector = """
        FROM product_search_documents d
        JOIN products p ON p.id = d.product_id
        WHERE p.is_active
          AND d.builder_version = @builder
          AND NOT (d.index_status = 'ready' AND d.embedding_model = @space)
          AND (@includeFailed OR d.index_status <> 'failed')
        """;

    public async Task<(int Remaining, IReadOnlyList<IndexDocument> Page)> ListPendingAsync(
        string space, string builderVersion, int limit, bool includeFailed, CancellationToken ct)
    {
        return await WithConnectionAsync(async connection =>
        {
            await using var count = Command(connection, $"SELECT count(*)::int {NeedsVector}", space, builderVersion, includeFailed);
            var remaining = (int)(await count.ExecuteScalarAsync(ct))!;

            await using var page = Command(connection,
                $"SELECT d.product_id, p.slug, d.document_text, d.content_hash, d.builder_version {NeedsVector} ORDER BY d.product_id LIMIT @limit",
                space, builderVersion, includeFailed);
            page.Parameters.Add(new NpgsqlParameter("limit", NpgsqlDbType.Integer) { Value = limit });
            var documents = new List<IndexDocument>();
            await using var reader = await page.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                documents.Add(new IndexDocument(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3).Trim(), reader.GetString(4)));
            return (remaining, (IReadOnlyList<IndexDocument>)documents);
        }, ct);
    }

    public async Task<IndexCoverage> CoverageAsync(string space, string builderVersion, CancellationToken ct)
    {
        return await WithConnectionAsync(async connection =>
        {
            await using var command = Command(connection, """
                SELECT
                  (SELECT count(*)::int FROM products WHERE is_active),
                  count(*)::int,
                  count(*) FILTER (WHERE d.builder_version = @builder AND d.index_status = 'ready' AND d.embedding_model = @space)::int,
                  count(*) FILTER (WHERE d.builder_version = @builder AND d.index_status = 'pending')::int,
                  count(*) FILTER (WHERE d.builder_version = @builder AND d.index_status = 'failed')::int,
                  count(*) FILTER (WHERE d.builder_version = @builder AND d.index_status = 'ready' AND d.embedding_model <> @space)::int,
                  count(*) FILTER (WHERE d.builder_version <> @builder)::int
                FROM product_search_documents d
                JOIN products p ON p.id = d.product_id AND p.is_active
                """, space, builderVersion, includeFailed: true);
            await using var reader = await command.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);
            var active = reader.GetInt32(0);
            var ready = reader.GetInt32(2);
            return new IndexCoverage(space, builderVersion, active, reader.GetInt32(1), ready, reader.GetInt32(3), reader.GetInt32(4),
                reader.GetInt32(5), reader.GetInt32(6), Complete: active > 0 && ready == active);
        }, ct);
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string text, string space, string builderVersion, bool includeFailed)
    {
        var command = new NpgsqlCommand(text, connection);
        command.Parameters.Add(new NpgsqlParameter("space", NpgsqlDbType.Text) { Value = space });
        command.Parameters.Add(new NpgsqlParameter("builder", NpgsqlDbType.Text) { Value = builderVersion });
        command.Parameters.Add(new NpgsqlParameter("includeFailed", NpgsqlDbType.Boolean) { Value = includeFailed });
        return command;
    }

    private async Task<T> WithConnectionAsync<T>(Func<NpgsqlConnection, Task<T>> action, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            return await action((NpgsqlConnection)db.Database.GetDbConnection());
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
