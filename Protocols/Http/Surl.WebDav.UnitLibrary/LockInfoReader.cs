using System.Text;
using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>What a <c>LOCK</c> body asks for.</summary>
/// <param name="IsExclusive">Whether the scope is exclusive (otherwise shared).</param>
/// <param name="OwnerXml">The serialized <c>owner</c> element, or <see langword="null"/> when there is none.</param>
internal sealed record LockInfo(bool IsExclusive, string? OwnerXml);

/// <summary>
/// Reads a <c>LOCK</c> body (RFC 4918 sections 9.10.1 and 14.11) without ever reading a DTD or an external entity.
/// </summary>
internal static class LockInfoReader
{
    /// <summary>The most bytes the serialized <c>owner</c> element may take.</summary>
    public const int MaxOwnerBytes = 1024;

    /// <summary>
    /// Reads the body.
    /// </summary>
    /// <param name="body">The body bytes.</param>
    /// <returns>What it asks for; <see langword="null"/> when it is not a well formed <c>lockinfo</c> asking for a write lock
    /// of exclusive or shared scope, or its <c>owner</c> is over <see cref="MaxOwnerBytes"/>.</returns>
    public static LockInfo? Read(byte[] body)
    {
        if (WebDavXml.TryLoadRoot(body) is not { } root || root.Name != WebDavNames.LockInfo || !IsWriteLock(root) || ScopeIsExclusive(root) is not { } exclusive)
        {
            return null;
        }

        string? owner = root.Element(WebDavNames.Owner)?.ToString(SaveOptions.DisableFormatting);
        return owner is not null && Encoding.UTF8.GetByteCount(owner) > MaxOwnerBytes ? null : new LockInfo(exclusive, owner);
    }

    private static bool IsWriteLock(XElement root) => root.Element(WebDavNames.LockType) is { } type && IsOnly(type, WebDavNames.Write);

    // True for exclusive, false for shared, null for no scope or one that is neither.
    private static bool? ScopeIsExclusive(XElement root)
    {
        if (root.Element(WebDavNames.LockScope) is not { } scope)
        {
            return null;
        }

        return IsOnly(scope, WebDavNames.Exclusive) ? true : IsOnly(scope, WebDavNames.Shared) ? false : null;
    }

    private static bool IsOnly(XElement parent, XName name) => parent.Elements().ToList() is [var only] && only.Name == name;
}
