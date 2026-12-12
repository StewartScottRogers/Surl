using System.Globalization;
using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>
/// The XML of a lock: <c>activelock</c>, <c>lockdiscovery</c> and <c>supportedlock</c> (RFC 4918 sections 14 and 15).
/// </summary>
internal static class WebDavLockXml
{
    /// <summary>The <c>activelock</c> of a lock, with the timeout it has left at <paramref name="now"/>.</summary>
    /// <param name="held">The lock.</param>
    /// <param name="now">The instant of the injected clock.</param>
    /// <returns>The element.</returns>
    public static XElement ActiveLock(WebDavLock held, DateTimeOffset now)
    {
        long left = Math.Max(0, (long)Math.Ceiling((held.Expires - now).TotalSeconds));
        return new XElement(
            WebDavNames.ActiveLock,
            new XElement(WebDavNames.LockType, new XElement(WebDavNames.Write)),
            new XElement(WebDavNames.LockScope, new XElement(held.IsExclusive ? WebDavNames.Exclusive : WebDavNames.Shared)),
            new XElement(WebDavNames.Depth, held.IsDeep ? "infinity" : "0"),
            held.OwnerXml is null ? null : XElement.Parse(held.OwnerXml),
            new XElement(WebDavNames.Timeout, "Second-" + left.ToString(CultureInfo.InvariantCulture)),
            new XElement(WebDavNames.LockToken, new XElement(WebDavNames.Href, held.Token)),
            new XElement(WebDavNames.LockRoot, new XElement(WebDavNames.Href, held.Key)));
    }

    /// <summary>The <c>lockdiscovery</c> property of a resource.</summary>
    /// <param name="locks">The locks on it.</param>
    /// <param name="now">The instant of the injected clock.</param>
    /// <returns>The property.</returns>
    public static XElement LockDiscovery(IEnumerable<WebDavLock> locks, DateTimeOffset now) =>
        new(WebDavNames.LockDiscovery, locks.Select(held => ActiveLock(held, now)));

    /// <summary>The <c>supportedlock</c> property: exclusive and shared write locks.</summary>
    /// <returns>The property.</returns>
    public static XElement SupportedLock() =>
        new(WebDavNames.SupportedLock, Entry(WebDavNames.Exclusive), Entry(WebDavNames.Shared));

    private static XElement Entry(XName scope) =>
        new(WebDavNames.LockEntry, new XElement(WebDavNames.LockScope, new XElement(scope)), new XElement(WebDavNames.LockType, new XElement(WebDavNames.Write)));
}
