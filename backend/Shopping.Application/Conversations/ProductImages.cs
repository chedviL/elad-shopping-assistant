namespace Shopping.Application.Conversations;

/// <summary>The image chosen for one card's SKU (docs/IMAGES.md): that color's image, else a general one; never another color's.</summary>
public sealed record CardImage(string StorageKey, string AltText);

public interface IProductImageLookup
{
    /// <summary>Per variant id: the first image of <c>ProductImageSelection.ForColor</c> for the variant's color, if any.</summary>
    Task<IReadOnlyDictionary<long, CardImage>> ForVariantsAsync(IReadOnlyCollection<long> variantIds, CancellationToken ct);
}

/// <summary>
/// Turns a storage key into a URL the browser can load (GCS V4 signed GET URL, docs/IMAGES.md). Null = no URL can be
/// issued here (the client shows its placeholder). Signing happens on every read, so stored messages never hold an
/// expired URL: re-reading the conversation returns fresh ones.
/// </summary>
public interface IImageUrlSigner
{
    string? Sign(string storageKey);
}

/// <summary>Default until GCS signing is configured (needs the IAM grant in docs/IMAGES.md): no URL, placeholder.</summary>
public sealed class NoImageUrlSigner : IImageUrlSigner
{
    public string? Sign(string storageKey) => null;
}
