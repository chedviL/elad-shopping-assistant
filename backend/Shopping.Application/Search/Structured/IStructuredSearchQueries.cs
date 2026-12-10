namespace Shopping.Application.Search.Structured;

/// <summary>One SKU of a candidate product, with the SQL verdict of every branch: true = verified, false = contradicted, null = unknown.</summary>
public sealed record CandidateVariant(VariantFacts Facts, string? ColorNameHe, IReadOnlyList<bool?> Branches);

public sealed record CandidateProduct(ProductFacts Facts, string NameHe, string DescriptionHe, bool IsActive, string PrimaryCategorySlug, IReadOnlyList<CandidateVariant> Variants);

/// <summary>Read-only structured search over PostgreSQL. All values are bound parameters; field names come from the Registry.</summary>
public interface IStructuredSearchQueries
{
    /// <summary>
    /// Public products (active, visible primary category) with their recommendable SKUs (active, stock ≥ 1), each SKU
    /// evaluated against every branch in ONE statement (one consistent snapshot). With <paramref name="plausibleOnly"/>
    /// only SKUs where some branch is not contradicted are returned; without it every recommendable SKU is (parity tests).
    /// </summary>
    Task<IReadOnlyList<CandidateProduct>> EvaluateAsync(SearchPlan plan, bool plausibleOnly, CancellationToken ct);

    /// <summary>One product with ALL its SKUs (active or not), for get_products; null when the id does not exist.</summary>
    Task<CandidateProduct?> LoadProductAsync(long productId, CancellationToken ct);
}
