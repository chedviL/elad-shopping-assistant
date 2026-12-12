using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shopping.Application.Abstractions;
using Shopping.Application.Search;
using Shopping.Tests.Integration.Infrastructure;
using Shopping.Tests.Integration.Search;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Evaluation;

/// <summary>
/// EVALUATION ONLY (live G5 baseline). Serves the real API over HTTP for the Python chat orchestrator:
/// the R2.2 catalog imported into a throwaway Testcontainers database through the normal import use case, plus the real
/// Gemini document vectors from catalog-data/embeddings/ replayed through the normal guarded index service (exactly as
/// R22RealEmbeddingTests does). Nothing is written to shopping_demo or catalog-data/.
///
/// Runs only when EVAL_IO_DIR contains live-host.json and EVAL_LIVE_PORT is set (evaluation/live/host.ps1); otherwise
/// skipped. A thin pass-through listener on EVAL_LIVE_PORT forwards every request unchanged to the in-process API host.
/// Writes ready.json when serving and stops when the harness writes a 'stop' file (or the time limit expires).
///
/// G6 (public API): the API host is the real Program.cs with ONE substitution, the AI client (EvaluationAiBridge), so
/// /api/conversations runs the real server-side conversation code. The bridge routes /eval/ai/next and /eval/ai/reply/{id}
/// exist only on this evaluation listener. Cookies pass through unchanged (no cookie jar here: each harness client is its
/// own anonymous owner). Rate limits stay at the product defaults unless live-host.json sets "publicApiOverrides".
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class EvaluationLiveHost(PostgresFixture postgres)
{
    private const string SpaceFile = "gemini-embedding-2.768.task-prefix-v1";

    [Fact]
    public async Task Serve_R22_with_real_vectors_for_a_live_evaluation()
    {
        var io = Environment.GetEnvironmentVariable("EVAL_IO_DIR");
        var portText = Environment.GetEnvironmentVariable("EVAL_LIVE_PORT");
        if (string.IsNullOrWhiteSpace(io) || string.IsNullOrWhiteSpace(portText) || !File.Exists(Path.Combine(io, "live-host.json")))
            Assert.Skip("Live evaluation host not requested (EVAL_IO_DIR/live-host.json + EVAL_LIVE_PORT).");
        var config = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(io, "live-host.json"), Ct))!.AsObject();
        var minutes = (int?)config["maxMinutes"] ?? 90;
        var port = int.Parse(portText);

        var (db, _) = await R22Catalog.LoadAsync(postgres, "r22_live");
        var vectors = await LoadVectorsAsync(db);

        var bridge = new EvaluationAiBridge();
        var overrides = (config["publicApiOverrides"] as JsonObject)?.ToDictionary(kv => kv.Key, kv => (string?)kv.Value?.ToString())
                        ?? new Dictionary<string, string?>();
        await using var api = new ApiFactory(db.ConnectionString, overrides: overrides,
            services: s => s.AddSingleton<IAiServiceClient>(bridge));
        using var upstream = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
        upstream.Timeout = TimeSpan.FromSeconds(90); // above the 60 s AI timeout of a public turn
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
        await using var app = builder.Build();
        app.Run(async context =>
        {
            var path = context.Request.Path.Value ?? "";
            if (path == "/eval/ai/next" && HttpMethods.IsGet(context.Request.Method))
            {
                var next = await bridge.NextAsync(TimeSpan.FromSeconds(25), context.RequestAborted);
                if (next is null) { context.Response.StatusCode = StatusCodes.Status204NoContent; return; }
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(next, context.RequestAborted);
                return;
            }
            if (path.StartsWith("/eval/ai/reply/", StringComparison.Ordinal) && HttpMethods.IsPost(context.Request.Method))
            {
                using var reader = new StreamReader(context.Request.Body);
                var body = await reader.ReadToEndAsync(context.RequestAborted);
                var failed = context.Request.Query.ContainsKey("error");
                var known = bridge.Complete(path["/eval/ai/reply/".Length..], failed ? null : body);
                context.Response.StatusCode = known ? StatusCodes.Status204NoContent : StatusCodes.Status410Gone;
                return;
            }
            await ForwardAsync(context, upstream);
        });
        await app.StartAsync(Ct);

        var ready = new JsonObject
        {
            ["port"] = port,
            ["catalog"] = "R2.2 via CatalogImportService (Testcontainers, pgvector)",
            ["documentVectorsLoaded"] = vectors.Loaded,
            ["activeDocuments"] = vectors.Documents,
            ["vectorSpace"] = SpaceFile,
            ["toolsToken"] = "integration-test-tools-token (ApiFactory.ToolsToken)",
            ["publicApi"] = "real Program.cs; AI client = EvaluationAiBridge (/eval/ai/next, /eval/ai/reply/{id})",
            ["publicApiOverrides"] = new JsonObject(overrides.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value)).ToArray()),
            ["startedAt"] = DateTimeOffset.UtcNow.ToString("O"),
        };
        await File.WriteAllTextAsync(Path.Combine(io, "ready.json"), ready.ToJsonString(), Ct);

        var stopFile = Path.Combine(io, "stop");
        var until = DateTimeOffset.UtcNow.AddMinutes(minutes);
        while (!File.Exists(stopFile) && DateTimeOffset.UtcNow < until)
            await Task.Delay(1000, Ct);
        await app.StopAsync(Ct);
    }

    private static async Task<(int Loaded, int Documents)> LoadVectorsAsync(CatalogDatabase db)
    {
        var path = Path.Combine(R22Catalog.DataDirectory!, "embeddings", $"r2.2-documents.{SpaceFile}.json");
        Assert.True(File.Exists(path), $"document vectors not found: {path}");
        var file = JsonNode.Parse(await File.ReadAllTextAsync(path, Ct))!.AsObject();
        var space = file["space"]!.AsObject();
        var (model, dims, profile) = ((string)space["model"]!, (int)space["dimensions"]!, (string)space["profile"]!);
        Assert.Equal(("gemini-embedding-2", 768, "task-prefix-v1"), (model, dims, profile));

        var current = new Dictionary<string, (long Id, string Hash, string Builder)>();
        await using (var connection = new NpgsqlConnection(db.ConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand(
                "SELECT p.slug, d.product_id, d.content_hash, d.builder_version FROM product_search_documents d JOIN products p ON p.id = d.product_id", connection);
            await using var reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct)) current[reader.GetString(0)] = (reader.GetInt64(1), reader.GetString(2).Trim(), reader.GetString(3));
        }

        var loaded = 0;
        foreach (var item in file["documents"]!.AsArray())
        {
            var slug = (string)item!["productSlug"]!;
            var hash = (string)item["contentHash"]!;
            var version = (string)item["builderVersion"]!;
            // A vector is used only for the CURRENT document version: a mismatch fails instead of comparing incomparable vectors.
            Assert.True(current.TryGetValue(slug, out var doc), $"vector for unknown product {slug}");
            Assert.True(doc.Hash == hash && doc.Builder == version, $"the vector of {slug} was computed for another document version");
            var vector = item["vector"]!.AsArray().Select(v => (float)v!).ToArray();
            await db.RunAsync<SearchIndexService>(s => s.SaveAsync(doc.Id,
                new IndexEmbeddingRequest(hash, version, model, dims, profile, vector), Ct));
            loaded++;
        }
        return (loaded, current.Count);
    }

    private static async Task ForwardAsync(HttpContext context, HttpClient upstream)
    {
        var request = new HttpRequestMessage(new HttpMethod(context.Request.Method),
            context.Request.Path + context.Request.QueryString);
        if (context.Request.ContentLength is > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
        {
            using var buffer = new MemoryStream();
            await context.Request.Body.CopyToAsync(buffer, context.RequestAborted);
            request.Content = new ByteArrayContent(buffer.ToArray());
            if (context.Request.ContentType is { } type) request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(type);
        }
        foreach (var name in new[] { "Authorization", "X-Correlation-Id", "X-Request-Id", "Accept", "Cookie" })
            if (context.Request.Headers.TryGetValue(name, out var value))
                request.Headers.TryAddWithoutValidation(name, value.ToArray());

        using var response = await upstream.SendAsync(request, context.RequestAborted);
        context.Response.StatusCode = (int)response.StatusCode;
        foreach (var name in new[] { "Set-Cookie", "Retry-After", "X-Correlation-Id" })
            if (response.Headers.TryGetValues(name, out var values))
                context.Response.Headers[name] = values.ToArray();
        if (response.Content.Headers.ContentType is { } contentType) context.Response.ContentType = contentType.ToString();
        var body = await response.Content.ReadAsByteArrayAsync(context.RequestAborted);
        await context.Response.Body.WriteAsync(body, context.RequestAborted);
    }
}
