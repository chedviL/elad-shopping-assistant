using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Search;

/// <summary>
/// The internal tool endpoints over HTTP with the real R2.2 data: service-token auth, the wire contract (camelCase,
/// decimal strings, unknown fields rejected), error codes with paths, refine over the active search, and get_products.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class SearchToolsApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CatalogDatabase _db = null!;
    private R22Oracle _oracle = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        (_db, _oracle) = await R22Catalog.LoadAsync(postgres);
        _client = _db.Factory.CreateClient();
    }

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task<HttpResponseMessage> Post(string url, object body, string? token = ApiFactory.ToolsToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request, Ct);
    }

    private static object Envelope(object? search = null, object? refine = null, object? activeSearch = null, string? message = null, string? schemaVersion = null) => new
    {
        contractVersion = "1.0", requestId = "req-api", toolCallId = "tc-api", originalMessageId = "m1", originalMessage = message,
        schemaVersion, search, refine, activeSearch, limit = 5,
    };

    private static object Clause(string field, string op, string[] values, string source) => new { field, @operator = op, values, sourceText = source };

    private static async Task<JsonNode> Json(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode}: {text}");
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public async Task Tools_require_the_service_token()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/internal/tools/search", Envelope(), token: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/internal/tools/search", Envelope(), token: "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/internal/catalog/schema", Ct)).StatusCode);
    }

    [Fact]
    public async Task Search_returns_decimal_strings_typed_facts_and_the_normalized_intent()
    {
        var message = "תיק גב שחור עד 300 שקל";
        var body = Envelope(new
        {
            branches = new[] { new { must = new[]
            {
                Clause("category", "eq", ["backpacks"], "תיק גב"),
                Clause("color", "eq", ["black"], "שחור"),
                Clause("effective_price", "lte", ["300"], "עד 300"),
            } } },
        }, message: message);
        var json = await Json(await Post("/internal/tools/search", body), HttpStatusCode.OK);

        Assert.Equal("success", (string)json["status"]!);
        Assert.Equal("structured", (string)json["retrievalMode"]!);
        var candidate = json["candidates"]![0]!;
        var variant = candidate["matchingVariants"]![0]!;
        Assert.Matches(@"^\d+\.\d{2}$", (string)variant["effectivePrice"]!);
        Assert.Equal(JsonValueKind.String, variant["effectivePrice"]!.GetValueKind());
        var priceFact = candidate["facts"]!.AsArray().First(f => (string)f!["field"]! == "effective_price")!;
        Assert.Equal("decimal", (string)priceFact["value"]!["kind"]!);
        Assert.Equal("explicit", (string)json["normalizedIntent"]!["branches"]![0]!["requirements"]![0]!["source"]!["origin"]!);
        Assert.StartsWith("sha256:", (string)json["intentFingerprint"]!);
    }

    [Fact]
    public async Task Errors_carry_a_code_and_a_path_and_no_match_is_a_200()
    {
        var invented = Envelope(new { branches = new[] { new { must = new[] { Clause("attribute.material", "eq", ["leather"], "מעור") } } } },
            message: "תיק שחור");
        var problem = await Json(await Post("/internal/tools/search", invented), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(("source_not_found", "search.branches[0].must[0].sourceText"), ((string)problem["code"]!, (string)problem["path"]!));

        var badOperator = Envelope(new { branches = new[] { new { must = new[] { Clause("attribute.material", "contains", ["leather"], "עור") } } } });
        Assert.Equal("invalid_operator", (string)(await Json(await Post("/internal/tools/search", badOperator), HttpStatusCode.UnprocessableEntity))["code"]!);

        var unknownField = new { contractVersion = "1.0", requestId = "r", toolCallId = "t", search = new { branches = Array.Empty<object>(), sql = "DROP" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/internal/tools/search", unknownField)).StatusCode);

        var stale = Envelope(new { branches = new[] { new { must = Array.Empty<object>() } } }, schemaVersion: "schema-old");
        Assert.Equal("schema_mismatch", (string)(await Json(await Post("/internal/tools/search", stale), HttpStatusCode.Conflict))["code"]!);

        var none = Envelope(new { branches = new[] { new { must = new[] { Clause("size", "eq", ["footwear_eu:47"], "47") } } } });
        var empty = await Json(await Post("/internal/tools/search", none), HttpStatusCode.OK);
        Assert.Equal("no_matches", (string)empty["status"]!);
        Assert.Empty(empty["candidates"]!.AsArray());
    }

    [Fact]
    public async Task Schema_endpoint_versions_requests()
    {
        var schema = await Json(await SendGet("/internal/catalog/schema"), HttpStatusCode.OK);
        var version = (string)schema["schemaVersion"]!;
        Assert.StartsWith("schema-", version);
        Assert.Equal(39, schema["attributes"]!.AsArray().Count);
        var current = Envelope(new { branches = new[] { new { must = Array.Empty<object>() } } }, schemaVersion: version);
        Assert.Equal(version, (string)(await Json(await Post("/internal/tools/search", current), HttpStatusCode.OK))["schemaVersion"]!);
    }

    private async Task<HttpResponseMessage> SendGet(string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiFactory.ToolsToken);
        return await _client.SendAsync(request, Ct);
    }

    [Fact]
    public async Task Refine_changes_only_the_named_field_and_keeps_the_rest_of_the_active_search()
    {
        var active = new { branches = new[] { new { must = new[]
        {
            Clause("category", "eq", ["backpacks"], "תיק גב"),
            Clause("color", "eq", ["black"], "שחור"),
        } } } };
        var refine = new { changes = new[] { new { operation = "replace", field = "color", clauses = new[] { Clause("color", "eq", ["navy"], "כחול כהה") }, sourceText = "כחול כהה" } } };
        var json = await Json(await Post("/internal/tools/search", Envelope(refine: refine, activeSearch: active, message: "ואם יש בכחול כהה?")), HttpStatusCode.OK);

        var requirements = json["normalizedIntent"]!["branches"]![0]!["requirements"]!.AsArray();
        Assert.Equal(["category", "color"], requirements.Select(r => (string)r!["key"]!));
        Assert.Equal(["inherited", "explicit"], requirements.Select(r => (string)r!["source"]!["origin"]!));
        Assert.All(json["candidates"]!.AsArray(), c => Assert.All(c!["matchingVariants"]!.AsArray(), v => Assert.Equal("navy", (string)v!["colorCode"]!)));
        var expected = SearchOracle.Expect(_oracle, [[new("category", "eq", ["backpacks"], "x"), new("color", "eq", ["navy"], "x")]]);
        Assert.Equal(expected.Products, (int)json["coverage"]!["structuredEligibleProducts"]!);

        // The effective arguments (active search with the change applied) come back for the caller to keep as the next
        // activeSearch: category kept, color replaced; sending them back as a new search gives the same intent.
        var effective = json["effectiveArguments"]!;
        var clauses = effective["branches"]![0]!["must"]!.AsArray();
        Assert.Equal(["category:backpacks", "color:navy"], clauses.Select(c => $"{c!["field"]}:{c["values"]![0]}"));
        var again = await Json(await Post("/internal/tools/search", Envelope(search: effective, message: "תיק גב שחור ואם יש בכחול כהה?")), HttpStatusCode.OK);
        Assert.Equal((int)json["coverage"]!["structuredEligibleProducts"]!, (int)again["coverage"]!["structuredEligibleProducts"]!);
    }

    // ------------------------------------------------------------------------------------------------ finalize

    private async Task<HttpResponseMessage> Finalize(object? search, object[] items, object[] values, object[] predicates) =>
        await Post("/internal/tools/finalize", new { contractVersion = "1.0", requestId = "req-fin", schemaVersion = (string?)null,
            search, items, values, predicates });

    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public async Task Finalize_rechecks_the_exact_skus_on_live_rows_and_formats_and_compares_values_in_dotnet()
    {
        // Spec §21.1: WHT-38 regular 359.90 sale 279.90 stock 32; BEI-38 349.90 stock 25; NVY-40 349.90 stock 0.
        var product = await ProductId("stride-lab-leather-court-seam-sneaker");
        var (white, beige, navy) = (await VariantId("F-SNK-0001-WHT-38"), await VariantId("F-SNK-0001-BEI-38"), await VariantId("F-SNK-0001-NVY-40"));
        var search = new { branches = new[] { new { must = new[]
        {
            Clause("category", "eq", ["casual-sneakers"], "סניקרס"),
            Clause("size", "eq", ["footwear_eu:38"], "במידה 38"),
            Clause("effective_price", "lte", ["300"], "עד 300"),
        } } } };
        object Item(string reference, long variant) => new { @ref = reference, productId = Id(product), variantId = Id(variant) };
        object Value(string reference, long variant, string field, string? expected) =>
            new { @ref = reference, productId = Id(product), variantId = Id(variant), field, expected };

        var json = await Json(await Finalize(search,
            [Item("c1", white), Item("c2", beige), Item("c3", navy)],
            [Value("c1.v1.price", white, "effective_price", "279.90"), Value("c1.v1.regularPrice", white, "regular_price", "359.90"),
             Value("c1.v1.stock", white, "stock_quantity", "32"), Value("c2.v1.price", beige, "effective_price", "300.00")],
            [new { id = "cl1", op = "lt", operands = new[] { "c1.v1.price", "c2.v1.price" } },
             new { id = "cl2", op = "gt", operands = new[] { "c1.v1.price", "c2.v1.price" } },
             new { id = "cl3", op = "value", operands = new[] { "c1.v1.price" } }]), HttpStatusCode.OK);

        var items = json["items"]!.AsArray().ToDictionary(i => (string)i!["ref"]!, i => (string)i!["status"]!);
        Assert.Equal("eligible", items["c1"]);     // every hard requirement holds on the live SKU
        Assert.Equal("ineligible", items["c2"]);   // 349.90 > 300: the same evaluator as the search says no
        Assert.Equal("unavailable", items["c3"]);  // stock 0 is never recommended
        var values = json["values"]!.AsArray().ToDictionary(v => (string)v!["ref"]!, v => v!);
        Assert.Equal("279.90 ₪", (string)values["c1.v1.price"]["displayValue"]!);
        Assert.Equal("current", (string)values["c1.v1.price"]["status"]!);
        Assert.Equal("359.90 ₪", (string)values["c1.v1.regularPrice"]["displayValue"]!);
        Assert.Equal("32", (string)values["c1.v1.stock"]["displayValue"]!);
        Assert.Equal("changed", (string)values["c2.v1.price"]["status"]!);  // the model saw 300.00; live is 349.90
        Assert.Equal("349.90", (string)values["c2.v1.price"]["value"]!);
        var verdicts = json["predicates"]!.AsArray().ToDictionary(p => (string)p!["id"]!, p => (string)p!["verdict"]!);
        Assert.Equal(("verified", "failed", "verified"), (verdicts["cl1"], verdicts["cl2"], verdicts["cl3"]));
    }

    [Fact]
    public async Task Finalize_rejects_unknown_operations_refs_and_fields_and_search_candidates_carry_the_description()
    {
        var product = await ProductId("stride-lab-leather-court-seam-sneaker");
        var white = await VariantId("F-SNK-0001-WHT-38");
        object[] values = [new { @ref = "a", productId = Id(product), variantId = Id(white), field = "effective_price", expected = (string?)null }];
        var unknownOp = await Json(await Finalize(null, [], values, [new { id = "p", op = "divide", operands = new[] { "a", "a" } }]),
            HttpStatusCode.UnprocessableEntity);
        Assert.Equal("unsupported_operation", (string)unknownOp["code"]!);
        var unknownRef = await Json(await Finalize(null, [], values, [new { id = "p", op = "lt", operands = new[] { "a", "zz" } }]),
            HttpStatusCode.UnprocessableEntity);
        Assert.Equal("unknown_ref", (string)unknownRef["code"]!);
        object[] badField = [new { @ref = "a", productId = Id(product), variantId = Id(white), field = "cost_price", expected = (string?)null }];
        Assert.Equal("invalid_value", (string)(await Json(await Finalize(null, [], badField, []), HttpStatusCode.UnprocessableEntity))["code"]!);

        // The answer may describe products only from the facts it was given: candidates carry the description and the
        // product's other attributes, not only the requested fields.
        var search = await Json(await Post("/internal/tools/search", Envelope(new { branches = new[] { new { must = new[]
            { Clause("category", "eq", ["casual-sneakers"], "סניקרס") } } } }, message: "סניקרס")), HttpStatusCode.OK);
        var candidate = search["candidates"]![0]!;
        Assert.False(string.IsNullOrWhiteSpace((string?)candidate["descriptionHe"]));
        Assert.Contains(candidate["facts"]!.AsArray(), f => (string)f!["field"]! == "material");
    }

    // ------------------------------------------------------------------------------------------------ get_products

    private async Task<long> ProductId(string slug) =>
        await _db.ScalarAsync<long>("SELECT id FROM products WHERE slug = $1", slug);

    private async Task<long> VariantId(string sku) =>
        await _db.ScalarAsync<long>("SELECT id FROM product_variants WHERE sku = $1", sku);

    private async Task<JsonNode> Get(object[] references, object[]? constraints = null, HttpStatusCode expected = HttpStatusCode.OK) =>
        await Json(await Post("/internal/tools/get-products", new
        {
            contractVersion = "1.0", requestId = "req-get", toolCallId = "tc-get", resolvedReferences = references,
            questionKind = "availability", variantConstraints = constraints,
        }), expected);

    private static object Ref(long productId, long? variantId = null) =>
        new { productId = productId.ToString(CultureInfo.InvariantCulture), variantId = variantId?.ToString(CultureInfo.InvariantCulture), origin = "presented" };

    [Fact]
    public async Task Get_products_reports_live_availability_per_requested_combination()
    {
        // A public product with an available SKU, a sold-out SKU and a color it does not carry.
        var product = _oracle.Products.First(p => _oracle.IsPublic(p)
            && p.Variants.Any(v => v.Recommendable) && p.Variants.Any(v => v is { Active: true, Stock: 0, Color: not null }));
        var soldOut = product.Variants.First(v => v is { Active: true, Stock: 0 });
        // Product decision S5: a general color (a code that is also a family) asks for the whole family; a shade is exact.
        var families = _oracle.ColorFamilies.Values.ToHashSet();
        bool Matches(R22Oracle.Variant v, string code) => families.Contains(code) ? v.Family == code : v.Color == code;
        var otherColorsInStock = product.Variants.Any(v => Matches(v, soldOut.Color!) && v.Recommendable);
        var missingColor = _oracle.ColorFamilies.Keys.First(c => product.Variants.All(v => !Matches(v, c)));
        var id = await ProductId(product.Slug);

        var details = await Get([Ref(id)]);
        var item = details["items"]![0]!;
        Assert.Equal(("available", product.Slug), ((string)item["availability"]!, (string)item["productSlug"]!));
        Assert.Equal(product.Variants.Count(v => v.Active), (int)item["variantCount"]!);
        Assert.DoesNotContain(item["variants"]!.AsArray(), v => !(bool)v!["isActive"]!);
        Assert.NotEmpty(item["facts"]!.AsArray());

        var exact = await Get([Ref(id, await VariantId(soldOut.Sku))]);
        Assert.Equal("out_of_stock", (string)exact["items"]![0]!["availability"]!);
        Assert.Equal("success", (string)exact["status"]!); // the lookup succeeded; the product is not available

        var colorQuestion = await Get([Ref(id)], [new { field = "color", @operator = "eq", values = new[] { soldOut.Color }, sourceText = "צבע" }]);
        Assert.Equal(otherColorsInStock ? "available" : "out_of_stock", (string)colorQuestion["items"]![0]!["availability"]!);

        var notCarried = await Get([Ref(id)], [new { field = "color", @operator = "eq", values = new[] { missingColor }, sourceText = "צבע" }]);
        Assert.Equal("not_carried", (string)notCarried["items"]![0]!["availability"]!);
        // Nothing matches: the product's other active SKUs are listed, marked as such, so the answer can say what exists.
        Assert.Equal("other_options", (string)notCarried["items"]![0]!["variantScope"]!);
        Assert.NotEmpty(notCarried["items"]![0]!["variants"]!.AsArray());
        Assert.DoesNotContain(notCarried["items"]![0]!["variants"]!.AsArray(), v => Matches(Variant(product, (string)v!["sku"]!), missingColor));
        Assert.Equal("requested", (string)colorQuestion["items"]![0]!["variantScope"]!);
    }

    private static R22Oracle.Variant Variant(R22Oracle.Product product, string sku) => product.Variants.Single(v => v.Sku == sku);

    [Fact]
    public async Task A_question_about_another_color_of_a_shown_product_checks_all_its_skus_not_only_the_shown_one()
    {
        // Deployed conversation: "יש את זה בשחור?" about a coat shown in sand. The reference carries the shown SKU; the
        // color question must still see every SKU of the product (it answered "not carried" from the one shown SKU).
        var product = _oracle.Products.First(p => _oracle.IsPublic(p)
            && p.Variants.Where(v => v.Recommendable && v.Color is not null).Select(v => v.Color).Distinct().Count() >= 2);
        var shown = product.Variants.First(v => v.Recommendable && v.Color is not null);
        var other = product.Variants.First(v => v.Recommendable && v.Color is not null && v.Color != shown.Color);
        var id = await ProductId(product.Slug);
        var pinned = Ref(id, await VariantId(shown.Sku));

        var asked = (await Get([pinned], [new { field = "color", @operator = "eq", values = new[] { other.Color }, sourceText = "צבע" }]))["items"]![0]!;
        Assert.Equal(("available", "requested"), ((string)asked["availability"]!, (string)asked["variantScope"]!));
        Assert.Contains(asked["variants"]!.AsArray(), v => (string)v!["sku"]! == other.Sku);

        // Without a constraint the availability is the shown SKU's, and the shown SKU is listed first; the other SKUs of
        // the product follow (scope shown_and_others), so "in what other colors?" is not answered from one SKU.
        var itself = (await Get([pinned]))["items"]![0]!;
        var listed = itself["variants"]!.AsArray().Select(v => (string)v!["sku"]!).ToList();
        Assert.Equal("shown_and_others", (string)itself["variantScope"]!);
        Assert.Equal(shown.Sku, listed[0]);
        Assert.Equal(product.Variants.Where(v => v.Active).Select(v => v.Sku).Order(), listed.Order());
        Assert.Equal(product.Variants.Count(v => v.Active), (int)itself["variantCount"]!);
        Assert.False((bool)itself["variantsTruncated"]!);
    }

    [Fact]
    public async Task A_shown_sku_reference_reports_that_skus_availability_and_lists_every_color_and_size()
    {
        // Finding 01 (deployed): "יש את הזול בעוד צבעים?" after one SKU was shown was answered "only in black", because only
        // the shown SKU came back. A product with several colors AND several sizes, a sold-out SKU shown: the item's
        // availability is that SKU's (out_of_stock), and the list is every active SKU with its own price and stock.
        var product = _oracle.Products.First(p => _oracle.IsPublic(p)
            && p.Variants.Any(v => v is { Active: true, Stock: 0 })
            && p.Variants.Where(v => v.Active).Select(v => v.Color).Distinct().Count() >= 2
            && p.Variants.Where(v => v.Active).Select(v => v.Size).Distinct().Count() >= 2);
        var soldOut = product.Variants.First(v => v is { Active: true, Stock: 0 });
        var item = (await Get([Ref(await ProductId(product.Slug), await VariantId(soldOut.Sku))]))["items"]![0]!;

        Assert.Equal(("out_of_stock", "shown_and_others"), ((string)item["availability"]!, (string)item["variantScope"]!));
        var variants = item["variants"]!.AsArray();
        Assert.Equal(soldOut.Sku, (string)variants[0]!["sku"]!);
        Assert.Equal(product.Variants.Count(v => v.Active), variants.Count);
        Assert.All(variants, v => Assert.Equal(Variant(product, (string)v!["sku"]!).Stock, (int)v!["stockQuantity"]!));
        Assert.DoesNotContain(variants, v => !(bool)v!["isActive"]!);
    }

    [Fact]
    public async Task Get_products_never_discloses_inactive_or_hidden_products_and_rejects_foreign_variants()
    {
        var inactive = _oracle.Products.First(p => !p.Active);
        var item = (await Get([Ref(await ProductId(inactive.Slug))]))["items"]![0]!;
        Assert.Equal("unavailable", (string)item["availability"]!);
        Assert.Null(item["nameHe"]);
        Assert.Empty(item["variants"]!.AsArray());

        var missing = (await Get([Ref(999_999_999)]))["items"]![0]!;
        Assert.Equal("unavailable", (string)missing["availability"]!);

        var inactiveSku = _oracle.Products.Where(_oracle.IsPublic).SelectMany(p => p.Variants.Select(v => (p, v))).First(x => x.v is { Active: false, Stock: > 0 });
        var inactiveVariant = (await Get([Ref(await ProductId(inactiveSku.p.Slug), await VariantId(inactiveSku.v.Sku))]))["items"]![0]!;
        Assert.Equal("unavailable", (string)inactiveVariant["availability"]!); // positive stock on an inactive SKU is not "in stock"

        var a = _oracle.Products.First(_oracle.IsPublic);
        var b = _oracle.Products.Last(_oracle.IsPublic);
        var foreign = await Get([Ref(await ProductId(a.Slug), await VariantId(b.Variants[0].Sku))], expected: HttpStatusCode.UnprocessableEntity);
        Assert.Equal("ambiguous_reference", (string)foreign["code"]!);
    }
}
