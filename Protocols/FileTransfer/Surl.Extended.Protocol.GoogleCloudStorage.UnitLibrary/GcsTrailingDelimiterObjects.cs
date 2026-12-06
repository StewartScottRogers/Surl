using Surl.Content;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>
/// The objects <c>includeTrailingDelimiter=true</c> adds to an <c>objects.list</c> page (ADR-0148,
/// amendment 4): each common prefix, which ends in the delimiter, also as an item of that name.
/// </summary>
internal static class GcsTrailingDelimiterObjects
{
    /// <summary>
    /// Adds one item for each common prefix of the page and puts every item in name order.
    /// </summary>
    /// <param name="page">The page taken from the walk.</param>
    /// <param name="objects">The page's items, in name order.</param>
    /// <param name="now">The time a prefix's item is created and updated at.</param>
    /// <returns>The page's items and a zero-length item for each common prefix, in name order.</returns>
    public static IReadOnlyList<(string Name, ObjectProperties Properties, GcsObjectDigests Digests)> Add(GcsListPage page, IReadOnlyList<(string Name, ObjectProperties Properties, GcsObjectDigests Digests)> objects, DateTimeOffset now)
    {
        using var empty = new GcsObjectHashes();
        var digests = empty.Finish();
        var properties = new ObjectProperties(ObjectMetadataIndex.DefaultContentType, null, null, null, null, [], digests.ETag, GcsGeneration.Of(now), 0, now)
        {
            Crc32c = digests.Crc32cValue,
        };

        return [.. objects.Concat(page.CommonPrefixes.Select(prefix => (prefix, properties, digests))).OrderBy(item => item.Item1, GcsNameOrder.Instance)];
    }
}
