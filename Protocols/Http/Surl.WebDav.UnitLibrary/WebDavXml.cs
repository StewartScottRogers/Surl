using System.Xml;
using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>
/// Reads a request body as XML without ever reading a DTD or an external entity, within the limits of ADR-0213
/// decisions 4 and 10. Shared by the <c>PROPFIND</c> and <c>PROPPATCH</c> body readers.
/// </summary>
internal static class WebDavXml
{
    /// <summary>The most bytes a body may hold (ADR-0213 decision 4).</summary>
    public const int MaxBodyBytes = 1_048_576;

    /// <summary>The deepest element nesting accepted (ADR-0213 decision 10).</summary>
    public const int MaxElementDepth = 64;

    /// <summary>
    /// Loads the document and returns its root element.
    /// </summary>
    /// <param name="body">The body bytes.</param>
    /// <returns>The root element; <see langword="null"/> when the body is not well formed, has a DTD, or nests deeper than
    /// <see cref="MaxElementDepth"/>. Never throws for a body's content.</returns>
    public static XElement? TryLoadRoot(byte[] body)
    {
        try
        {
            return IsWithinLimits(body) ? Load(body).Root : null;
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
}
