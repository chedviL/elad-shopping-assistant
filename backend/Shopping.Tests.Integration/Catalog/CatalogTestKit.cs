using Npgsql;
using Shopping.Application.Catalog;
using Shopping.Domain.Common;
using Shopping.Tests.Integration.Infrastructure;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>Small helpers shared by the catalog integration tests.</summary>
internal static class CatalogTestKit
{
    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Asserts a business rule rejected the operation, by its stable code.</summary>
    public static async Task Rejects(string code, Func<Task> action)
    {
        var ex = await Assert.ThrowsAsync<DomainRuleException>(action);
        Assert.Equal(code, ex.Code);
    }

    /// <summary>Asserts PostgreSQL itself rejected the statement (SQLSTATE and, when given, the constraint name).</summary>
    public static async Task DbRejects(CatalogDatabase db, string sqlState, string? constraint, string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync(sql));
        Assert.Equal(sqlState, ex.SqlState);
        if (constraint is not null) Assert.Equal(constraint, ex.ConstraintName);
    }

    public static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    public static string UniqueSku(string prefix) => Unique(prefix).ToUpperInvariant();

    /// <summary>A product in running-shoes (footwear_eu sizes, material required) with the given variants.</summary>
    public static CreateProductCommand Shoe(string slug, bool publish, params VariantInput[] variants) => new(
        slug, "running-shoes", [], "נעל בדיקה", "נעל לבדיקות אינטגרציה",
        AttributeJson.Parse("""{"material": "mesh"}"""), variants, [], publish);

    public static CreateProductCommand Backpack(string slug, string attributesJson, bool publish, params VariantInput[] variants) => new(
        slug, "backpacks", [], "תיק בדיקה", "תיק לבדיקות אינטגרציה", AttributeJson.Parse(attributesJson), variants, [], publish);
}
