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
/// <para>
/// Two steps, because a real signature is a network call (IAM <c>signBlob</c>): a service first awaits
/// <see cref="PrepareAsync"/> with every key the response needs, then maps synchronously with <see cref="Sign"/>.
/// A key that was not prepared, or failed to sign, yields null: a placeholder, never a failed request.
/// </para>
/// </summary>
public interface IImageUrlSigner
{
    Task PrepareAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct);

    string? Sign(string storageKey);
}

/// <summary>Signing is off (Images:Signer=none): no URL, the client shows its placeholder.</summary>
public sealed class NoImageUrlSigner : IImageUrlSigner
{
    public Task PrepareAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct) => Task.CompletedTask;

    public string? Sign(string storageKey) => null;
}
