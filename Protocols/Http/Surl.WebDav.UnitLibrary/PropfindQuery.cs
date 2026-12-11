using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>
/// What a <c>PROPFIND</c> body asks for.
/// </summary>
/// <param name="Kind">Which of the three choices it makes.</param>
/// <param name="Names">For <see cref="PropfindKind.NamedProperties"/>, the properties named, in order; otherwise empty.</param>
internal sealed record PropfindQuery(PropfindKind Kind, IReadOnlyList<XName> Names)
{
    /// <summary>
    /// The query an empty body makes: <c>allprop</c> (RFC 4918, section 9.1).
    /// </summary>
    public static readonly PropfindQuery AllProperties = new(PropfindKind.AllProperties, []);
}
