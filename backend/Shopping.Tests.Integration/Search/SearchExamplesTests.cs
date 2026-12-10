using System.Globalization;
using System.Text;
using Shopping.Application.Common;
using Shopping.Application.Search.Structured;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;
using static Shopping.Tests.Integration.Search.SearchOracle;

namespace Shopping.Tests.Integration.Search;

/// <summary>
/// Customer-style requests on the real R2.2 catalog, written the way the LLM sends them (lean wire contract). Each one
/// is checked against the oracle and summarized in the test output (run with --show-live-output on to read them).
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class SearchExamplesTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CatalogDatabase _db = null!;
    private R22Oracle _oracle = null!;

    public async ValueTask InitializeAsync() => (_db, _oracle) = await R22Catalog.LoadAsync(postgres);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static WireClause C(string field, string op, string source, params string[] values) => new(field, op, values, source);

    private static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    private async Task<string> Run(string message, params WireClause[][] branches)
    {
        var request = new SearchToolRequest("1.0", "req-example", "tc-example", "m1", message, null,
            new SearchArguments(branches.Select(b => new WireBranch(b)).ToList()), null, null, 3);
        var result = await _db.RunAsync<StructuredSearchService, SearchToolResult>(s => s.SearchAsync(request, Ct));
        AssertResult(result, Expect(_oracle, branches));

        var text = new StringBuilder();
        text.AppendLine($"» {message}");
        text.AppendLine($"  status={result.Status} eligibleProducts={result.Coverage.StructuredEligibleProducts} " +
                        $"eligibleSkus={result.Coverage.StructuredEligibleVariants} undecidedProducts={result.Coverage.StructuredUndecidedProducts}");
        foreach (var c in result.Candidates)
        {
            var v = c.MatchingVariants[0];
            var price = v.SalePrice is null ? $"{v.EffectivePrice}" : $"{v.EffectivePrice} (במקום {v.Price})";
            text.AppendLine($"  {c.Rank}. {c.NameHe} [{c.ProductSlug}] — {v.Sku} {v.ColorNameHe ?? "-"} {v.Size?.Label ?? ""} ₪{price}; " +
                            $"{c.MatchingVariantCount} מק\"טים מתאימים");
        }
        return text.ToString();
    }

    [Fact]
    public async Task Customer_requests_on_the_real_catalog()
    {
        var output = new StringBuilder();
        output.Append(await Run("נעלי ספורט לבנות לנשים במידה 38 עד 300 ש\"ח",
            [C("category", "eq", "נעלי ספורט", "sneakers"), C("attribute.target_audience", "contains", "לנשים", "women"),
             C("color", "eq", "לבנות", "white"), C("size", "eq", "במידה 38", "footwear_eu:38"), C("effective_price", "lte", "עד 300", "300")]));
        output.Append(await Run("תיק גב שחור לעבודה שנכנס בו מחשב 15 אינץ'",
            [C("category", "eq", "תיק גב", "backpacks"), C("color", "eq", "שחור", "black"),
             C("capability.supports_laptop_inches", "gte", "מחשב 15 אינץ'", "15")]));
        output.Append(await Run("חולצה אדומה במידה M או כחולה במידה L",
            [C("category", "eq", "חולצה", "tops"), C("color", "eq", "אדומה", "red"), C("size", "eq", "במידה M", "clothing_alpha:M")],
            [C("category", "eq", "חולצה", "tops"), C("color", "eq", "כחולה", "blue"), C("size", "eq", "במידה L", "clothing_alpha:L")]));
        output.Append(await Run("מעיל לגשם קל בגווני כחול",
            [C("category", "eq", "מעיל", "outerwear"), C("capability.supports_light_rain", "eq", "לגשם קל", "true"), C("color_family", "eq", "בגווני כחול", "blue")]));
        output.Append(await Run("סווטשירט עם ברדס",
            [C("category", "eq", "סווטשירט", "sweatshirts"), C("attribute.hood", "eq", "עם ברדס", "true")]));
        output.Append(await Run("נעלי ריצה במידה 47",
            [C("category", "eq", "נעלי ריצה", "running-shoes"), C("size", "eq", "במידה 47", "footwear_eu:47")]));
        output.Append(await Run("ארנק מעור אמיתי במבצע",
            [C("category", "eq", "ארנק", "wallets"), C("attribute.material", "eq", "מעור אמיתי", "leather"), C("on_sale", "eq", "במבצע", "true")]));

        var invented = await Assert.ThrowsAsync<UnprocessableRequestException>(() => Run("תיק שחור",
            [C("category", "eq", "תיק", "bags"), C("attribute.material", "eq", "מעור", "leather")]));
        output.AppendLine($"» תיק שחור + תנאי 'מעור' שלא נאמר → {invented.Code} ({invented.Path})");

        TestContext.Current.TestOutputHelper?.WriteLine(output.ToString());
        // Also kept as a readable report next to the solution (TestResults/ is git-ignored).
        for (var dir = new FileInfo(SourceFile()).Directory; dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Shopping.slnx")))
            {
                Directory.CreateDirectory(Path.Combine(dir.FullName, "TestResults"));
                await File.WriteAllTextAsync(Path.Combine(dir.FullName, "TestResults", "search-examples.txt"), output.ToString(), Ct);
                break;
            }
    }
}
