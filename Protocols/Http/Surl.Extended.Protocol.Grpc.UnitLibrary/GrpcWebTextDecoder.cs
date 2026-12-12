using System.Buffers;
using System.Buffers.Text;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// Decodes a <c>grpc-web-text</c> request body as it arrives (PROTOCOL-WEB "Text-encoded (response)
/// streams"; ADR-0116 amendment 2, decision 12): standard base64 (RFC 4648 section 4) in groups of 4
/// characters, padding allowed to end a group anywhere with decoding going on after it. A character
/// outside the alphabet, a malformed group or a body that ends inside a group is
/// <see cref="GrpcStatus.RequestMessageDidNotParse" />, and the encoded body is bounded so base64 is not
/// a way past <c>--max-filesize</c>.
/// </summary>
/// <param name="maximumDecodedLength">The longest the decoded body may be (<c>--max-filesize</c>).</param>
internal sealed class GrpcWebTextDecoder(long maximumDecodedLength)
{
    private const int GroupLength = 4;

    private readonly long maximumEncodedLength = EncodedBound(maximumDecodedLength);
    private readonly byte[] group = new byte[GroupLength];
    private int groupFill;
    private long encodedLength;

    /// <summary>Decodes the next piece of the body.</summary>
    /// <param name="piece">The characters as they arrived, split anywhere.</param>
    /// <returns>The bytes of every group the piece completed.</returns>
    /// <exception cref="GrpcCallException">A malformed group, or the body past its bound.</exception>
    public byte[] Decode(ReadOnlySpan<byte> piece)
    {
        encodedLength += piece.Length;
        if (encodedLength > maximumEncodedLength)
        {
            throw new GrpcCallException(GrpcStatus.CallLargerThanTheLimit);
        }

        var decoded = new ArrayBufferWriter<byte>();
        foreach (var character in piece)
        {
            group[groupFill++] = character;
            if (groupFill == GroupLength)
            {
                DecodeGroup(decoded);
                groupFill = 0;
            }
        }

        return decoded.WrittenSpan.ToArray();
    }

    /// <summary>Checks the body ended on a whole group.</summary>
    /// <exception cref="GrpcCallException">The body ended inside a group.</exception>
    public void Complete()
    {
        if (groupFill > 0)
        {
            throw new GrpcCallException(GrpcStatus.RequestMessageDidNotParse);
        }
    }

    // The base64 of n bytes is 4 * ceil(n / 3) characters; a bound past what a long holds is no bound.
    internal static long EncodedBound(long decodedLength) =>
        decodedLength >= long.MaxValue / 2 ? long.MaxValue : (decodedLength + 2) / 3 * GroupLength;

    private void DecodeGroup(ArrayBufferWriter<byte> decoded)
    {
        var destination = decoded.GetSpan(3);
        if (Base64.DecodeFromUtf8(group, destination, out _, out var written, isFinalBlock: true) != OperationStatus.Done)
        {
            throw new GrpcCallException(GrpcStatus.RequestMessageDidNotParse);
        }

        decoded.Advance(written);
    }
}
