using Shopping.Application.Common;
using Shopping.Domain.Search;

namespace Shopping.Application.Search;

/// <summary>
/// The embedding space the catalog index lives in (spec §11.1, E/D12): model + dimensions + retrieval profile. The profile
/// names how the provider adapter turns documents and queries into embedding inputs (e.g. task prefixes); changing any of
/// the three is a different space and needs a full re-index. Vectors are only ever compared within one space.
///
/// Stored with every vector as its <c>embedding_model</c> value (<see cref="Id"/>), so model, dimensions and profile are
/// derivable from the row itself. Configured in <c>Search:Embedding</c>; the Python adapter must report the same values.
/// </summary>
public sealed class EmbeddingSpaceOptions
{
    public const string SectionName = "Search:Embedding";

    public string Model { get; set; } = "gemini-embedding-2";
    public int Dimensions { get; set; } = ProductSearchDocument.EmbeddingDimensions;
    public string Profile { get; set; } = "task-prefix-v1";

    public string Id => SpaceId(Model, Dimensions, Profile);

    public static string SpaceId(string model, int dimensions, string profile) => $"{model.Trim()}/{dimensions}/{profile.Trim()}";

    /// <summary>Fails startup on a space the database cannot hold (the vector column has a fixed dimension).</summary>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Model) || string.IsNullOrWhiteSpace(Profile) || Model.Contains('/') || Profile.Contains('/'))
            throw new InvalidOperationException($"{SectionName}: Model and Profile are required and cannot contain '/'.");
        if (Dimensions != ProductSearchDocument.EmbeddingDimensions)
            throw new InvalidOperationException(
                $"{SectionName}:Dimensions must be {ProductSearchDocument.EmbeddingDimensions} (the vector column); changing it needs a migration and a re-index.");
        if (Id.Length > ProductSearchDocument.ModelMaxLength)
            throw new InvalidOperationException($"{SectionName}: the space id is longer than {ProductSearchDocument.ModelMaxLength} characters.");
    }

    /// <summary>409 when a caller computed vectors in another space: comparing across spaces is meaningless.</summary>
    public void Require(string? model, int dimensions, string? profile)
    {
        if (model is null || profile is null || SpaceId(model, dimensions, profile) != Id)
            throw new ConflictException("embedding_space_mismatch",
                $"The vector was computed in '{(model is null || profile is null ? "?" : SpaceId(model, dimensions, profile))}', the index uses '{Id}'.");
    }
}
