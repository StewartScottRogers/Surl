using System.Buffers.Binary;
using System.Text;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The trailers frame that ends a gRPC-Web response body (PROTOCOL-WEB "Message framing"; ADR-0116
/// amendment 2, decision 11): the byte <c>0x80</c> (the most significant bit set, an uncompressed
/// trailer), a 4-byte big-endian length, then the trailers as HTTP/1 header lines.
/// </summary>
internal static class GrpcWebTrailersFrame
{
    private const byte UncompressedTrailersFlag = 0x80;

    /// <summary>Writes the frame for <paramref name="status" />.</summary>
    /// <param name="status">The call's status: <c>grpc-status</c>, then <c>grpc-message</c> when it has a text.</param>
    /// <param name="metadata">Trailer metadata written after the status lines, names lower-cased.</param>
    /// <returns>The frame: flag, length, then each line as <c>name: value</c> and CRLF.</returns>
    public static byte[] Write(GrpcStatus status, IReadOnlyList<KeyValuePair<string, string>> metadata)
    {
        var lines = new StringBuilder().Append("grpc-status: ").Append(status.StatusValue).Append("\r\n");
        if (status.Message.Length > 0)
        {
            lines.Append("grpc-message: ").Append(status.MessageValue).Append("\r\n");
        }

        foreach (var field in metadata)
        {
            lines.Append(field.Key.ToLowerInvariant()).Append(": ").Append(field.Value).Append("\r\n");
        }

        var block = Encoding.UTF8.GetBytes(lines.ToString());
        var frame = new byte[LengthPrefixedMessage.PrefixLength + block.Length];
        frame[0] = UncompressedTrailersFlag;
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(1), (uint)block.Length);
        block.CopyTo(frame, LengthPrefixedMessage.PrefixLength);
        return frame;
    }
}
