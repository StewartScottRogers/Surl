using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>
/// Reads a <c>PROPPATCH</c> body (RFC 4918, sections 9.2 and 14.19) without ever reading a DTD or an external entity.
/// </summary>
internal static class ProppatchBodyReader
{
    /// <summary>The most property instructions one body may hold (ADR-0213 decision 10).</summary>
    public const int MaxInstructions = PropfindBodyReader.MaxNamedProperties;

    /// <summary>
    /// Reads the body into its instructions, in order.
    /// </summary>
    /// <param name="body">The body bytes.</param>
    /// <returns>The instructions; <see langword="null"/> when the body is empty, not well formed, has a DTD, is too deep,
    /// is not a <c>propertyupdate</c> in <c>DAV:</c>, holds a child other than <c>set</c> or <c>remove</c>, a <c>set</c> or
    /// <c>remove</c> without exactly one <c>prop</c>, no property at all, or more than <see cref="MaxInstructions"/>.
    /// Never throws for a body's content.</returns>
    public static IReadOnlyList<DeadPropertyInstruction>? Read(byte[] body)
    {
        if (body.Length == 0 || WebDavXml.TryLoadRoot(body) is not { } root || root.Name != WebDavNames.PropertyUpdate)
        {
            return null;
        }

        List<DeadPropertyInstruction> instructions = [];
        foreach (XElement action in root.Elements())
        {
            if (!TryAdd(instructions, action) || instructions.Count > MaxInstructions)
            {
                return null;
            }
        }

        return instructions.Count == 0 ? null : instructions;
    }

    private static bool TryAdd(List<DeadPropertyInstruction> instructions, XElement action)
    {
        bool isSet = action.Name == WebDavNames.Set;
        XElement[] children = [.. action.Elements()];
        if ((!isSet && action.Name != WebDavNames.Remove) || children.Length != 1 || children[0].Name != WebDavNames.Prop)
        {
            return false;
        }

        instructions.AddRange(children[0].Elements().Select(property =>
            new DeadPropertyInstruction(isSet, isSet ? new XElement(property) : new XElement(property.Name))));
        return true;
    }
}
