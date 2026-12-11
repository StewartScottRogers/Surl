using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>
/// Writes the <c>207 Multi-Status</c> body (RFC 4918, section 13) and the one <c>403</c> precondition body.
/// </summary>
internal static class MultistatusWriter
{
    /// <summary>
    /// Writes a <c>multistatus</c> document.
    /// </summary>
    /// <param name="responses">The <c>D:response</c> elements, in order.</param>
    /// <returns>UTF-8 bytes without a byte order mark.</returns>
    public static byte[] Write(IEnumerable<XElement> responses) => Serialize(Document(WebDavNames.Multistatus, responses));

    /// <summary>
    /// Writes <c>&lt;D:error&gt;&lt;D:propfind-finite-depth/&gt;&lt;/D:error&gt;</c> (RFC 4918, section 9.1).
    /// </summary>
    /// <returns>UTF-8 bytes without a byte order mark.</returns>
    public static byte[] WriteFiniteDepthPrecondition() =>
        Serialize(Document(WebDavNames.Error, [new XElement(WebDavNames.PropfindFiniteDepth)]));

    private static XDocument Document(XName rootName, IEnumerable<XElement> children) =>
        new(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(rootName, new XAttribute(XNamespace.Xmlns + WebDavNames.Prefix, WebDavNames.Dav.NamespaceName), children));

    private static byte[] Serialize(XDocument document)
    {
        using var stream = new MemoryStream();
        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), Indent = false };
        using (var writer = XmlWriter.Create(stream, settings))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }
}
