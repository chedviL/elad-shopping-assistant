using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Pgvector;
using Shopping.Application.Search.Structured;
using Shopping.Domain.Attributes;

namespace Shopping.Infrastructure.Persistence;

/// <summary>
/// Compiles a <see cref="SearchPlan"/> into ONE parameterized SQL statement (spec §9.1, §10.2) and runs it.
///
/// Every requirement becomes a boolean expression whose SQL NULL means Unknown; a branch is the AND of its expressions, so
/// PostgreSQL's three-valued logic gives exactly the spec's table: any FALSE → contradicted, else any NULL → unknown, else
/// verified. All requirements of a branch sit in one row of products × product_variants, so they are always evaluated on
/// the SAME SKU. JSONB values are read only behind a jsonb_typeof guard inside CASE (no cast can fail and no planner
/// ordering is relied on). Attribute keys and values are bound parameters; no text from a request is concatenated into SQL.
/// </summary>
internal sealed class StructuredSearchQueries(ShoppingDbContext db) : IStructuredSearchQueries
{
    private const string Select = """
        SELECT p.id, p.slug, p.name_he, p.description_he, p.is_active, p.primary_category_id, pc0.slug,
               COALESCE((SELECT array_agg(x.category_id ORDER BY x.category_id) FROM product_categories x WHERE x.product_id = p.id), '{}'::bigint[]),
               p.attributes::text,
               v.id, v.sku, c.code, c.name_he, c.color_family, s.size_system, s.label, v.price, v.sale_price, v.stock_quantity, v.is_active
        """;

    // Column 20: exact cosine distance, or NULL when there is no probe or no comparable vector.
    private const string NoDistance = ", NULL::double precision";

    private const string From = """
        FROM products p
        JOIN categories pc0 ON pc0.id = p.primary_category_id
        JOIN product_variants v ON v.product_id = p.id
        LEFT JOIN colors c ON c.id = v.color_id
        LEFT JOIN sizes s ON s.id = v.size_id
        """;

    public async Task<IReadOnlyList<CandidateProduct>> EvaluateAsync(SearchPlan plan, bool plausibleOnly, CancellationToken ct, SemanticProbe? probe = null)
    {
        var sql = new SqlBuilder();
        var branches = plan.Intent.Branches.Select(b => Branch(b, plan, sql)).ToList();
        var text = new StringBuilder(Select);
        var documentJoin = string.Empty;
        if (probe is null) text.Append(NoDistance);
        else
        {
            // Only a READY vector of the same space and builder version is comparable (spec §11.2); anything else stays NULL.
            // No vector index exists, so this is an exact scan, evaluated only for rows that passed the WHERE clause.
            text.Append($", (d.embedding <=> {sql.Add(new Vector(probe.Vector))})::double precision");
            documentJoin = $"""

                LEFT JOIN product_search_documents d ON d.product_id = p.id AND d.index_status = 'ready'
                     AND d.embedding_model = {sql.Add(probe.Space, NpgsqlDbType.Text)} AND d.builder_version = {sql.Add(probe.BuilderVersion, NpgsqlDbType.Text)}
                """;
        }
        for (var i = 0; i < branches.Count; i++) text.Append($", {branches[i]} AS b{i}");
        text.Append('\n').Append(From).Append(documentJoin).Append($"""

            WHERE p.is_active
              AND p.primary_category_id = ANY({sql.Add(plan.VisibleCategoryIds, NpgsqlDbType.Array | NpgsqlDbType.Bigint)})
              AND v.is_active AND v.stock_quantity >= 1
            """);
        if (plausibleOnly) text.Append("\n  AND (").Append(string.Join(" OR ", branches.Select(b => $"{b} IS NOT FALSE"))).Append(')');
        text.Append("\nORDER BY p.id, v.id");
        return await RunAsync(text.ToString(), sql, branches.Count, ct);
    }

    public async Task<CandidateProduct?> LoadProductAsync(long productId, CancellationToken ct)
    {
        var sql = new SqlBuilder();
        var text = $"{Select}{NoDistance}\n{From}\nWHERE p.id = {sql.Add(productId, NpgsqlDbType.Bigint)}\nORDER BY v.id";
        return (await RunAsync(text, sql, 0, ct)).SingleOrDefault();
    }

