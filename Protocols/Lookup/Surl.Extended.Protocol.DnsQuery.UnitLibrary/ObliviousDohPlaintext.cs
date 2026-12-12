using System.Buffers.Binary;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>The <c>ObliviousDoHMessagePlaintext</c> of RFC 9230 section 6.1: a DNS message and zero padding, each with a two-byte length.</summary>
internal static class ObliviousDohPlaintext
{
    /// <summary>The block a response's plaintext is padded to a multiple of (RFC 8467's response block length, ADR-0222 decision 3).</summary>
    internal const int ResponseBlockSize = 468;

    /// <summary>Writes <paramref name="dnsMessage" /> then zeros so the whole is a multiple of <see cref="ResponseBlockSize" />.</summary>
    internal static byte[] WritePadded(ReadOnlySpan<byte> dnsMessage)
    {
        int unpadded = 4 + dnsMessage.Length;
        int padding = (ResponseBlockSize - (unpadded % ResponseBlockSize)) % ResponseBlockSize;
        byte[] bytes = new byte[unpadded + padding];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)dnsMessage.Length);
        dnsMessage.CopyTo(bytes.AsSpan(2));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2 + dnsMessage.Length), (ushort)padding);
        return bytes;
    }

    /// <summary>Reads the plaintext; the padding must be all zeros and nothing may follow it.</summary>
    internal static ObliviousDohOpenResult TryRead(ReadOnlySpan<byte> plaintext, out byte[] dnsMessage)
    {
        dnsMessage = [];
        if (plaintext.Length < 2)
        {
            return ObliviousDohOpenResult.MalformedDnsMessage;
        }

        int messageLength = BinaryPrimitives.ReadUInt16BigEndian(plaintext);
        if (messageLength == 0 || plaintext.Length < 4 + messageLength)
        {
            return ObliviousDohOpenResult.MalformedDnsMessage;
        }

        int paddingLength = BinaryPrimitives.ReadUInt16BigEndian(plaintext[(2 + messageLength)..]);
        if (plaintext.Length != 4 + messageLength + paddingLength)
        {
            return ObliviousDohOpenResult.MalformedDnsMessage;
        }

        if (plaintext[(4 + messageLength)..].IndexOfAnyExcept((byte)0) >= 0)
        {
            return ObliviousDohOpenResult.BadPadding;
        }

        dnsMessage = plaintext.Slice(2, messageLength).ToArray();
        return ObliviousDohOpenResult.Opened;
    }
}
