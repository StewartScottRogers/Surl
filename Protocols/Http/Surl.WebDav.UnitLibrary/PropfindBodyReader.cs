using System.Xml;
using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>
/// Reads a <c>PROPFIND</c> body (RFC 4918, sections 9.1 and 14.20) without ever reading a DTD or an external entity.
/// </summary>
internal static class PropfindBodyReader
{
    /// <summary>The most bytes a body may hold (ADR-0213 decision 4).</summary>
    public const int MaxBodyBytes = 1_048_576;

    /// <summary>The deepest element nesting accepted (ADR-0213 decision 10).</summary>
    public const int MaxElementDepth = 64;

    /// <summary>The most properties one <c>prop</c> element may name (ADR-0213 decision 10).</summary>
    public const int MaxNamedProperties = 1000;

    /// <summary>
    /// Reads the body.
    /// </summary>
    /// <param name="body">The body bytes; empty is <c>allprop</c>.</param>
    /// <returns>What it asks for; <see langword="null"/> when it is not well formed, has a DTD, is too deep, is not a
    /// <c>propfind</c> in <c>DAV:</c>, or holds other than exactly one of <c>allprop</c>, <c>propname</c> and <c>prop</c>.
    /// Never throws for a body's content.</returns>
    public static PropfindQuery? Read(byte[] body)
    {
        if (body.Length == 0)
        {
            return PropfindQuery.AllProperties;
        }

        try
        {
            return IsWithinLimits(body) ? ToQuery(Load(body).Root!) : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static XmlReaderSettings Settings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = MaxBodyBytes,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    // A first pass over the bytes that also proves them well formed, so the second never builds a deep tree.
    private static bool IsWithinLimits(byte[] body)
    {
        using var stream = new MemoryStream(body, writable: false);
        using var reader = XmlReader.Create(stream, Settings());
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Depth >= MaxElementDepth)
            {
                return false;
            }
        }

        return true;
    }

    private static XDocument Load(byte[] body)
    {
        using var stream = new MemoryStream(body, writable: false);
        using var reader = XmlReader.Create(stream, Settings());
        return XDocument.Load(reader);
    }

    private static PropfindQuery? ToQuery(XElement root)
    {
        if (root.Name != WebDavNames.Propfind)
        {
            return null;
        }

        var choices = root.Elements().ToList();
        return choices.Count == 1 ? ToQueryOfChoice(choices[0]) : null;
    }

    private static PropfindQuery? ToQueryOfChoice(XElement choice)
    {
        if (choice.Name == WebDavNames.AllProp)
        {
            return PropfindQuery.AllProperties;
        }

        if (choice.Name == WebDavNames.PropName)
        {
            return new PropfindQuery(PropfindKind.PropertyNames, []);
        }

        return choice.Name == WebDavNames.Prop && choice.Elements().Count() <= MaxNamedProperties
            ? new PropfindQuery(PropfindKind.NamedProperties, [.. choice.Elements().Select(property => property.Name)])
            : null;
    }
}
