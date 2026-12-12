using System.Text;

namespace Surl.ObliviousHttp;

/// <summary>
/// Writes Binary HTTP messages (RFC 9292), known-length or indeterminate-length. It writes no padding and omits nothing: every
/// field section and the content are written in full. A message the RFC calls invalid is a caller's bug and throws.
/// </summary>
public static class BinaryHttpWriter
{
    /// <summary>Writes a request.</summary>
    /// <param name="request">The request; its method and scheme must be tokens and its fields valid.</param>
    /// <param name="kind">Which layout to write.</param>
    /// <returns>The message bytes.</returns>
    /// <exception cref="ArgumentException">The request would be an invalid Binary HTTP message, or holds a character above U+00FF.</exception>
    public static byte[] WriteRequest(BinaryHttpRequest request, BinaryHttpLengthKind kind)
    {
        ArgumentNullException.ThrowIfNull(request);
        ThrowIfMalformed(BinaryHttpFieldRules.ValidateRequestControlData(request.Method, request.Scheme));
        var indeterminate = kind == BinaryHttpLengthKind.Indeterminate;
        using var output = new MemoryStream();
        VariableLengthInteger.Write(output, indeterminate ? 2UL : 0UL);
        WriteText(output, request.Method);
        WriteText(output, request.Scheme);
        WriteText(output, request.Authority);
        WriteText(output, request.Path);
        WriteBody(output, request.Fields, request.Content.Span, request.Trailers, indeterminate);
        return output.ToArray();
    }

    /// <summary>Writes a response with its informational responses and trailers.</summary>
    /// <param name="response">The response.</param>
    /// <param name="kind">Which layout to write.</param>
    /// <returns>The message bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An informational status is not 100 to 199 or the final status is not 200 to 599.</exception>
    /// <exception cref="ArgumentException">The response would be an invalid Binary HTTP message, or holds a character above U+00FF.</exception>
    public static byte[] WriteResponse(BinaryHttpResponse response, BinaryHttpLengthKind kind)
    {
        ArgumentNullException.ThrowIfNull(response);
        var indeterminate = kind == BinaryHttpLengthKind.Indeterminate;
        using var output = new MemoryStream();
        VariableLengthInteger.Write(output, indeterminate ? 3UL : 1UL);
        foreach (var informational in response.InformationalResponses)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(informational.Status, 100);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(informational.Status, 199);
            VariableLengthInteger.Write(output, (ulong)informational.Status);
            WriteFieldSection(output, informational.Fields, indeterminate, pseudoFieldsAllowed: true);
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(response.Status, 200);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(response.Status, 599);
        VariableLengthInteger.Write(output, (ulong)response.Status);
        WriteBody(output, response.Fields, response.Content.Span, response.Trailers, indeterminate);
        return output.ToArray();
    }

    private static void WriteBody(
        MemoryStream output,
        IReadOnlyList<BinaryHttpField> fields,
        ReadOnlySpan<byte> content,
        IReadOnlyList<BinaryHttpField> trailers,
        bool indeterminate)
    {
        WriteFieldSection(output, fields, indeterminate, pseudoFieldsAllowed: true);
        if (!indeterminate || !content.IsEmpty)
        {
            VariableLengthInteger.Write(output, (ulong)content.Length);
            output.Write(content);
        }

        if (indeterminate)
        {
            VariableLengthInteger.Write(output, 0);
        }

        WriteFieldSection(output, trailers, indeterminate, pseudoFieldsAllowed: false);
    }

    private static void WriteFieldSection(MemoryStream output, IReadOnlyList<BinaryHttpField> fields, bool indeterminate, bool pseudoFieldsAllowed)
    {
        using var knownLengthLines = new MemoryStream();
        var lines = indeterminate ? output : knownLengthLines;
        var ordinaryFieldSeen = false;
        foreach (var field in fields)
        {
            ThrowIfMalformed(BinaryHttpFieldRules.ValidateField(field, pseudoFieldsAllowed, ref ordinaryFieldSeen));
            WriteText(lines, field.Name);
            WriteText(lines, field.Value);
        }

        if (indeterminate)
        {
            VariableLengthInteger.Write(output, 0);
            return;
        }

        VariableLengthInteger.Write(output, (ulong)knownLengthLines.Length);
        knownLengthLines.WriteTo(output);
    }

    private static void WriteText(Stream output, string text)
    {
        if (text.Any(character => character > 0xFF))
        {
            throw new ArgumentException("A Binary HTTP text part may hold only characters up to U+00FF.", nameof(text));
        }

        VariableLengthInteger.Write(output, (ulong)text.Length);
        output.Write(Encoding.Latin1.GetBytes(text));
    }

    private static void ThrowIfMalformed(BinaryHttpMalformation malformation)
    {
        if (malformation != BinaryHttpMalformation.None)
        {
            throw new ArgumentException($"The message would be invalid Binary HTTP ({malformation}).");
        }
    }
}
