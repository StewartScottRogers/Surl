using System.Buffers.Binary;
using System.Net;

namespace Surl.TunnelIp;

/// <summary>Reads the bytes of an IPv4 packet (RFC 791). Hostile bytes give a named outcome, never an exception.</summary>
public static class Ipv4PacketReader
{
    /// <summary>The length of a header without options.</summary>
    public const int HeaderLength = 20;

    private const int MoreFragmentsAndOffsetMask = 0x3FFF;

    /// <summary>Reads one packet; bytes after the packet's total length (a tunnel pads to 16) are ignored.</summary>
    /// <param name="bytes">The bytes received.</param>
    /// <returns>The outcome, and the packet when it is accepted.</returns>
    public static Ipv4ReadResult Read(ReadOnlySpan<byte> bytes)
    {
        var rejection = FindHeaderRejection(bytes);
        if (rejection != Ipv4ReadOutcome.Accepted)
        {
            return new Ipv4ReadResult(rejection, null);
        }

        var totalLength = BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
        var packet = new Ipv4Packet(
            new IPAddress(bytes.Slice(12, 4)),
            new IPAddress(bytes.Slice(16, 4)),
            bytes[9],
            BinaryPrimitives.ReadUInt16BigEndian(bytes[4..]),
            bytes[8],
            bytes[HeaderLength..totalLength].ToArray());
        return new Ipv4ReadResult(Ipv4ReadOutcome.Accepted, packet);
    }

    private static Ipv4ReadOutcome FindHeaderRejection(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderLength)
        {
            return Ipv4ReadOutcome.Truncated;
        }

        var headerWords = bytes[0] & 0x0F;
        var totalLength = BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
        var flagsAndOffset = BinaryPrimitives.ReadUInt16BigEndian(bytes[6..]);
        if (bytes[0] >> 4 != 4)
        {
            return Ipv4ReadOutcome.NotIpv4;
        }

        if (headerWords < 5)
        {
            return Ipv4ReadOutcome.InvalidHeaderLength;
        }

        if (headerWords > 5)
        {
            return Ipv4ReadOutcome.OptionsNotSupported;
        }

        if (InternetChecksum.Compute(bytes[..HeaderLength]) != 0)
        {
            return Ipv4ReadOutcome.BadHeaderChecksum;
        }

        if (totalLength < HeaderLength || totalLength > bytes.Length)
        {
            return Ipv4ReadOutcome.TotalLengthMismatch;
        }

        return (flagsAndOffset & MoreFragmentsAndOffsetMask) != 0 ? Ipv4ReadOutcome.Fragment : Ipv4ReadOutcome.Accepted;
    }
}
