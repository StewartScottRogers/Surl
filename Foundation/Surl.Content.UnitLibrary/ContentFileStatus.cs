using System.Globalization;

namespace Surl.Content;

/// <summary>
/// The size and last modification time of a file in the served root.
/// </summary>
/// <param name="Length">The file's length in bytes.</param>
/// <param name="LastModifiedUtc">When the file was last written, in UTC.</param>
public sealed record ContentFileStatus(long Length, DateTimeOffset LastModifiedUtc)
{
    /// <summary>
    /// Whether the file is read-only (ADR-0198 decision 5).
    /// </summary>
    public bool IsReadOnly { get; init; }

    /// <summary>
    /// The entry's owner ID, a record of the content store's own and never the host's; 0 until set
    /// (ADR-0241 decision 2).
    /// </summary>
    public uint OwnerId { get; init; }

    /// <summary>The entry's group ID, as <see cref="OwnerId"/> is its owner's.</summary>
    public uint GroupId { get; init; }

    /// <summary>
    /// Formats the file's strong entity-tag: its last-write time in UTC ticks and its length, each in
    /// lower-case hexadecimal, joined by <c>-</c> and in double quotes (ADR-0184 decision 2).
    /// </summary>
    /// <remarks>
    /// The one place the tag is made, so the HTTP server's <c>ETag</c> field and WebDAV's
    /// <c>getetag</c> property (ADR-0213 decision 4) cannot disagree. It reads no body and the time
    /// is not clamped to the clock.
    /// </remarks>
    /// <returns>The tag, quotes included.</returns>
    public string StrongETag() =>
        string.Create(CultureInfo.InvariantCulture, $"\"{LastModifiedUtc.UtcTicks:x}-{Length:x}\"");
}
