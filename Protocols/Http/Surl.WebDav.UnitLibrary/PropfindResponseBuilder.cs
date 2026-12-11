using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>
/// Builds the <c>D:response</c> of one resource for a <c>PROPFIND</c> query (RFC 4918, sections 9.1.1 to 9.1.5).
/// </summary>
internal static class PropfindResponseBuilder
{
    private const string Found = "HTTP/1.1 200 OK";
    private const string NotFound = "HTTP/1.1 404 Not Found";

    /// <summary>
    /// Builds the response: a <c>200</c> propstat of what the query asks for and the resource has (live and dead) and, for a named
    /// property it does not have, a <c>404</c> propstat naming it.
    /// </summary>
    /// <param name="resource">The resource.</param>
    /// <param name="query">What the body asked for.</param>
    /// <returns>The <c>D:response</c> element.</returns>
    public static XElement Build(WebDavResource resource, PropfindQuery query)
    {
        IReadOnlyList<XElement> live = resource.AllProperties();
        List<XElement> propstats = [];
        switch (query.Kind)
        {
            case PropfindKind.AllProperties:
                propstats.Add(Propstat(live, Found));
                break;
            case PropfindKind.PropertyNames:
                propstats.Add(Propstat([.. live.Select(property => new XElement(property.Name))], Found));
                break;
            default:
                AddNamedPropstats(propstats, live, query.Names);
                break;
        }

        return new XElement(WebDavNames.Response, new XElement(WebDavNames.Href, resource.Href), propstats);
    }

    private static void AddNamedPropstats(List<XElement> propstats, IReadOnlyList<XElement> live, IReadOnlyList<XName> names)
    {
        List<XElement> found = [.. live.Where(property => names.Contains(property.Name))];
        List<XElement> missing = [.. names.Where(name => live.All(property => property.Name != name)).Select(name => new XElement(name))];
        if (found.Count > 0 || missing.Count == 0)
        {
            propstats.Add(Propstat(found, Found));
        }

        if (missing.Count > 0)
        {
            propstats.Add(Propstat(missing, NotFound));
        }
    }

    private static XElement Propstat(IEnumerable<XElement> properties, string status) =>
        new(WebDavNames.Propstat, new XElement(WebDavNames.Prop, properties), new XElement(WebDavNames.Status, status));
}
