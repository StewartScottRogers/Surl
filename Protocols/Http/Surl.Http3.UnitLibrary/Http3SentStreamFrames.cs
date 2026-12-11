using System.Buffers;
using Surl.Quic;

namespace Surl.Http3;

/// <summary>
/// Follows the HTTP/3 frames the server sent on one stream across the chunks they were written in and writes what
/// may be logged: each frame header as sent, the payload of a <c>DATA</c> frame as <c>****</c> once when the stream's
/// request was of a claimed path, and every other payload as sent (ADR-0182, amendment 38).
/// </summary>
internal sealed class Http3SentStreamFrames
{
    // A frame header is two variable-length integers of at most 8 bytes each (RFC 9114 section 7.1).
    private const int LongestFrameHeader = 16;

    private static readonly byte[] Withheld = "****"u8.ToArray();

    private byte[] partialHeader = [];
    private ulong payloadRemaining;
    private bool isWithholdingPayload;

    /// <summary>Whether the stream's next byte starts a frame, so nothing of the stream need be remembered.</summary>
    public bool IsAtFrameBoundary => partialHeader.Length == 0 && payloadRemaining == 0;

    /// <summary>Takes the stream's next sent bytes and writes what may be logged of them.</summary>
    /// <param name="sent">The bytes, in stream order.</param>
    /// <param name="withholdData">Whether the payload of a <c>DATA</c> frame is withheld.</param>
    /// <param name="output">Where the loggable bytes are appended.</param>
    public void Redact(ReadOnlySpan<byte> sent, bool withholdData, ArrayBufferWriter<byte> output)
    {
        while (sent.Length > 0)
        {
            var taken = payloadRemaining > 0 ? TakePayload(sent, output) : TakeFrameHeader(sent, withholdData, output);
            sent = sent[taken..];
        }
    }

    private int TakePayload(ReadOnlySpan<byte> sent, ArrayBufferWriter<byte> output)
    {
        var taken = (int)Math.Min(payloadRemaining, (ulong)sent.Length);
        payloadRemaining -= (ulong)taken;
        if (!isWithholdingPayload)
        {
            output.Write(sent[..taken]);
        }

        return taken;
    }

    private int TakeFrameHeader(ReadOnlySpan<byte> sent, bool withholdData, ArrayBufferWriter<byte> output)
    {
        var before = partialHeader.Length;
        byte[] header = [.. partialHeader, .. sent[..Math.Min(sent.Length, LongestFrameHeader - before)]];
        if (!QuicVariableLengthInteger.TryRead(header, out var type, out var typeLength)
            || !QuicVariableLengthInteger.TryRead(header.AsSpan(typeLength), out var length, out var lengthLength))
        {
            partialHeader = header;
            output.Write(sent);

            return sent.Length;
        }

        partialHeader = [];
        var taken = typeLength + lengthLength - before;
        output.Write(sent[..taken]);
        payloadRemaining = length;
        isWithholdingPayload = withholdData && type == Http3FrameType.Data && length > 0;
        if (isWithholdingPayload)
        {
            output.Write(Withheld);
        }

        return taken;
    }
}
