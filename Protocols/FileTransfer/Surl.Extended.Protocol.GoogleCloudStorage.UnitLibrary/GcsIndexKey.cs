using Surl.Content;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>
/// The key the object metadata index keeps an object under for a caller: the file's path relative
/// to the served root, a <c>--bucket</c> name replaced by its content path (ADR-0100, decision 2.3;
/// ADR-0102, decision 2.4), and under the name of a share the caller may not read, the key of what
/// lies under that hidden name (<see cref="ContentStore.ObjectMetadataKeyFor"/>; ADR-0194,
/// Amendment 1).
/// </summary>
internal static class GcsIndexKey
{
    /// <summary>
    /// The index key of the object at <paramref name="rawBucket"/> and <paramref name="rawKey"/>
    /// as the client sent them, still percent-encoded.
    /// </summary>
    /// <param name="store">The content store, whose shares and bucket names are read.</param>
    /// <param name="rawBucket">The bucket as sent.</param>
    /// <param name="rawKey">The key as sent.</param>
    /// <param name="caller">Who asks, on <c>gs</c>.</param>
    /// <returns>The index key, or <see langword="null"/> as <see cref="Of"/> gives it.</returns>
    public static string? OfRaw(ContentStore store, string rawBucket, string rawKey, ContentCaller caller) =>
        Of(store, Uri.UnescapeDataString(rawBucket), Uri.UnescapeDataString(rawKey), caller);

    /// <summary>
    /// The index key of the object at <paramref name="bucket"/> and <paramref name="key"/>.
    /// </summary>
    /// <param name="store">The content store, whose shares and bucket names are read.</param>
    /// <param name="bucket">The bucket, decoded.</param>
    /// <param name="key">The key, decoded.</param>
    /// <param name="caller">Who asks, on <c>gs</c>.</param>
    /// <returns>The index key, or <see langword="null"/> for a file in a share the caller may read,
    /// which lies outside the served root the index keys, or a key the index cannot hold.</returns>
    public static string? Of(ContentStore store, string bucket, string key, ContentCaller caller)
    {
        var folder = store.Buckets.FirstOrDefault(named => named.Name == bucket) is { } mapped
            ? DecodedFolder(mapped)
            : bucket;

        return store.ObjectMetadataKeyFor($"{folder}/{key}", caller);
    }

    // A content path is percent-encoded, as a request path is; the files it names, and so their
    // keys, are not. No segment decodes to a '/', which ContentBucket refuses.
    private static string DecodedFolder(ContentBucket bucket) => Uri.UnescapeDataString(bucket.ContentPath.Trim('/'));

    /// <summary>
    /// The index key of the folder object at <paramref name="bucket"/> and <paramref name="key"/>:
    /// the folder's index key, as <see cref="Of"/> gives it, and a final <c>/</c>
    /// (<see cref="ObjectMetadataIndex.StoreFolderObjectAsync(string, ObjectMetadata, ContentCaller, CancellationToken)"/>).
    /// </summary>
    /// <param name="store">The content store, whose shares and bucket names are read.</param>
    /// <param name="bucket">The bucket, decoded.</param>
    /// <param name="key">The object name, decoded, ending in <c>/</c>.</param>
    /// <param name="caller">Who asks, on <c>gs</c>.</param>
    /// <returns>The index key, or <see langword="null"/> when <see cref="Of"/> gives none for the folder.</returns>
    public static string? OfFolderObject(ContentStore store, string bucket, string key, ContentCaller caller) =>
        Of(store, bucket, key[..^1], caller) is { } folderKey ? folderKey + "/" : null;

    /// <summary>
    /// <see cref="OfFolderObject"/> for the folder <paramref name="mapping"/> reaches: behind a
    /// peer-made link, the target's key (ADR-0242 decision 8).
    /// </summary>
    /// <param name="store">The content store, whose shares and bucket names are read.</param>
    /// <param name="mapping">The mapping of the folder object's path, not a refusal.</param>
    /// <param name="target">The bucket and object name, ending in <c>/</c>, as the client sent them.</param>
    /// <param name="caller">Who asks, on <c>gs</c>.</param>
    /// <returns>The index key, or <see langword="null"/> when the index does not key the folder.</returns>
    public static string? OfFolderObjectReached(ContentStore store, ContentPathMapping mapping, GcsRequestTarget target, ContentCaller caller) =>
        store.ObjectMetadataKeyAfterLinks(mapping, OfRaw(store, target.RawBucket, target.RawName.TrimEnd('/'), caller)) is { } folderKey
            ? folderKey + "/"
            : null;
}
