using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>
/// The names of RFC 4918's XML elements (section 14) and live properties (section 15) the library reads and writes.
/// </summary>
internal static class WebDavNames
{
    public const string Prefix = "D";

    public static readonly XNamespace Dav = "DAV:";

    public static readonly XName Propfind = Dav + "propfind";
    public static readonly XName AllProp = Dav + "allprop";
    public static readonly XName PropName = Dav + "propname";
    public static readonly XName Prop = Dav + "prop";

    public static readonly XName Multistatus = Dav + "multistatus";
    public static readonly XName Response = Dav + "response";
    public static readonly XName Href = Dav + "href";
    public static readonly XName Propstat = Dav + "propstat";
    public static readonly XName Status = Dav + "status";

    public static readonly XName Error = Dav + "error";
    public static readonly XName PropfindFiniteDepth = Dav + "propfind-finite-depth";
    public static readonly XName CannotModifyProtectedProperty = Dav + "cannot-modify-protected-property";

    public static readonly XName PropertyUpdate = Dav + "propertyupdate";
    public static readonly XName Set = Dav + "set";
    public static readonly XName Remove = Dav + "remove";

    public static readonly XName ResourceType = Dav + "resourcetype";
    public static readonly XName Collection = Dav + "collection";
    public static readonly XName DisplayName = Dav + "displayname";
    public static readonly XName GetContentLength = Dav + "getcontentlength";
    public static readonly XName GetContentType = Dav + "getcontenttype";
    public static readonly XName GetLastModified = Dav + "getlastmodified";
    public static readonly XName GetETag = Dav + "getetag";
}
