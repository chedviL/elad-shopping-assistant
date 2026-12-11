using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Npgsql;
using Shopping.Application.Search;
using Shopping.Application.Search.Structured;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Search;

/// <summary>
/// G3 on REAL Gemini vectors: the R2.2 catalog in its own database, with the document vectors produced by the indexing job
/// (python -m app.indexing index --export) and query vectors for the eval set (embed-queries), both local files under
/// catalog-data/embeddings/ (git-ignored). No network: the vectors are replayed through the normal guarded index service.
///
/// A vector is accepted only if it was computed for the CURRENT document (same content hash and builder version) in the
/// configured space: a mismatch fails the test instead of silently comparing incomparable vectors.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class R22RealEmbeddingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string SpaceFile = "gemini-embedding-2.768.task-prefix-v1";
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static bool _loaded;

    private CatalogDatabase _db = null!;
    private R22Oracle _oracle = null!;
    private static VectorFile _documents = null!;
    private static VectorFile _queries = null!;

    private sealed record Space(string Model, int Dimensions, string Profile);
    private sealed record Item(string? ProductSlug, string? ContentHash, string? BuilderVersion, string? Text, float[] Vector);
    private sealed record VectorFile(Space Space, List<Item>? Documents, List<Item>? Queries);
    private sealed record EvalClause(string Field, string Operator, List<string> Values, string SourceText);
    private sealed record EvalCase(string Id, string Kind, string Message, List<EvalClause> Must, string? SemanticQuery, List<string> RelevantCategories);
    private sealed record EvalFile(List<EvalCase> Cases);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async ValueTask InitializeAsync()
    {
        var root = R22Catalog.DataDirectory;
        var documentsPath = root is null ? null : Path.Combine(root, "embeddings", $"r2.2-documents.{SpaceFile}.json");
        var queriesPath = root is null ? null : Path.Combine(root, "embeddings", $"r2.2-queries.{SpaceFile}.json");
        if (documentsPath is null || !File.Exists(documentsPath) || !File.Exists(queriesPath))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_R22_EMBEDDINGS") == "1")
                Assert.Fail("REQUIRE_R22_EMBEDDINGS=1 but the R2.2 vector files were not found under catalog-data/embeddings/.");
            Assert.Skip("R2.2 vector files are not available (run python -m app.indexing index --export / embed-queries).");
        }

        (_db, _oracle) = await R22Catalog.LoadAsync(postgres, "r22_real");
        await Gate.WaitAsync(Ct);
        try
        {
            if (_loaded) return;
            _documents = JsonSerializer.Deserialize<VectorFile>(await File.ReadAllTextAsync(documentsPath, Ct), Json)!;
            _queries = JsonSerializer.Deserialize<VectorFile>(await File.ReadAllTextAsync(queriesPath!, Ct), Json)!;
            Assert.Equal(new Space("gemini-embedding-2", 768, "task-prefix-v1"), _documents.Space);
            Assert.Equal(_documents.Space, _queries.Space);

            var current = await CurrentDocumentsAsync();
            foreach (var item in _documents.Documents!)
            {
                Assert.True(current.TryGetValue(item.ProductSlug!, out var doc), $"vector for unknown product {item.ProductSlug}");
                Assert.True(doc.Hash == item.ContentHash && doc.Builder == item.BuilderVersion,
                    $"the vector of {item.ProductSlug} was computed for another document version");
                await _db.RunAsync<SearchIndexService>(s => s.SaveAsync(doc.ProductId,
                    new IndexEmbeddingRequest(item.ContentHash!, item.BuilderVersion!, _documents.Space.Model, _documents.Space.Dimensions, _documents.Space.Profile, item.Vector), Ct));
            }
            _loaded = true;
        }
        finally
        {
            Gate.Release();
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<Dictionary<string, (long ProductId, string Hash, string Builder)>> CurrentDocumentsAsync()
    {
        await using var connection = new NpgsqlConnection(_db.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT p.slug, d.product_id, d.content_hash, d.builder_version FROM product_search_documents d JOIN products p ON p.id = d.product_id", connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var result = new Dictionary<string, (long, string, string)>();
        while (await reader.ReadAsync(Ct)) result[reader.GetString(0)] = (reader.GetInt64(1), reader.GetString(2).Trim(), reader.GetString(3));
        return result;
    }

    private static List<EvalCase> Cases() =>
        JsonSerializer.Deserialize<EvalFile>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "g3-semantic-eval.json")), Json)!.Cases;

    private static SearchArguments Arguments(EvalCase c) =>
        new([new WireBranch(c.Must.Select(m => new WireClause(m.Field, m.Operator, m.Values, m.SourceText)).ToList())], SemanticQuery: c.SemanticQuery);

    private static SearchToolRequest Request(EvalCase c, IReadOnlyList<QueryEmbedding>? vectors, int limit) =>
        new("1.0", "req-" + c.Id, "tc-" + c.Id, "m1", c.Message, null, Arguments(c), null, null, limit, vectors);

    private async Task<(SearchPreparation Preparation, SearchToolResult Combined, SearchToolResult Structured, double SearchMs)> RunAsync(EvalCase c, int limit = 10)
    {
        var preparation = await _db.RunAsync<StructuredSearchService, SearchPreparation>(s => s.PrepareAsync(Request(c, null, limit), Ct));
        var query = Assert.Single(preparation.SemanticQueries);
        var vector = _queries.Queries!.Single(q => q.Text == query.Text).Vector;
        var embedding = new QueryEmbedding(query.QueryKey, _queries.Space.Model, _queries.Space.Dimensions, _queries.Space.Profile, vector);
        var watch = Stopwatch.StartNew();
        var combined = await _db.RunAsync<StructuredSearchService, SearchToolResult>(s => s.SearchAsync(Request(c, [embedding], limit), Ct));
        var searchMs = watch.Elapsed.TotalMilliseconds;
        var structured = await _db.RunAsync<StructuredSearchService, SearchToolResult>(s => s.SearchAsync(Request(c, null, limit), Ct));
        return (preparation, combined, structured, searchMs);
    }

    private static double? PrecisionAt5(SearchToolResult result, EvalCase c)
    {
        var top = result.Candidates.Take(5).ToList();
        return top.Count == 0 ? null : (double)top.Count(x => c.RelevantCategories.Contains(x.PrimaryCategoryCode)) / top.Count;
    }

    private static double Cosine(float[] a, float[] b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < a.Length; i++) { dot += (double)a[i] * b[i]; na += (double)a[i] * a[i]; nb += (double)b[i] * b[i]; }
        return 1 - dot / (Math.Sqrt(na) * Math.Sqrt(nb));
    }

    // ------------------------------------------------------------------------------------------------ tests

    [Fact]
    public async Task The_whole_active_catalog_is_indexed_with_vectors_of_the_current_documents_and_space()
    {
        var coverage = await _db.RunAsync<SearchIndexService, IndexCoverage>(s => s.CoverageAsync(Ct));
        Assert.Equal("gemini-embedding-2/768/task-prefix-v1", coverage.Space);
        Assert.Equal(coverage.ActiveProducts, coverage.Ready);
        Assert.True(coverage is { Complete: true, Pending: 0, Failed: 0, ReadyInOtherSpace: 0, StaleBuilder: 0 });
        Assert.Equal(_oracle.Products.Count(p => p.Active), coverage.ActiveProducts);
    }

    [Fact]
    public async Task Distances_are_exact_cosine_and_the_combined_set_equals_the_structured_set()
    {
        var vectors = _documents.Documents!.ToDictionary(d => d.ProductSlug!, d => d.Vector);
        foreach (var c in Cases().Where(c => c.Kind is "semantic" or "hybrid"))
        {
            var (preparation, combined, structured, _) = await RunAsync(c, limit: StructuredSearchService.MaxLimit);
            var query = _queries.Queries!.Single(q => q.Text == preparation.SemanticQueries[0].Text).Vector;

            // Filter-first: the same eligible products and counts as the structured route, whatever the vectors say.
            Assert.Equal(structured.Coverage.StructuredEligibleProducts, combined.Coverage.StructuredEligibleProducts);
            Assert.Equal(structured.Coverage.StructuredEligibleVariants, combined.Coverage.StructuredEligibleVariants);
            var expected = SearchOracle.Expect(_oracle, [Arguments(c).Branches[0].Must]);
            Assert.Equal(expected.Products, combined.Coverage.StructuredEligibleProducts);
            Assert.All(combined.Candidates, x => Assert.Contains(x.ProductSlug, expected.Eligible.Keys));
            Assert.True(combined.Coverage.SemanticIndexComplete, c.Id);

            // Exactness: the SQL distance equals an independent double-precision cosine over the stored vectors, and the
            // relevance order (no preferences here) is ascending distance with product id as the tie-breaker.
            foreach (var x in combined.Candidates)
                Assert.Equal(Cosine(query, vectors[x.ProductSlug]), x.Ranking.SemanticDistance!.Value, tolerance: 1e-5);
            var distances = combined.Candidates.Select(x => x.Ranking.SemanticDistance!.Value).ToList();
            Assert.Equal(distances.Order(), distances);
            // The top of the combined list is the global minimum over the WHOLE eligible set (not a truncated top-K).
            var globalBest = expected.Eligible.Keys.Min(slug => Cosine(query, vectors[slug]));
            Assert.Equal(globalBest, distances[0], tolerance: 1e-5);
        }
    }

    [Fact]
    public async Task Retrieval_baseline_on_the_eval_set_and_real_examples()
    {
        var report = new StringBuilder();
        var rows = new List<(EvalCase Case, double? Combined, double? Structured)>();
        var searchMs = new List<double>();
        foreach (var c in Cases())
        {
            var (preparation, combined, structured, ms) = await RunAsync(c);
            searchMs.Add(ms);
            rows.Add((c, PrecisionAt5(combined, c), PrecisionAt5(structured, c)));

            report.AppendLine(CultureInfo.InvariantCulture, $"» [{c.Id}/{c.Kind}] {c.Message}   (semantic text: \"{preparation.SemanticQueries[0].Text}\")");
            report.AppendLine(CultureInfo.InvariantCulture,
                $"  mode={combined.RetrievalMode} status={combined.Status} eligible={combined.Coverage.StructuredEligibleProducts} indexed={combined.Coverage.IndexedEligibleProducts} warnings=[{string.Join(", ", combined.Warnings)}] P@5 combined={PrecisionAt5(combined, c):0.0#} structured-order={PrecisionAt5(structured, c):0.0#} search={ms:0}ms");
            foreach (var (x, i) in combined.Candidates.Take(5).Select((x, i) => (x, i)))
            {
                var s = i < structured.Candidates.Count ? structured.Candidates[i] : null;
                var structuredAt = s is null ? "" : $"   | structured: {s.NameHe} [{s.PrimaryCategoryCode}]";
                var mark = c.RelevantCategories.Contains(x.PrimaryCategoryCode) ? " ✓" : "";
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"  {i + 1}. {x.NameHe} [{x.PrimaryCategoryCode}{mark}] d={x.Ranking.SemanticDistance:0.0000} {x.MatchClass} ₪{x.MatchingVariants[0].EffectivePrice}{structuredAt}");
            }

            // Similarity never upgrades a requirement: text requirements stay pending, structured ones keep their status.
            if (c.Kind == "text")
            {
                Assert.Equal(SearchStatuses.InsufficientEvidence, combined.Status);
                Assert.All(combined.Candidates, x => Assert.Equal(MatchClasses.TextPending, x.MatchClass));
                Assert.DoesNotContain(combined.Candidates.SelectMany(x => x.RequirementMatches), m => m.RequirementId == "b1r2" && m.Status != TruthStatuses.Pending);
            }
            else Assert.Equal(SearchStatuses.Success, combined.Status);
        }

        double Mean(string kind, bool combined) => rows.Where(r => r.Case.Kind == kind).Average(r => (combined ? r.Combined : r.Structured) ?? 0);
        var summary = FormattableString.Invariant(
            $"precision@5 (weak category label): semantic combined={Mean("semantic", true):0.00} vs structured-order={Mean("semantic", false):0.00}; hybrid combined={Mean("hybrid", true):0.00} vs structured-order={Mean("hybrid", false):0.00}; in-process search p50={searchMs.Order().ElementAt(searchMs.Count / 2):0}ms max={searchMs.Max():0}ms");
        report.Insert(0, summary + Environment.NewLine + Environment.NewLine);
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        await WriteReportAsync(report.ToString());

        // Regression floors under the first measured run (semantic 0.92, hybrid 0.72; docs/PROGRESS.md G3). Not quality claims.
        // No "hybrid beats structured order" assertion: the structured order is by product id, and the catalog was imported
        // grouped by category, so that order is not a neutral baseline for a category label.
        Assert.True(Mean("semantic", true) >= 0.80, summary);
        Assert.True(Mean("hybrid", true) >= 0.60, summary);
        Assert.True(Mean("semantic", true) > Mean("semantic", false), summary);
    }

    private static async Task WriteReportAsync(string text)
    {
        for (var dir = new FileInfo(SourceFile()).Directory; dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Shopping.slnx")))
            {
                Directory.CreateDirectory(Path.Combine(dir.FullName, "TestResults"));
                await File.WriteAllTextAsync(Path.Combine(dir.FullName, "TestResults", "semantic-examples.txt"), text, Ct);
                return;
            }
    }

    private static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
}
