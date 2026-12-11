namespace Shopping.Application.Search.Structured;

/// <summary>One SKU of a candidate product, with the SQL verdict of every branch: true = verified, false = contradicted, null = unknown.</summary>
public sealed record CandidateVariant(VariantFacts Facts, string? ColorNameHe, IReadOnlyList<bool?> Branches);

/// <summary>
/// <paramref name="SemanticDistance"/>: exact cosine distance between the query vector and the product's vector, only when a
/// probe was given AND the product has a ready vector of the probe's space for the current builder version; otherwise null
/// (not comparable: never 0 and never "far").
/// </summary>
public sealed record CandidateProduct(ProductFacts Facts, string NameHe, string DescriptionHe, bool IsActive, string PrimaryCategorySlug,
    IReadOnlyList<CandidateVariant> Variants, double? SemanticDistance = null);

/// <summary>A query vector and the space / builder version it may be compared in.</summary>
public sealed record SemanticProbe(float[] Vector, string Space, string BuilderVersion);

/// <summary>Read-only structured search over PostgreSQL. All values are bound parameters; field names come from the Registry.</summary>
public interface IStructuredSearchQueries
{
    /// <summary>
    /// Public products (active, visible primary category) with their recommendable SKUs (active, stock ≥ 1), each SKU
    /// evaluated against every branch in ONE statement (one consistent snapshot). With <paramref name="plausibleOnly"/>
    /// only SKUs where some branch is not contradicted are returned; without it every recommendable SKU is (parity tests).
    /// With a <paramref name="probe"/>, the same statement also returns the exact cosine distance (pgvector <c>&lt;=&gt;</c>, no
    /// approximate index) for the returned rows only: the mandatory filters are applied before any similarity is computed.
    /// </summary>
    Task<IReadOnlyList<CandidateProduct>> EvaluateAsync(SearchPlan plan, bool plausibleOnly, CancellationToken ct, SemanticProbe? probe = null);

    /// <summary>One product with ALL its SKUs (active or not), for get_products; null when the id does not exist.</summary>
    Task<CandidateProduct?> LoadProductAsync(long productId, CancellationToken ct);
}
