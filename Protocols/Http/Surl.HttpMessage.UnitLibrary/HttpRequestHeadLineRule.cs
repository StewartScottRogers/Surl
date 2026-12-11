using System.Buffers;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.HttpMessage;

/// <summary>
/// The <see cref="ILineRedactionRule"/> for the lines of one HTTP/1.x or RTSP request head, and of
/// the trailer section of its chunked body: it masks the credentials of the secret fields, notes the
/// framing fields, and says when the blank line that ends the head or the trailer section has gone by
/// (ADR-0182, decisions 1 and 7, and amendment 32).
/// </summary>
internal sealed class HttpRequestHeadLineRule : ILineRedactionRule
{
    private readonly HashSet<string> secretFieldNames;
    private readonly List<HttpRequestField> framingFields = [];
    private int lineCount;
    private bool previousFieldWasSecret;
    private int minorVersion = 1;

    /// <summary>
    /// Creates a rule for <see cref="HttpWithheldHeaderNames.Credentials"/> and any further fields.
    /// </summary>
    /// <param name="additionalSecretFieldNames">Fields whose whole value is a secret, such as an API key header.</param>
    public HttpRequestHeadLineRule(IEnumerable<string> additionalSecretFieldNames)
    {
        secretFieldNames = new HashSet<string>(HttpWithheldHeaderNames.Credentials, StringComparer.OrdinalIgnoreCase);
        secretFieldNames.UnionWith(additionalSecretFieldNames);
    }

    /// <summary>
    /// Whether the blank line that ends the head, or the trailer section, has been seen since the last
    /// <see cref="StartNextHead"/> or <see cref="StartTrailerSection"/>.
    /// </summary>
    public bool FieldSectionIsComplete { get; private set; }

    /// <summary>The method of the request line of the head being read, or empty.</summary>
    public string RequestMethod { get; private set; } = string.Empty;

    /// <summary>The request target of the request line of the head being read, or empty.</summary>
    public string RequestTarget { get; private set; } = string.Empty;

    /// <summary>
    /// Whether no line of a head has been read since the last <see cref="StartNextHead"/>.
    /// </summary>
    public bool NoHeadLineRead => lineCount == 0;

    /// <summary>
    /// The framing the finished head declares.
    /// </summary>
    public HttpRequestBodyFraming Framing =>
        HttpRequestBodyFraming.Of(new HttpRequestHead("", "", new Version(1, minorVersion), framingFields));

    /// <summary>
    /// Forgets the finished head so the next bytes are read as a new request head.
    /// </summary>
    public void StartNextHead()
    {
        FieldSectionIsComplete = false;
        lineCount = 0;
        previousFieldWasSecret = false;
        minorVersion = 1;
        framingFields.Clear();
    }

    /// <summary>
    /// Reads the lines that follow as the trailer section of a chunked body (RFC 9112, section 7.1.2):
    /// every line is a field, none is a request line, and the first empty one ends the section.
    /// </summary>
    public void StartTrailerSection()
    {
        StartNextHead();

        // As though the request line had gone by.
        lineCount = 1;
    }

    /// <inheritdoc />
    public void Redact(ReadOnlySpan<byte> line, ArrayBufferWriter<byte> output)
    {
        if (line.IsEmpty)
        {
            FieldSectionIsComplete = lineCount > 0;
            return;
        }

        lineCount++;

        // A secret field stands where the request line belongs after a line too long to be shown to this rule.
        if (lineCount == 1 && !NamesSecretField(line))
        {
            minorVersion = line[^1] == (byte)'0' ? 0 : 1;
            ReadRequestLine(line);
            output.Write(line);
        }
        else if (line[0] is (byte)' ' or (byte)'\t')
        {
            RedactContinuation(line, output);
        }
        else
        {
            RedactField(line, output);
        }
    }

    /// <inheritdoc />
    public void ObserveSent(ReadOnlySpan<byte> sent)
    {
    }

    // The request line is "method SP target SP version"; a target is the second word, and a line that is not that
    // leaves the target empty, which no path claims.
    private void ReadRequestLine(ReadOnlySpan<byte> line)
    {
        var words = Encoding.Latin1.GetString(line).Split(' ');
        RequestMethod = words[0];
        RequestTarget = words.Length > 1 ? words[1] : string.Empty;
    }

    private void RedactContinuation(ReadOnlySpan<byte> line, ArrayBufferWriter<byte> output)
    {
        if (!previousFieldWasSecret)
        {
            output.Write(line);
            return;
        }

        int leading = line.Length - line.TrimStart(" \t"u8).Length;
        output.Write(line[..leading]);
        output.Write(LineBytesRedactor.SecretMask);
    }

    private void RedactField(ReadOnlySpan<byte> line, ArrayBufferWriter<byte> output)
    {
        int colon = line.IndexOf((byte)':');
        if (colon < 0)
        {
            // No field of its own: after a secret field it may be the rest of that value, broken by a bare line feed.
            RedactContinuation(line, output);
            return;
        }

        string name = FieldName(line, colon);
        ReadOnlySpan<byte> afterColon = line[(colon + 1)..];
        ReadOnlySpan<byte> value = afterColon.Trim(" \t"u8);
        if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
        {
            framingFields.Add(new HttpRequestField(name, Encoding.Latin1.GetString(value)));
        }

        previousFieldWasSecret = secretFieldNames.Contains(name);
        if (!previousFieldWasSecret || value.IsEmpty)
        {
            output.Write(line);
            return;
        }

        int valueStart = line.Length - afterColon.Length + (afterColon.Length - afterColon.TrimStart(" \t"u8).Length);
        output.Write(line[..valueStart]);
        WriteMaskedValue(name, value, output);
    }

    private static string FieldName(ReadOnlySpan<byte> line, int colon) =>
        Encoding.Latin1.GetString(line[..colon].TrimEnd(" \t"u8));

    private bool NamesSecretField(ReadOnlySpan<byte> line)
    {
        int colon = line.IndexOf((byte)':');
        return colon >= 0 && secretFieldNames.Contains(FieldName(line, colon));
    }

    private static void WriteMaskedValue(string name, ReadOnlySpan<byte> value, ArrayBufferWriter<byte> output)
    {
        int space = value.IndexOf((byte)' ');
        bool isCredentialField = HttpWithheldHeaderNames.Credentials.Contains(name, StringComparer.OrdinalIgnoreCase);
        if (isCredentialField && space > 0)
        {
            output.Write(value[..(space + 1)]);
        }

        output.Write(LineBytesRedactor.SecretMask);
    }
}
