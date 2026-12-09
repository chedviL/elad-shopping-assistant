using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pgvector;
using Shopping.Application.Catalog;
using Shopping.Domain.Attributes;
using Shopping.Domain.Search;

namespace Shopping.Infrastructure.Persistence.Converters;

/// <summary>
/// Value conversions between Domain types and PostgreSQL types. Kept in Infrastructure so the Domain
/// never depends on EF Core, Npgsql or pgvector.
/// </summary>
internal static class CatalogConverters
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Product attributes ⇄ jsonb object (canonical key order).</summary>
    public static PropertyBuilder<ProductAttributes> HasAttributesJson(this PropertyBuilder<ProductAttributes> b) =>
        b.HasColumnType("jsonb").HasConversion(
            new ValueConverter<ProductAttributes, string>(v => AttributeJson.Serialize(v), v => AttributeJson.Parse(v)),
            new ValueComparer<ProductAttributes>((a, c) => a!.Equals(c), v => v.GetHashCode(), v => v));

    /// <summary>Allowed enum values ⇄ jsonb array of {value, labelHe}.</summary>
    public static PropertyBuilder<IReadOnlyList<AllowedValue>?> HasAllowedValuesJson(this PropertyBuilder<IReadOnlyList<AllowedValue>?> b) =>
        b.HasColumnType("jsonb").HasConversion(
            new ValueConverter<IReadOnlyList<AllowedValue>?, string?>(
                v => v == null ? null : JsonSerializer.Serialize(v, Json),
                v => v == null ? null : JsonSerializer.Deserialize<AllowedValue[]>(v, Json)),
            new ValueComparer<IReadOnlyList<AllowedValue>?>(
                (a, c) => a == null ? c == null : c != null && a.SequenceEqual(c),
                v => v == null ? 0 : v.Count,
                v => v == null ? null : v.ToArray()));

    /// <summary>Synonyms ⇄ jsonb array of strings.</summary>
    public static PropertyBuilder<IReadOnlyList<string>> HasStringListJson(this PropertyBuilder<IReadOnlyList<string>> b) =>
        b.HasColumnType("jsonb").HasConversion(
            new ValueConverter<IReadOnlyList<string>, string>(
                v => JsonSerializer.Serialize(v, Json),
                v => JsonSerializer.Deserialize<string[]>(v, Json) ?? Array.Empty<string>()),
            new ValueComparer<IReadOnlyList<string>>(
                (a, c) => a!.SequenceEqual(c!),
                v => v.Count,
                v => v.ToArray()));

    /// <summary>float[] (Domain) ⇄ pgvector vector(N).</summary>
    public static PropertyBuilder<float[]?> HasVector(this PropertyBuilder<float[]?> b, int dimensions) =>
        b.HasColumnType($"vector({dimensions})").HasConversion(
            new ValueConverter<float[]?, Vector?>(v => v == null ? null : new Vector(v), v => v == null ? null : v.ToArray()),
            new ValueComparer<float[]?>(
                (a, c) => a == null ? c == null : c != null && a.SequenceEqual(c),
                v => v == null ? 0 : v.Length,
                v => v == null ? null : v.ToArray()));

    public static PropertyBuilder<AttributeDataType> HasDataTypeCode(this PropertyBuilder<AttributeDataType> b) =>
        b.HasConversion(new ValueConverter<AttributeDataType, string>(v => v.ToCode(), v => AttributeDataTypes.Parse(v)));

    public static PropertyBuilder<IndexStatus> HasIndexStatusCode(this PropertyBuilder<IndexStatus> b) =>
        b.HasConversion(new ValueConverter<IndexStatus, string>(
            v => v == IndexStatus.Ready ? "ready" : v == IndexStatus.Failed ? "failed" : "pending",
            v => v == "ready" ? IndexStatus.Ready : v == "failed" ? IndexStatus.Failed : IndexStatus.Pending));
}
