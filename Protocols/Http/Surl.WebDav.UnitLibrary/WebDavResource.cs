using System.Globalization;
using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// One resource of a multistatus answer: where it is and the live properties it has (RFC 4918, section 15).
/// </summary>
/// <param name="Href">The <c>D:href</c>.</param>
/// <param name="DisplayName">The decoded name.</param>
/// <param name="IsCollection">Whether it is a folder.</param>
/// <param name="Length">A file's length; ignored for a folder.</param>
/// <param name="LastModifiedUtc">When it was last written.</param>
/// <param name="DeadProperties">The dead properties it has, listed after the live ones; none when <see langword="null"/>.</param>
/// <param name="LockDiscovery">Its <c>lockdiscovery</c> property; when given, it and <c>supportedlock</c> are live properties
/// too. <see langword="null"/> when the server keeps no locks.</param>
internal sealed record WebDavResource(string Href, string DisplayName, bool IsCollection, long Length, DateTimeOffset LastModifiedUtc, IReadOnlyList<XElement>? DeadProperties = null, XElement? LockDiscovery = null)
{
    /// <summary>
    /// The live properties the resource has, in the order they are listed. A folder has no <c>getcontentlength</c>,
    /// <c>getcontenttype</c> or <c>getetag</c>. Each call makes new elements.
    /// </summary>
    /// <returns>The properties, each with its value.</returns>
    public IReadOnlyList<XElement> LiveProperties()
    {
        List<XElement> properties =
        [
            new(WebDavNames.ResourceType, IsCollection ? new XElement(WebDavNames.Collection) : null),
            new(WebDavNames.DisplayName, DisplayName),
        ];
        if (!IsCollection)
        {
            properties.Add(new(WebDavNames.GetContentLength, Length.ToString(CultureInfo.InvariantCulture)));
            properties.Add(new(WebDavNames.GetContentType, ContentMediaTypes.Of(DisplayName)));
        }

        properties.Add(new(WebDavNames.GetLastModified, HttpDateOf(LastModifiedUtc)));
        if (!IsCollection)
        {
            properties.Add(new(WebDavNames.GetETag, new ContentFileStatus(Length, LastModifiedUtc).StrongETag()));
        }

        if (LockDiscovery is not null)
        {
            properties.Add(WebDavLockXml.SupportedLock());
            properties.Add(new XElement(LockDiscovery));
        }

        return properties;
    }

    /// <summary>
    /// Every property the resource has: the live ones, then its dead ones in the order they were set.
    /// </summary>
    /// <returns>The properties, each with its value.</returns>
    public IReadOnlyList<XElement> AllProperties() => [.. LiveProperties(), .. DeadProperties ?? []];

    // The RFC 9110 IMF-fixdate at the second precision GET's Last-Modified has.
    private static string HttpDateOf(DateTimeOffset time) =>
        new DateTimeOffset(time.UtcTicks - (time.UtcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero)
            .ToString("r", CultureInfo.InvariantCulture);
}
