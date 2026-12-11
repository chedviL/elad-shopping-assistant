using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;
using Shopping.Application.Common;
using Shopping.Application.Search;
using Shopping.Application.Search.Structured;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Search;

/// <summary>
/// G3 on real PostgreSQL + pgvector with the real R2.2 catalog (its own database, so index state never leaks into the G2
/// tests), using SYNTHETIC vectors with known angles: the expected cosine distances and orders are computed here
/// independently. Covers filter-first retrieval, exact cosine order, missing vectors, provider failure, space and version
/// mismatches, preference + similarity composition, explicit sort precedence and pending text requirements.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class SemanticSearchTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Space = "gemini-embedding-2/768/task-prefix-v1";
    private const string Query = "נוח להליכה ארוכה";
    private CatalogDatabase _db = null!;
    private string _category = null!;

    public async ValueTask InitializeAsync()
    {
        (_db, var oracle) = await R22Catalog.LoadAsync(postgres, "r22_semantic");
        // A leaf category with a handful of public products, found from the release data (not hand-picked).
        _category = oracle.Products.Where(oracle.IsPublic).GroupBy(p => p.Primary)
            .Where(g => g.Count() is >= 6 and <= 16 && !oracle.Categories.Values.Any(c => c.Parent == g.Key))
            .OrderBy(g => g.Key, StringComparer.Ordinal).First().Key;
        await ResetVectorsAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // ------------------------------------------------------------------------------------------------ helpers

    private sealed record Doc(long ProductId, string Slug, string Hash, string Builder, string Status, string? Space);

    /// <summary>Read-only view of the documents (the test inspects; every write goes through SearchIndexService).</summary>
    private async Task<Dictionary<string, Doc>> DocsAsync()
    {
        await using var connection = new NpgsqlConnection(_db.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT d.product_id, p.slug, d.content_hash, d.builder_version, d.index_status, d.embedding_model
            FROM product_search_documents d JOIN products p ON p.id = d.product_id
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var docs = new Dictionary<string, Doc>();
        while (await reader.ReadAsync(Ct))
            docs[reader.GetString(1)] = new Doc(reader.GetInt64(0), reader.GetString(1), reader.GetString(2).Trim(), reader.GetString(3),
                reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5));
        return docs;
    }

    /// <summary>Clears every stored vector through the guarded service (marking failed discards the embedding).</summary>
    private async Task ResetVectorsAsync()
    {
        foreach (var doc in (await DocsAsync()).Values.Where(d => d.Status == "ready"))
            await _db.RunAsync<SearchIndexService>(s => s.MarkFailedAsync(doc.ProductId, new IndexFailureRequest(doc.Hash, doc.Builder, "test_reset"), Ct));
    }

    private async Task AssignAsync(IReadOnlyDictionary<string, float[]> vectors)
    {
        var docs = await DocsAsync();
        foreach (var (slug, vector) in vectors)
        {
            var doc = docs[slug];
            await _db.RunAsync<SearchIndexService>(s => s.SaveAsync(doc.ProductId,
                new IndexEmbeddingRequest(doc.Hash, doc.Builder, "gemini-embedding-2", 768, "task-prefix-v1", vector), Ct));
        }
    }

    /// <summary>Unit vector at angle θ from the query axis e0 in the (e0, e1) plane: cosine distance = 1 − cos θ.</summary>
    private static float[] Angle(double theta)
    {
        var v = new float[768];
        v[0] = (float)Math.Cos(theta);
        v[1] = (float)Math.Sin(theta);
        return v;
    }

    private static readonly float[] QueryVector = Angle(0);

    private static WireClause C(string field, string op, params string[] values) => new(field, op, values, "מקור");

    private static SearchToolRequest Request(SearchArguments arguments, IReadOnlyList<QueryEmbedding>? vectors = null, int limit = StructuredSearchService.MaxLimit) =>
        new("1.0", "req-g3", "tc-g3", "m1", null, null, arguments, null, null, limit, vectors);

    private Task<SearchPreparation> PrepareAsync(SearchArguments arguments) =>
        _db.RunAsync<StructuredSearchService, SearchPreparation>(s => s.PrepareAsync(Request(arguments), Ct));

    /// <summary>The real flow: prepare → (vector for the returned query key) → search.</summary>
    private async Task<SearchToolResult> SearchAsync(SearchArguments arguments, float[]? query = null, int limit = StructuredSearchService.MaxLimit)
    {
        IReadOnlyList<QueryEmbedding>? vectors = null;
        if (query is not null)
        {
            var preparation = await PrepareAsync(arguments);
            var key = Assert.Single(preparation.SemanticQueries).QueryKey;
            vectors = [new QueryEmbedding(key, "gemini-embedding-2", 768, "task-prefix-v1", query)];
        }
        return await _db.RunAsync<StructuredSearchService, SearchToolResult>(s => s.SearchAsync(Request(arguments, vectors, limit), Ct));
    }

    private SearchArguments Filtered(string? semantic = Query, IReadOnlyList<WireClause>? preferences = null, WireOptions? options = null, params WireClause[] extra) =>
        new([new WireBranch([C("category", "eq", _category), .. extra])], preferences, semantic, options);

    /// <summary>The eligible products of the test category according to the structured route (no vectors involved).</summary>
    private async Task<List<string>> EligibleAsync()
    {
        var structured = await SearchAsync(Filtered(semantic: null));
        Assert.Equal(RetrievalModes.Structured, structured.RetrievalMode);
        Assert.True(structured.Coverage.StructuredEligibleProducts is >= 4 and <= StructuredSearchService.MaxLimit,
            $"precondition: 4..24 eligible products in {_category}, got {structured.Coverage.StructuredEligibleProducts}");
        return structured.Candidates.Select(c => c.ProductSlug).ToList();
    }

    // ------------------------------------------------------------------------------------------------ tests

    [Fact]
    public async Task Mandatory_filters_apply_before_similarity_and_the_order_is_exact_cosine()
    {
        var eligible = await EligibleAsync();
        var docs = await DocsAsync();
        // Adversarial: products OUTSIDE the filter get the query vector itself (distance 0); eligible ones are farther away.
        var outsiders = docs.Keys.Where(s => !eligible.Contains(s)).Take(40).ToList();
        var vectors = outsiders.ToDictionary(s => s, _ => Angle(0));
        var angles = eligible.Select((slug, i) => (slug, theta: 0.2 + 0.1 * ((i * 7) % eligible.Count))).ToList(); // shuffled, distinct
        foreach (var (slug, theta) in angles) vectors[slug] = Angle(theta);
        await AssignAsync(vectors);

        var result = await SearchAsync(Filtered(), QueryVector);

        Assert.Equal(RetrievalModes.Hybrid, result.RetrievalMode);
        Assert.Equal(SearchStatuses.Success, result.Status);
        Assert.Equal(eligible.Order(), result.Candidates.Select(c => c.ProductSlug).Order());     // same set as structured; no outsider
        Assert.DoesNotContain(result.Candidates, c => outsiders.Contains(c.ProductSlug));
        var expectedOrder = angles.OrderBy(a => a.theta).Select(a => a.slug).ToList();
        Assert.Equal(expectedOrder, result.Candidates.Select(c => c.ProductSlug));
        foreach (var c in result.Candidates)
        {
            var theta = angles.Single(a => a.slug == c.ProductSlug).theta;
            Assert.Equal(1 - Math.Cos(theta), c.Ranking.SemanticDistance!.Value, 5);
            Assert.Equal(SemanticStatuses.Ranked, c.Ranking.SemanticStatus);
            Assert.Equal("semantic", c.Ranking.Basis);
            Assert.Equal(c.Ranking.SemanticComponent, c.Ranking.Score);        // no preferences → score = S
            Assert.Null(c.Ranking.PreferenceComponent);
        }
        Assert.Equal(1.0, result.Candidates[0].Ranking.SemanticComponent);
        Assert.Equal(0.0, result.Candidates[^1].Ranking.SemanticComponent);
        Assert.True(result.Coverage is { SemanticRequested: true, SemanticAvailable: true, SemanticIndexComplete: true });
        Assert.Equal(eligible.Count, result.Coverage.IndexedEligibleProducts);
        // Similarity orders; it proves nothing: every requirement status is still the structured one.
        Assert.All(result.Candidates.SelectMany(c => c.RequirementMatches), m => Assert.Equal(TruthStatuses.Verified, m.Status));
    }

    [Fact]
    public async Task Products_without_a_vector_are_kept_apart_never_scored_and_coverage_says_so()
    {
        var eligible = await EligibleAsync();
        var withVector = eligible.Where((_, i) => i % 2 == 0).ToList();
        await AssignAsync(withVector.Select((s, i) => (s, i)).ToDictionary(x => x.s, x => Angle(0.1 + 0.2 * x.i)));

        var result = await SearchAsync(Filtered(), QueryVector);

        var ranked = result.Candidates.TakeWhile(c => c.Ranking.SemanticStatus == SemanticStatuses.Ranked).ToList();
        var rest = result.Candidates.Skip(ranked.Count).ToList();
        Assert.Equal(withVector, ranked.Select(c => c.ProductSlug));
        Assert.All(rest, c => Assert.True(c.Ranking is { SemanticStatus: SemanticStatuses.Unindexed, SemanticDistance: null, SemanticComponent: null, Score: null }));
        Assert.Equal(rest.Select(c => long.Parse(c.ProductId, CultureInfo.InvariantCulture)).Order(), rest.Select(c => long.Parse(c.ProductId, CultureInfo.InvariantCulture)));
        Assert.Equal(eligible.Count, result.Candidates.Count);                 // unindexed products are still eligible results
        Assert.Equal(withVector.Count, result.Coverage.IndexedEligibleProducts);
        Assert.False(result.Coverage.SemanticIndexComplete);
        Assert.Contains("semantic_index_incomplete", result.Warnings);
    }

    [Fact]
    public async Task Without_a_query_vector_the_structured_result_stands_and_open_discovery_is_reported_incomplete()
    {
        var structured = await SearchAsync(Filtered(semantic: null));
        var hybridNoVector = await SearchAsync(Filtered());

        Assert.Equal(RetrievalModes.Hybrid, hybridNoVector.RetrievalMode);
        Assert.Equal(structured.Status, hybridNoVector.Status);
        Assert.Equal(structured.Candidates.Select(c => c.ProductSlug), hybridNoVector.Candidates.Select(c => c.ProductSlug));
        Assert.Contains("semantic_unavailable", hybridNoVector.Warnings);
        Assert.True(hybridNoVector.Coverage is { SemanticRequested: true, SemanticAvailable: false, IndexedEligibleProducts: null, SemanticIndexComplete: null });
        Assert.All(hybridNoVector.Candidates, c => Assert.Equal(SemanticStatuses.Unavailable, c.Ranking.SemanticStatus));

        // Open discovery (no structured basis) without similarity: no arbitrary list presented as relevant.
        var open = new SearchArguments([new WireBranch([])], SemanticQuery: "מתנה לחובב טיולים");
        var degraded = await SearchAsync(open);
        Assert.Equal(RetrievalModes.Semantic, degraded.RetrievalMode);
        Assert.Equal(SearchStatuses.IncompleteSearch, degraded.Status);
        Assert.Empty(degraded.Candidates);
        Assert.True(degraded.Coverage.StructuredEligibleProducts > 0); // the products exist; we just cannot rank them honestly

        // With vectors, open discovery ranks every public in-stock product by similarity (here: one known closest).
        var docs = await DocsAsync();
        var target = (await SearchAsync(Filtered(semantic: null))).Candidates[0].ProductSlug;
        await AssignAsync(new Dictionary<string, float[]> { [target] = Angle(0), [docs.Keys.First(k => k != target)] = Angle(1.0) });
        var ranked = await SearchAsync(open, QueryVector, limit: 5);
        Assert.Equal(SearchStatuses.Success, ranked.Status);
        Assert.Equal(target, ranked.Candidates[0].ProductSlug);
        Assert.False(ranked.Coverage.SemanticIndexComplete);
    }

    [Fact]
    public async Task Vectors_from_another_space_or_document_version_and_misbound_query_vectors_are_rejected()
    {
        var doc = (await DocsAsync()).Values.First();
        var conflict = await Assert.ThrowsAsync<ConflictException>(() => _db.RunAsync<SearchIndexService>(s => s.SaveAsync(doc.ProductId,
            new IndexEmbeddingRequest(doc.Hash, doc.Builder, "gemini-embedding-2", 768, "task-type-v1", Angle(0)), Ct)));
        Assert.Equal("embedding_space_mismatch", conflict.Code);
        var stale = await Assert.ThrowsAsync<ConflictException>(() => _db.RunAsync<SearchIndexService>(s => s.SaveAsync(doc.ProductId,
            new IndexEmbeddingRequest(new string('a', 64), doc.Builder, "gemini-embedding-2", 768, "task-prefix-v1", Angle(0)), Ct)));
        Assert.Equal("stale_index_result", stale.Code);
        var oldBuilder = await Assert.ThrowsAsync<ConflictException>(() => _db.RunAsync<SearchIndexService>(s => s.SaveAsync(doc.ProductId,
            new IndexEmbeddingRequest(doc.Hash, "catalog-doc-v1", "gemini-embedding-2", 768, "task-prefix-v1", Angle(0)), Ct)));
        Assert.Equal("stale_index_result", oldBuilder.Code);

        var preparation = await PrepareAsync(Filtered());
        var key = Assert.Single(preparation.SemanticQueries).QueryKey;
        Task<SearchToolResult> With(QueryEmbedding e, SearchArguments? args = null) =>
            _db.RunAsync<StructuredSearchService, SearchToolResult>(s => s.SearchAsync(Request(args ?? Filtered(), [e]), Ct));

        Assert.Equal("embedding_space_mismatch", (await Assert.ThrowsAsync<ConflictException>(() =>
            With(new QueryEmbedding(key, "gemini-embedding-2", 768, "task-type-v1", QueryVector)))).Code);
        Assert.Equal("query_embedding_mismatch", (await Assert.ThrowsAsync<UnprocessableRequestException>(() =>
            With(new QueryEmbedding(SemanticNeed.QueryKey("משהו אחר"), "gemini-embedding-2", 768, "task-prefix-v1", QueryVector)))).Code);
        Assert.Equal("invalid_vector", (await Assert.ThrowsAsync<UnprocessableRequestException>(() =>
            With(new QueryEmbedding(key, "gemini-embedding-2", 768, "task-prefix-v1", new float[768])))).Code);
        Assert.Equal("invalid_dimensions", (await Assert.ThrowsAsync<UnprocessableRequestException>(() =>
            With(new QueryEmbedding(key, "gemini-embedding-2", 768, "task-prefix-v1", new float[12])))).Code);
        Assert.Equal("unexpected_query_embedding", (await Assert.ThrowsAsync<UnprocessableRequestException>(() =>
            With(new QueryEmbedding(key, "gemini-embedding-2", 768, "task-prefix-v1", QueryVector), Filtered(semantic: null)))).Code);
    }

    [Fact]
    public async Task Preferences_and_similarity_combine_as_0_65_S_plus_0_35_P_and_an_explicit_sort_stays_primary()
    {
        var eligible = await EligibleAsync();
        var angles = eligible.Select((slug, i) => (slug, theta: 0.1 + 0.15 * i)).ToDictionary(x => x.slug, x => x.theta);
        await AssignAsync(angles.ToDictionary(a => a.Key, a => Angle(a.Value)));

        WireClause[] cheaper = [new("effective_price", "lower", [], "זול")];
        var result = await SearchAsync(Filtered(preferences: cheaper), QueryVector);

        // Independent recomputation from the returned representative prices and the known angles.
        var price = result.Candidates.ToDictionary(c => c.ProductSlug, c => decimal.Parse(c.MatchingVariants[0].EffectivePrice, CultureInfo.InvariantCulture));
        var (min, max) = (price.Values.Min(), price.Values.Max());
        var byDistance = angles.OrderBy(a => a.Value).Select(a => a.Key).ToList();
        double S(string slug) => 1 - (double)byDistance.IndexOf(slug) / (byDistance.Count - 1);
        double P(string slug) => max == min ? 1 : (double)((max - price[slug]) / (max - min));
        var expected = eligible.OrderByDescending(s => 0.65 * S(s) + 0.35 * P(s)).ThenByDescending(P)
            .ThenBy(s => long.Parse(result.Candidates.Single(c => c.ProductSlug == s).ProductId, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(expected, result.Candidates.Select(c => c.ProductSlug));
        foreach (var c in result.Candidates)
        {
            Assert.Equal("semantic+preferences", c.Ranking.Basis);
            Assert.Equal(S(c.ProductSlug), c.Ranking.SemanticComponent!.Value, 5);
            Assert.Equal(P(c.ProductSlug), c.Ranking.PreferenceComponent!.Value, 5);
            Assert.Equal(0.65 * S(c.ProductSlug) + 0.35 * P(c.ProductSlug), c.Ranking.Score!.Value, 5);
        }

        // "הכי זול" + a semantic wish: price decides, similarity only breaks ties.
        var cheapest = await SearchAsync(Filtered(options: new WireOptions("price_asc")), QueryVector);
        var prices = cheapest.Candidates.Select(c => decimal.Parse(c.MatchingVariants[0].EffectivePrice, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(prices.Order(), prices);
        Assert.All(cheapest.Candidates, c => Assert.Equal("price_asc", c.Ranking.Basis));
    }

    [Fact]
    public async Task A_hard_text_requirement_orders_candidates_for_review_but_is_never_presented_as_met()
    {
        var eligible = await EligibleAsync();
        await AssignAsync(eligible.Select((s, i) => (s, i)).ToDictionary(x => x.s, x => Angle(0.1 + 0.1 * x.i)));
        var arguments = Filtered(semantic: null, extra: C("text", "match_text", "מתאים לריצה על אספלט"));

        var preparation = await PrepareAsync(arguments);
        var query = Assert.Single(preparation.SemanticQueries);
        Assert.Equal(("מתאים לריצה על אספלט", "text_requirements"), (query.Text, query.Source));
        Assert.Equal(RetrievalModes.Hybrid, preparation.RetrievalMode);

        var result = await SearchAsync(arguments, QueryVector);
        Assert.Equal(SearchStatuses.InsufficientEvidence, result.Status);          // nothing is fully verified yet
        Assert.False(result.Coverage.TextAssessmentComplete);
        Assert.Contains("text_requirements_not_assessed", result.Warnings);
        Assert.Equal(eligible.Count, result.Candidates.Count);
        Assert.All(result.Candidates, c => Assert.Equal(MatchClasses.TextPending, c.MatchClass));
        var textMatches = result.Candidates.SelectMany(c => c.RequirementMatches).Where(m => m.RequirementId == "b1r2").ToList();
        Assert.Equal(eligible.Count, textMatches.Count);
        Assert.All(textMatches, m => Assert.Equal(TruthStatuses.Pending, m.Status));
        Assert.Equal(eligible.Take(eligible.Count), result.Candidates.Select(c => c.ProductSlug)); // angles follow eligible order
    }

    [Fact]
    public async Task Index_endpoints_and_prepare_speak_the_wire_contract_over_http()
    {
        using var client = _db.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiFactory.ToolsToken);

        var wrongSpace = await client.GetAsync("/internal/index/documents?model=gemini-embedding-2&dimensions=768&profile=other&limit=5", Ct);
        Assert.Equal(HttpStatusCode.Conflict, wrongSpace.StatusCode);
        var pending = JsonNode.Parse(await client.GetStringAsync("/internal/index/documents?model=gemini-embedding-2&dimensions=768&profile=task-prefix-v1&limit=5", Ct))!;
        Assert.Equal(Space, pending["space"]!.GetValue<string>());
        var first = pending["documents"]!.AsArray()[0]!;
        Assert.False(string.IsNullOrWhiteSpace(first["text"]!.GetValue<string>()));
        var id = first["productId"]!.GetValue<long>();
        var hash = first["contentHash"]!.GetValue<string>();
        var builder = first["builderVersion"]!.GetValue<string>();

        var badDims = await client.PutAsJsonAsync($"/internal/index/documents/{id}/embedding",
            new { contentHash = hash, builderVersion = builder, model = "gemini-embedding-2", dimensions = 768, profile = "task-prefix-v1", embedding = new float[5] }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, badDims.StatusCode);
        var ok = await client.PutAsJsonAsync($"/internal/index/documents/{id}/embedding",
            new { contentHash = hash, builderVersion = builder, model = "gemini-embedding-2", dimensions = 768, profile = "task-prefix-v1", embedding = Angle(0.3) }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);

        var coverage = JsonNode.Parse(await client.GetStringAsync("/internal/index/coverage", Ct))!;
        Assert.Equal(Space, coverage["space"]!.GetValue<string>());
        Assert.True(coverage["ready"]!.GetValue<int>() >= 1);
        Assert.Equal(coverage["activeProducts"]!.GetValue<int>(),
            coverage["ready"]!.GetValue<int>() + coverage["pending"]!.GetValue<int>() + coverage["failed"]!.GetValue<int>()
            + coverage["readyInOtherSpace"]!.GetValue<int>() + coverage["staleBuilder"]!.GetValue<int>());

        var prepare = await client.PostAsJsonAsync("/internal/tools/search/prepare", new
        {
            contractVersion = "1.0", requestId = "r", toolCallId = "t", originalMessageId = "m1", originalMessage = "סניקרס נוחות להליכה ארוכה",
            search = new { branches = new[] { new { must = new[] { new { field = "category", @operator = "eq", values = new[] { "sneakers" }, sourceText = "סניקרס" } } } }, semanticQuery = "נוחות להליכה ארוכה" },
        }, Ct);
        var body = JsonNode.Parse(await prepare.Content.ReadAsStringAsync(Ct))!;
        Assert.True(prepare.StatusCode == HttpStatusCode.OK, body.ToJsonString());
        Assert.Equal("hybrid_structured_semantic", body["retrievalMode"]!.GetValue<string>());
        Assert.Equal("נוחות להליכה ארוכה", body["semanticQueries"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("task-prefix-v1", body["embeddingSpace"]!["profile"]!.GetValue<string>());
    }
}
