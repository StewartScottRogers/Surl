using Surl.Content;

namespace Surl.Extended.Protocol.AzureStorage;

/// <summary>
/// The key the object metadata index keeps a blob under: the file's path relative to the served
/// root, a <c>--bucket</c> name replaced by its content path, percent-decoded (ADR-0100,
/// decision 2.3; ADR-0102, decision 2.4).
/// </summary>
internal static class AzureIndexKey
{
    /// <summary>
    /// The index key of the blob at <paramref name="rawContainer"/> and <paramref name="rawBlob"/>
    /// as the client sent them, still percent-encoded.
    /// </summary>
    /// <param name="store">The content store, whose shares and bucket names are read.</param>
    /// <param name="rawContainer">The container as sent.</param>
    /// <param name="rawBlob">The blob name as sent.</param>
    /// <returns>The index key, or <see langword="null"/> as <see cref="Of"/> gives it.</returns>
    /// <param name="caller">Who asks, on <c>az</c>, <c>abfs</c> or <c>abfss</c>.</param>
    public static string? OfRaw(ContentStore store, string rawContainer, string rawBlob, ContentCaller caller) =>
        Of(store, Uri.UnescapeDataString(rawContainer), Uri.UnescapeDataString(rawBlob), caller);

    /// <summary>
    /// The index key of the blob at <paramref name="container"/> and <paramref name="blobName"/>.
    /// </summary>
    /// <param name="store">The content store, whose shares and bucket names are read.</param>
    /// <param name="container">The container, decoded.</param>
    /// <param name="blobName">The blob name, decoded.</param>
    /// <param name="caller">Who asks, on <c>az</c>, <c>abfs</c> or <c>abfss</c>.</param>
    /// <returns>The index key, or <see langword="null"/> for a file in a share the caller may read,
    /// which lies outside the served root the index keys, or a name the index cannot hold. Under
    /// the name of a share the caller may not read it is the key
    /// <see cref="ContentStore.ObjectMetadataKeyFor"/> gives (ADR-0194, Amendment 1).</returns>
    public static string? Of(ContentStore store, string container, string blobName, ContentCaller caller)
    {
        var folder = store.Buckets.FirstOrDefault(named => named.Name == container) is { } mapped
            ? DecodedFolder(mapped)
            : container;

        return store.ObjectMetadataKeyFor($"{folder}/{blobName}", caller);
    }

    // A content path is percent-encoded, as a request path is; the files it names, and so their
    // keys, are not. No segment decodes to a '/', which ContentBucket refuses.
    private static string DecodedFolder(ContentBucket bucket) => Uri.UnescapeDataString(bucket.ContentPath.Trim('/'));
}
