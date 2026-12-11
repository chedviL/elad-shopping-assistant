using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Shopping.Application.Catalog;
using Shopping.Domain.Attributes;
using Shopping.Tests.Integration.Infrastructure;
using Shopping.Tests.Integration.Search;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Evaluation;

/// <summary>
/// Request executor for the independent evaluation suite (evaluation/ at the repo root). It is NOT a test with assertions
/// and holds no expected results: it sends prepared tool requests through the real HTTP pipeline (service-token auth,
/// model binding, validation, controller, service, PostgreSQL) against the real R2.2 catalog in a throwaway Testcontainers
/// database, and writes the raw responses for the Python scorer. Skipped unless EVAL_IO_DIR points at a prepared run.
///
/// Complete-set retrieval: the tool returns at most 24 products and 6 SKUs per product (exact counts in coverage). When a
/// response is incomplete, the same request is re-sent with one extra partition clause per branch — product_slug in
/// [≤20 slugs] over ALL catalog products, then sku in [≤6 SKUs of each truncated product, ≤3 products per request]. The
/// partitions come from the catalog file, never from expected results; the scorer checks they add up to the full counts.
///
/// G5 additions (still no expected results here):
///  - <c>resolveFrom</c>: a get-products call takes its resolvedReferences from the candidates of an EARLIER response of the
///    same plan, by displayed position (the system's own order), as the chat layer would after showing those products;
///  - <c>finalize</c>: a finalize request built from an earlier search response (its effectiveArguments and the live ids of
///    the named SKUs, values as the model saw them, typed predicates over those values);
///  - <c>mutation</c> / <c>restore</c>: a catalog change applied between the search and the finalize call through the
///    Application services (ProductService: one transaction, the same rules as any catalog write), on this throwaway
///    database only, then restored; a control finalize after the restore proves the database is back to R2.2.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class EvaluationExecutor(PostgresFixture postgres)
{
    private static readonly JsonSerializerOptions OneLine = new() { WriteIndented = false };

    [Fact]
    public async Task Execute_prepared_evaluation_requests()
    {
        var io = Environment.GetEnvironmentVariable("EVAL_IO_DIR");
        if (string.IsNullOrWhiteSpace(io) || !File.Exists(Path.Combine(io, "requests.json")))
            Assert.Skip("EVAL_IO_DIR is not set to a prepared evaluation run (see evaluation/README.md).");

        var plan = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(io, "requests.json"), Ct))!.AsObject();
        var token = (string?)plan["token"] ?? ApiFactory.ToolsToken;
        var productPartitions = plan["productPartitions"]!.AsArray().Select(a => a!.AsArray().Select(s => (string)s!).ToArray()).ToList();
        var skuPartitions = plan["skuPartitions"]!.AsObject().ToDictionary(
            kv => kv.Key, kv => kv.Value!.AsArray().Select(a => a!.AsArray().Select(s => (string)s!).ToArray()).ToList());

        var (db, _) = await R22Catalog.LoadAsync(postgres);
        using var client = db.Factory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var outPath = Path.Combine(io, "responses.jsonl");
        await using var writer = new StreamWriter(outPath, append: false, new UTF8Encoding(false));
        var started = DateTimeOffset.UtcNow;
        var count = 0;
        var keep = plan["calls"]!.AsArray()
            .SelectMany(c => new[] { (string?)c!["resolveFrom"]?["call"], (string?)c["finalize"]?["searchFrom"] })
            .Where(x => x is not null).ToHashSet(StringComparer.Ordinal);
        var kept = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var call in plan["calls"]!.AsArray())
        {
            var id = (string)call!["id"]!;
            var path = (string)call["path"]!;
            var body = call["body"]?.DeepClone() ?? new JsonObject();
            JsonObject record;
            var prepared = Prepare(call, body, kept);
            if (prepared is not null)
            {
                record = new JsonObject { ["id"] = id, ["status"] = 0, ["error"] = "eval-prepare: " + prepared };
            }
            else if (call["mutation"] is JsonObject mutation)
            {
                var applied = await Mutate(db.Factory.Services, mutation);
                record = applied is null ? await Send(client, path, body, id) : new JsonObject { ["id"] = id, ["status"] = 0, ["error"] = "mutation: " + applied };
                record["mutation"] = new JsonObject { ["applied"] = applied is null, ["detail"] = applied };
                var restored = await Mutate(db.Factory.Services, call["restore"]!.AsObject());
                record["restored"] = restored is null;
                if (restored is null)
                {
                    var control = await Send(client, path, body, id + "#control");
                    record["control"] = control["body"]?.DeepClone();
                    record["controlStatus"] = control["status"]?.DeepClone();
                }
                else record["restoreError"] = restored;
            }
            else if ((bool?)call["noAuth"] == true)
            {
                using var anonymous = db.Factory.CreateClient();
                anonymous.Timeout = TimeSpan.FromSeconds(30);
                record = await Send(anonymous, path, body, id);
            }
            else
            {
                record = await Send(client, path, body, id);
            }
            record["sent"] = body.DeepClone();
            if (keep.Contains(id) && (int)record["status"]! == 200) kept[id] = record["body"]!.DeepClone();
            if ((bool?)call["complete"] == true && (int)record["status"]! == 200)
                record["partitions"] = await Partitions(client, path, body, id, record["body"]!, productPartitions, skuPartitions);
            await writer.WriteLineAsync(record.ToJsonString(OneLine));
            count++;
        }
        await File.WriteAllTextAsync(Path.Combine(io, "execution.json"), new JsonObject
        {
            ["startedAt"] = started.ToString("O"),
            ["finishedAt"] = DateTimeOffset.UtcNow.ToString("O"),
            ["calls"] = count,
            ["catalog"] = "R2.2 via CatalogImportService into a Testcontainers database (pgvector/pgvector:1.0.0-pg17)",
            ["transport"] = "in-process ASP.NET Core TestServer over HTTP pipeline (WebApplicationFactory)",
        }.ToJsonString(OneLine), Ct);
    }

    private static async Task<JsonArray> Partitions(HttpClient client, string path, JsonNode body, string id, JsonNode baseBody,
        List<string[]> productPartitions, Dictionary<string, List<string[]>> skuPartitions)
    {
        var result = new JsonArray();
        var candidates = new List<JsonNode>();
        if ((bool?)baseBody["coverage"]?["hasMoreEligibleCandidates"] == true)
        {
            for (var i = 0; i < productPartitions.Count; i++)
            {
                var r = await Send(client, path, WithClauses(body, baseBody, Clause("product_slug", "in", productPartitions[i])), $"{id}#p{i}");
                r["partition"] = new JsonObject { ["kind"] = "products", ["index"] = i };
                if ((int)r["status"]! == 200) candidates.AddRange(r["body"]!["candidates"]!.AsArray().Select(c => c!));
                result.Add(Compact(r));
            }
        }
        else
        {
            candidates.AddRange(baseBody["candidates"]!.AsArray().Select(c => c!));
        }

        // SKU partitions for truncated products, packed: chunks (≤6 SKUs of ONE product) of DIFFERENT products share one
        // request while the sku list stays ≤ 20 values, so no product can exceed the 6-SKU display limit in that request.
        var chunks = candidates.Where(c => (bool?)c["matchingVariantsTruncated"] == true)
            .Select(c => (string)c["productSlug"]!).Distinct(StringComparer.Ordinal)
            .SelectMany(slug => (skuPartitions.TryGetValue(slug, out var list) ? list : []).Select(chunk => (Slug: slug, Skus: chunk)))
            .ToList();
        var batches = new List<List<(string Slug, string[] Skus)>>();
        foreach (var chunk in chunks)
        {
            var batch = batches.FirstOrDefault(b => b.Sum(x => x.Skus.Length) + chunk.Skus.Length <= MaxValues && b.All(x => x.Slug != chunk.Slug));
            if (batch is null) batches.Add(batch = []);
            batch.Add(chunk);
        }
        for (var i = 0; i < batches.Count; i++)
        {
            var r = await Send(client, path, WithClauses(body, baseBody, Clause("sku", "in", batches[i].SelectMany(x => x.Skus).ToArray())), $"{id}#s{i}");
            r["partition"] = new JsonObject
            {
                ["kind"] = "skus", ["index"] = i,
                ["products"] = new JsonArray(batches[i].Select(x => (JsonNode)JsonValue.Create(x.Slug)!).ToArray()),
            };
            result.Add(Compact(r));
        }
        return result;
    }

    private const int MaxValues = 20; // IntentNormalizer.MaxValues

    /// <summary>Fills a call body from earlier responses (displayed references, finalize items). Returns an error or null.</summary>
    private static string? Prepare(JsonNode call, JsonNode body, Dictionary<string, JsonNode> kept)
    {
        if (call["resolveFrom"] is JsonObject from)
        {
            if (!kept.TryGetValue((string)from["call"]!, out var earlier)) return "earlier response missing: " + from["call"];
            var candidates = earlier["candidates"]!.AsArray();
            var refs = new JsonArray();
            foreach (var pos in from["positions"]!.AsArray().Select(p => (int)p!))
            {
                if (pos < 1 || pos > candidates.Count) return $"position {pos} not displayed ({candidates.Count} shown)";
                var c = candidates[pos - 1]!;
                refs.Add(new JsonObject
                {
                    ["productId"] = c["productId"]!.DeepClone(), ["variantId"] = c["representativeVariantId"]?.DeepClone(),
                    ["sourceMessageId"] = (string?)from["call"], ["position"] = pos, ["origin"] = "presented",
                });
            }
            body["resolvedReferences"] = refs;
        }
        if (call["finalize"] is JsonObject fin)
        {
            if (!kept.TryGetValue((string)fin["searchFrom"]!, out var search)) return "earlier search missing: " + fin["searchFrom"];
            var variants = search["candidates"]!.AsArray()
                .SelectMany(c => c!["matchingVariants"]!.AsArray().Select(v => (Product: c, Variant: v!)))
                .ToDictionary(x => (string)x.Variant["sku"]!, x => x, StringComparer.Ordinal);
            var items = new JsonArray();
            var values = new JsonArray();
            foreach (var (sku, i) in fin["items"]!.AsArray().Select((x, i) => ((string)x!, i)))
            {
                if (!variants.TryGetValue(sku, out var hit)) return $"SKU {sku} not in the earlier search result";
                var productId = hit.Product["productId"]!.DeepClone();
                var variantId = hit.Variant["variantId"]!.DeepClone();
                var r = $"c{i + 1}";
                items.Add(new JsonObject { ["ref"] = r, ["productId"] = productId, ["variantId"] = variantId });
                values.Add(new JsonObject { ["ref"] = $"{r}.v1.price", ["productId"] = productId.DeepClone(), ["variantId"] = variantId.DeepClone(), ["field"] = "effective_price", ["expected"] = hit.Variant["effectivePrice"]!.DeepClone() });
                values.Add(new JsonObject { ["ref"] = $"{r}.v1.regularPrice", ["productId"] = productId.DeepClone(), ["variantId"] = variantId.DeepClone(), ["field"] = "regular_price", ["expected"] = hit.Variant["price"]!.DeepClone() });
                values.Add(new JsonObject { ["ref"] = $"{r}.v1.stock", ["productId"] = productId.DeepClone(), ["variantId"] = variantId.DeepClone(), ["field"] = "stock_quantity", ["expected"] = hit.Variant["stockQuantity"]!.ToString() });
            }
            body["contractVersion"] = "1.0";
            body["schemaVersion"] = search["schemaVersion"]!.DeepClone();
            body["search"] = (bool?)fin["withSearch"] == false ? null : search["effectiveArguments"]!.DeepClone();
            body["items"] = (bool?)fin["withItems"] == false ? new JsonArray() : items;
            body["values"] = values;
            body["predicates"] = fin["predicates"]?.DeepClone() ?? new JsonArray();
        }
        return null;
    }

    /// <summary>Applies one catalog change through ProductService (throwaway database only). Returns an error or null.</summary>
    private static async Task<string?> Mutate(IServiceProvider services, JsonObject m)
    {
        using var scope = services.CreateScope();
        var products = scope.ServiceProvider.GetRequiredService<ProductService>();
        var store = scope.ServiceProvider.GetRequiredService<ICatalogStore>();
        var sku = (string)m["sku"]!;
        try
        {
            var product = await store.FindProductBySkuAsync(sku, Ct) ?? throw new InvalidOperationException("SKU not found");
            var variant = product.GetVariant(sku);
            switch ((string)m["field"]!)
            {
                case "stockQuantity": await products.SetVariantStockAsync(sku, (int)m["value"]!, Ct); break;
                case "salePrice":
                    await products.UpdateVariantPricingAsync(sku, variant.Price, m["value"] is null ? null : decimal.Parse((string)m["value"]!, System.Globalization.CultureInfo.InvariantCulture), Ct); break;
                case "price":
                    await products.UpdateVariantPricingAsync(sku, decimal.Parse((string)m["value"]!, System.Globalization.CultureInfo.InvariantCulture), variant.SalePrice, Ct); break;
                case "isActive": await products.SetVariantActiveAsync(sku, (bool)m["value"]!, Ct); break;
                case "product.isActive":
                    if ((bool)m["value"]!) await products.PublishAsync(product.Slug, Ct); else await products.UnpublishAsync(product.Slug, Ct);
                    break;
                case var f when f.StartsWith("product.attributes.", StringComparison.Ordinal):
                    var key = f["product.attributes.".Length..];
                    await products.SetAttributesAsync(product.Slug, product.Attributes.With(key, AttributeValue.Of((string)m["value"]!)), Ct); break;
                default: return "unsupported mutation field " + m["field"];
            }
            return null;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return e.GetType().Name + ": " + e.Message;
        }
    }

    private static async Task<JsonObject> Send(HttpClient client, string path, JsonNode body, string requestId)
    {
        var payload = body.DeepClone();
        payload["requestId"] = Truncate(requestId);
        if (!path.EndsWith("/finalize", StringComparison.Ordinal)) payload["toolCallId"] = Truncate(requestId); // FinalizeRequest has no toolCallId
        var watch = Stopwatch.StartNew();
        try
        {
            using var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(path, content, Ct);
            var text = await response.Content.ReadAsStringAsync(Ct);
            watch.Stop();
            JsonNode? parsed;
            try { parsed = JsonNode.Parse(text); } catch (JsonException) { parsed = JsonValue.Create(text); }
            return new JsonObject { ["id"] = requestId, ["status"] = (int)response.StatusCode, ["elapsedMs"] = watch.Elapsed.TotalMilliseconds, ["body"] = parsed };
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return new JsonObject { ["id"] = requestId, ["status"] = 0, ["elapsedMs"] = watch.Elapsed.TotalMilliseconds, ["error"] = e.GetType().Name + ": " + e.Message };
        }
    }

    // requestId is limited to 100 characters by the envelope rules; partition ids stay unique within a case.
    private static string Truncate(string id) => id.Length <= 100 ? id : id[..60] + "~" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..16];

    private static JsonObject Clause(string field, string op, string[] values) => new()
    {
        ["field"] = field, ["operator"] = op, ["values"] = new JsonArray(values.Select(v => (JsonNode)JsonValue.Create(v)!).ToArray()),
        ["sourceText"] = "eval partition",
    };

    /// <summary>
    /// A partition request = the SAME effective search plus one partition clause per branch. For a refine call the effective
    /// search is the system's own effectiveArguments (sent as a new search). Partition requests carry no originalMessage:
    /// the partition clause is an evaluation artifact, not customer words, so the quote check must not apply to it.
    /// </summary>
    private static JsonNode WithClauses(JsonNode body, JsonNode baseBody, params JsonObject[] clauses)
    {
        var copy = body.DeepClone();
        if (copy["search"] is null)
        {
            copy["search"] = baseBody["effectiveArguments"]!.DeepClone();
            copy["refine"] = null;
            copy["activeSearch"] = null;
        }
        copy["originalMessage"] = null;
        copy["originalMessageId"] = null;
        copy["contextMessages"] = null;
        foreach (var branch in copy["search"]!["branches"]!.AsArray())
            foreach (var clause in clauses)
                branch!["must"]!.AsArray().Add(clause.DeepClone());
        return copy;
    }

    /// <summary>Partition responses keep only what complete-set reconstruction needs (status, coverage, SKUs, prices, stock).</summary>
    private static JsonObject Compact(JsonObject record)
    {
        if (record["body"] is not JsonObject body || body["candidates"] is not JsonArray candidates) return record;
        var slim = new JsonArray();
        foreach (var c in candidates)
        {
            slim.Add(new JsonObject
            {
                ["productSlug"] = c!["productSlug"]?.DeepClone(),
                ["matchingVariantCount"] = c["matchingVariantCount"]?.DeepClone(),
                ["matchingVariantsTruncated"] = c["matchingVariantsTruncated"]?.DeepClone(),
                ["matchingVariants"] = new JsonArray(c["matchingVariants"]!.AsArray().Select(v => (JsonNode)new JsonObject
                {
                    ["sku"] = v!["sku"]?.DeepClone(), ["effectivePrice"] = v["effectivePrice"]?.DeepClone(), ["price"] = v["price"]?.DeepClone(),
                    ["salePrice"] = v["salePrice"]?.DeepClone(), ["stockQuantity"] = v["stockQuantity"]?.DeepClone(),
                    ["availability"] = v["availability"]?.DeepClone(), ["matchedBranchIds"] = v["matchedBranchIds"]?.DeepClone(),
                }).ToArray()),
            });
        }
        record["body"] = new JsonObject { ["status"] = body["status"]?.DeepClone(), ["coverage"] = body["coverage"]?.DeepClone(), ["candidates"] = slim };
        return record;
    }
}
