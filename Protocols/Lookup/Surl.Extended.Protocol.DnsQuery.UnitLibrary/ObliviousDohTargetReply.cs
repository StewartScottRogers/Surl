using System.Globalization;
using System.Text;
using Surl.HttpMessage;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// What an Oblivious DoH proxy has read of a target's HTTP/1.1 answer so far (RFC 9112 section 6): <see cref="Status"/>,
/// <see cref="ContentType"/> and <see cref="Body"/> once <see cref="State"/> is <see cref="ObliviousDohTargetReplyState.Complete"/>.
/// The body is delimited by <c>Content-Length</c> or, without one, by the target closing the connection; a chunked or interim
/// answer is unreadable.
/// </summary>
/// <param name="State">Whether the answer is whole, needs more bytes or cannot be read.</param>
/// <param name="Status">The target's status, when complete.</param>
/// <param name="ContentType">The target's <c>Content-Type</c>, when complete and it sent one.</param>
/// <param name="Body">The target's body, when complete.</param>
public sealed record ObliviousDohTargetReply(ObliviousDohTargetReplyState State, HttpStatus? Status = null, string? ContentType = null, byte[]? Body = null)
{
    /// <summary>The longest head accepted.</summary>
    public const int MaxHeadLength = 16 * 1024;

    /// <summary>The most bytes a reply can need: the longest head, its terminator and the longest Oblivious DoH message.</summary>
    public const int MaxLength = MaxHeadLength + 4 + DnsOverHttpsHandler.MaxObliviousMessageLength;

    private static readonly ObliviousDohTargetReply NeedsMore = new(ObliviousDohTargetReplyState.NeedsMore);
    private static readonly ObliviousDohTargetReply Unreadable = new(ObliviousDohTargetReplyState.Unreadable);

    /// <summary>Reads what has arrived of a target's answer.</summary>
    /// <param name="received">Every byte received so far.</param>
    /// <param name="peerClosed">Whether the target has closed its side, so no more bytes will come.</param>
    /// <returns>The answer, or why it is not yet one.</returns>
    public static ObliviousDohTargetReply Read(ReadOnlySpan<byte> received, bool peerClosed)
    {
        var headEnd = received.IndexOf("\r\n\r\n"u8);
        if (headEnd < 0)
        {
            return received.Length > MaxHeadLength || peerClosed ? Unreadable : NeedsMore;
        }

        if (headEnd > MaxHeadLength || ReadHead(Encoding.Latin1.GetString(received[..headEnd])) is not { } head)
        {
            return Unreadable;
        }

        return ReadBody(head, received[(headEnd + 4)..], peerClosed);
    }

    private static ObliviousDohTargetReply ReadBody(Head head, ReadOnlySpan<byte> body, bool peerClosed)
    {
        var limit = head.ContentLength ?? DnsOverHttpsHandler.MaxObliviousMessageLength;
        if (limit > DnsOverHttpsHandler.MaxObliviousMessageLength || (head.ContentLength is null && body.Length > limit))
        {
            return Unreadable;
        }

        var isWhole = head.ContentLength is { } length ? body.Length >= length : peerClosed;
        if (isWhole)
        {
            return new ObliviousDohTargetReply(ObliviousDohTargetReplyState.Complete, head.Status, head.ContentType, head.ContentLength is null ? body.ToArray() : body[..limit].ToArray());
        }

        return peerClosed ? Unreadable : NeedsMore;
    }

    private static Head? ReadHead(string text)
    {
        var lines = text.Split("\r\n");
        var statusLine = lines[0].Split(' ', 3);
        if (statusLine.Length < 2 || !statusLine[0].StartsWith("HTTP/1.", StringComparison.Ordinal)
            || !int.TryParse(statusLine[1], NumberStyles.None, CultureInfo.InvariantCulture, out var code) || code is < 200 or > 599)
        {
            return null;
        }

        string? contentType = null;
        int? contentLength = null;
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || !TryTakeField(line[..colon].Trim(), line[(colon + 1)..].Trim(), ref contentType, ref contentLength))
            {
                return null;
            }
        }

        return new Head(new HttpStatus(code, statusLine.Length == 3 ? statusLine[2] : string.Empty), contentType, contentLength);
    }

    // False when the field makes the answer unreadable: a transfer coding, or a Content-Length that is not one number once.
    private static bool TryTakeField(string name, string value, ref string? contentType, ref int? contentLength)
    {
        if (name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
        {
            contentType ??= value;
        }

        if (!name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (contentLength is not null || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var length))
        {
            return false;
        }

        contentLength = length;

        return true;
    }

    private sealed record Head(HttpStatus Status, string? ContentType, int? ContentLength);
}