    private async Task<IReadOnlyList<CandidateProduct>> RunAsync(string text, SqlBuilder sql, int branchCount, CancellationToken ct)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = new NpgsqlCommand(text, connection);
            command.Parameters.AddRange(sql.Parameters.ToArray());
            await using var reader = await command.ExecuteReaderAsync(ct);
            var products = new List<CandidateProduct>();
            (ProductFacts Facts, string Name, string Description, bool Active, string Slug, List<CandidateVariant> Variants, double? Distance)? current = null;
            while (await reader.ReadAsync(ct))
            {
                var productId = reader.GetInt64(0);
                if (current?.Facts.ProductId != productId)
                {
                    if (current is { } done) products.Add(new CandidateProduct(done.Facts, done.Name, done.Description, done.Active, done.Slug, done.Variants, done.Distance));
                    using var attributes = JsonDocument.Parse(reader.GetString(8));
                    var facts = new ProductFacts(productId, reader.GetString(1), reader.GetInt64(5), reader.GetFieldValue<long[]>(7), attributes.RootElement.Clone());
                    current = (facts, reader.GetString(2), reader.GetString(3), reader.GetBoolean(4), reader.GetString(6), [], Distance(reader));
                }
                var variant = new VariantFacts(
                    reader.GetInt64(9), reader.GetString(10),
                    NullableString(reader, 11), NullableString(reader, 13), NullableString(reader, 14), NullableString(reader, 15),
                    reader.GetDecimal(16), reader.IsDBNull(17) ? null : reader.GetDecimal(17), reader.GetInt32(18), reader.GetBoolean(19));
                var verdicts = new bool?[branchCount];
                for (var b = 0; b < branchCount; b++) verdicts[b] = reader.IsDBNull(21 + b) ? null : reader.GetBoolean(21 + b);
                current.Value.Variants.Add(new CandidateVariant(variant, NullableString(reader, 12), verdicts));
            }
            if (current is { } last) products.Add(new CandidateProduct(last.Facts, last.Name, last.Description, last.Active, last.Slug, last.Variants, last.Distance));
            return products;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static string? NullableString(NpgsqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    /// <summary>A non-finite distance cannot be ranked; it is treated like a missing vector (never as a perfect or worst match).</summary>
    private static double? Distance(NpgsqlDataReader reader) =>
        reader.IsDBNull(20) ? null : reader.GetDouble(20) is var d && double.IsFinite(d) ? d : null;

    // ------------------------------------------------------------------------------------------------ compiler

    private static string Branch(IntentBranch branch, SearchPlan plan, SqlBuilder sql)
    {
        var parts = branch.Requirements.Where(r => r.Scope != RequirementScopes.Text).Select(r => Requirement(r, plan, sql)).ToList();
        return parts.Count == 0 ? "(TRUE)" : "(" + string.Join(" AND ", parts) + ")";
    }

    internal static string Requirement(Requirement r, SearchPlan plan, SqlBuilder sql)
    {
        switch (r.Key)
        {
            case SearchFields.Category:
                var ids = sql.Add(plan.CategoryIds[r.RequirementId], NpgsqlDbType.Array | NpgsqlDbType.Bigint);
                return $"(p.primary_category_id = ANY({ids}) OR EXISTS (SELECT 1 FROM product_categories pc WHERE pc.product_id = p.id AND pc.category_id = ANY({ids})))";
            case SearchFields.ProductSlug:
                return $"(p.slug = ANY({sql.Add(r.Value.AsCodes().ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text)}))";
            case SearchFields.Sku:
                return $"(v.sku = ANY({sql.Add(r.Value.AsCodes().ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text)}))";
            case SearchFields.Color:
                return Codes("c.code", r, sql);
            case SearchFields.ColorFamily:
                return Codes("c.color_family", r, sql);
            case SearchFields.Size:
                var sizes = r.Value.AsSizes().Select(s => s.ToString()).ToArray();
                // neq: NULL (unknown) for a SKU without a size, so it is never eligible as "not this size".
                if (r.Operator == "neq")
                    return $"((s.size_system || ':' || s.label) <> {sql.Add(sizes[0], NpgsqlDbType.Text)})";
                return $"COALESCE((s.size_system || ':' || s.label) = ANY({sql.Add(sizes, NpgsqlDbType.Array | NpgsqlDbType.Text)}), FALSE)";
            case SearchFields.EffectivePrice:
                return $"(COALESCE(v.sale_price, v.price) {Comparison(r.Operator)} {sql.Add(r.Value.AsDecimal(), NpgsqlDbType.Numeric)})";
            case SearchFields.OnSale:
                return $"((v.sale_price IS NOT NULL AND v.sale_price < v.price) = {sql.Add(r.Value.AsBoolean(), NpgsqlDbType.Boolean)})";
            case SearchFields.StockQuantity:
                return $"(v.stock_quantity >= {sql.Add((int)r.Value.AsDecimal(), NpgsqlDbType.Integer)})";
        }
        return r.Scope == RequirementScopes.Derived ? Capability(r, sql) : Attribute(r, plan.Definitions[r.Key], sql);
    }

    private static string Codes(string column, Requirement r, SqlBuilder sql) => r.Operator switch
    {
        "eq" => $"({column} = {sql.Add((string)r.Value.Value!, NpgsqlDbType.Text)})",
        "neq" => $"({column} <> {sql.Add((string)r.Value.Value!, NpgsqlDbType.Text)})",
        "in" => $"({column} = ANY({sql.Add(r.Value.AsCodes().ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text)}))",
        _ => throw new InvalidOperationException($"Operator {r.Operator} on {r.Key}."),
    };

    private static string Comparison(string op) => op switch
    {
        "eq" => "=", "neq" => "<>", "lt" => "<", "lte" => "<=", "gt" => ">", "gte" => ">=",
        _ => throw new InvalidOperationException($"Operator {op} is not a comparison."),
    };

    private static string Attribute(Requirement r, AttributeDefinition definition, SqlBuilder sql)
    {
        var key = sql.Add(r.Key, NpgsqlDbType.Text);
        var json = $"(p.attributes -> {key})";
        switch (definition.DataType)
        {
            case AttributeDataType.Boolean:
                var op = r.Operator == "eq" ? "=" : "<>";
                return $"(CASE WHEN jsonb_typeof({json}) = 'boolean' THEN (p.attributes ->> {key})::boolean {op} {sql.Add(r.Value.AsBoolean(), NpgsqlDbType.Boolean)} END)";
            case AttributeDataType.Integer or AttributeDataType.Decimal:
                return $"(CASE WHEN jsonb_typeof({json}) = 'number' THEN (p.attributes ->> {key})::numeric {Comparison(r.Operator)} {sql.Add(r.Value.AsDecimal(), NpgsqlDbType.Numeric)} END)";
            case AttributeDataType.Enum:
                return $"(CASE WHEN jsonb_typeof({json}) = 'string' THEN {Codes($"(p.attributes ->> {key})", r, sql)} END)";
            case AttributeDataType.EnumList:
                var codes = r.Value.AsCodes();
                var test = r.Operator switch
                {
                    "contains" => $"jsonb_exists({json}, {sql.Add(codes[0], NpgsqlDbType.Text)})",
                    "not_contains" => $"NOT jsonb_exists({json}, {sql.Add(codes[0], NpgsqlDbType.Text)})",
                    "contains_any" => $"jsonb_exists_any({json}, {sql.Add(codes.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text)})",
                    "contains_all" => $"jsonb_exists_all({json}, {sql.Add(codes.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text)})",
                    _ => throw new InvalidOperationException($"Operator {r.Operator} on {r.Key}."),
                };
                return $"(CASE WHEN jsonb_typeof({json}) = 'array' THEN {test} END)";
            default:
                throw new InvalidOperationException($"Attribute type {definition.DataType} is not filterable.");
        }
    }

    private const string Waterproof = "(CASE WHEN jsonb_typeof(p.attributes -> 'waterproof') = 'boolean' THEN (p.attributes ->> 'waterproof')::boolean END)";
    private const string WaterResistant = "(CASE WHEN jsonb_typeof(p.attributes -> 'water_resistant') = 'boolean' THEN (p.attributes ->> 'water_resistant')::boolean END)";
    private const string LaptopCompartment = "(CASE WHEN jsonb_typeof(p.attributes -> 'laptop_compartment') = 'boolean' THEN (p.attributes ->> 'laptop_compartment')::boolean END)";
    private const string MaxLaptopInches = "(CASE WHEN jsonb_typeof(p.attributes -> 'max_laptop_inches') = 'number' THEN (p.attributes ->> 'max_laptop_inches')::numeric END)";

    /// <summary>Derived capabilities: the same decision tables as <see cref="EligibilityEvaluator"/> (spec §8.3).</summary>
    private static string Capability(Requirement r, SqlBuilder sql) => r.Key switch
    {
        SearchFields.SupportsLightRain =>
            $"(CASE WHEN {Waterproof} IS TRUE AND {WaterResistant} IS FALSE THEN NULL " +
            $"WHEN {Waterproof} IS TRUE OR {WaterResistant} IS TRUE THEN TRUE " +
            $"WHEN {Waterproof} IS FALSE AND {WaterResistant} IS FALSE THEN FALSE ELSE NULL END)",
        SearchFields.SupportsLaptopInches =>
            $"(CASE WHEN {LaptopCompartment} IS FALSE AND {MaxLaptopInches} IS NOT NULL THEN NULL " +
            $"WHEN {LaptopCompartment} IS FALSE THEN FALSE " +
            $"WHEN {LaptopCompartment} IS TRUE AND {MaxLaptopInches} IS NOT NULL THEN {MaxLaptopInches} >= {sql.Add(r.Value.AsDecimal(), NpgsqlDbType.Numeric)} " +
            "ELSE NULL END)",
        SearchFields.SupportsSeason =>
            "(CASE WHEN jsonb_typeof(p.attributes -> 'season') = 'array' THEN " +
            $"jsonb_exists(p.attributes -> 'season', {sql.Add((string)r.Value.Value!, NpgsqlDbType.Text)}) OR jsonb_exists(p.attributes -> 'season', 'all_season') END)",
        _ => throw new InvalidOperationException($"Unknown capability {r.Key}."),
    };

    /// <summary>Collects typed parameters and hands out their placeholders.</summary>
    internal sealed class SqlBuilder
    {
        public List<NpgsqlParameter> Parameters { get; } = [];

        public string Add(object value, NpgsqlDbType type)
        {
            var name = $"p{Parameters.Count}";
            Parameters.Add(new NpgsqlParameter(name, type) { Value = value });
            return "@" + name;
        }

        /// <summary>A pgvector parameter (type resolved by the Pgvector plugin registered with UseVector()).</summary>
        public string Add(Vector value)
        {
            var name = $"p{Parameters.Count}";
            Parameters.Add(new NpgsqlParameter(name, value));
            return "@" + name;
        }
    }
}
