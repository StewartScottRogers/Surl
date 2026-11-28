using System.Text;

namespace Surl.Extended.Protocol.Nats;

/// <summary>
/// One delivery as the protocol page writes it (ADR-0113 decision 4):
/// <c>MSG &lt;subject&gt; &lt;sid&gt; [reply-to] &lt;#bytes&gt;</c> CR LF, the payload, CR LF; or,
/// with a header block, <c>HMSG &lt;subject&gt; &lt;sid&gt; [reply-to] &lt;#header bytes&gt;
/// &lt;#total bytes&gt;</c> CR LF, the block and payload, CR LF.
/// </summary>
internal static class NatsMessageLine
{
    /// <summary>
    /// The room <c>max_payload</c> leaves below <see cref="Array.MaxLength"/> for a delivery's
    /// message line and closing CR LF (ADR-0113 amendment 1): 64 KiB.
    /// </summary>
    public const int ReservedLineBytes = 64 * 1024;

    /// <summary>
    /// The bytes of one MSG, or of one HMSG when <paramref name="withHeaders"/> is set; null, with
    /// the block and payload unread, when the whole delivery is longer than
    /// <paramref name="longestBytes"/>, which is at most what one array holds.
    /// </summary>
    public static byte[]? Encode(
        string subject,
        string sid,
        string? replyTo,
        ReadOnlySpan<byte> headerBlock,
        bool withHeaders,
        ReadOnlySpan<byte> payload,
        int longestBytes)
    {
        var line = new StringBuilder(withHeaders ? "HMSG " : "MSG ").Append(subject).Append(' ').Append(sid);
        if (replyTo is not null)
        {
            line.Append(' ').Append(replyTo);
        }

        if (withHeaders)
        {
            line.Append(' ').Append(headerBlock.Length);
        }

        var totalBytes = (long)headerBlock.Length + payload.Length;
        line.Append(' ').Append(totalBytes).Append("\r\n");
        var head = Encoding.UTF8.GetBytes(line.ToString());
        var length = head.Length + totalBytes + 2;
        if (length > longestBytes)
        {
            return null;
        }

        var bytes = new byte[length];
        head.CopyTo(bytes, 0);
        headerBlock.CopyTo(bytes.AsSpan(head.Length));
        payload.CopyTo(bytes.AsSpan(head.Length + headerBlock.Length));
        bytes[^2] = (byte)'\r';
        bytes[^1] = (byte)'\n';
        return bytes;
    }
}
