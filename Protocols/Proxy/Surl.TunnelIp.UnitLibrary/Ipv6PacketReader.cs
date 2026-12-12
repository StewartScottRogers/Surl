using System.Buffers.Binary;
using System.Net;

namespace Surl.TunnelIp;

/// <summary>Reads the bytes of an IPv6 packet (RFC 8200 section 3). Hostile bytes give a named outcome, never an exception.</summary>
public static class Ipv6PacketReader
{
    /// <summary>The length of the fixed header.</summary>
    public const int HeaderLength = 40;

    /// <summary>Reads one packet; bytes after the header's payload length (a tunnel pads to 16) are ignored.</summary>
    /// <param name="bytes">The bytes received.</param>
    /// <returns>The outcome, and the packet when it is accepted.</returns>
    public static Ipv6ReadResult Read(ReadOnlySpan<byte> bytes)
    {
        var rejection = FindRejection(bytes);
        if (rejection != Ipv6ReadOutcome.Accepted)
        {
            return new Ipv6ReadResult(rejection, null);
        }

        var payloadLength = BinaryPrimitives.ReadUInt16BigEndian(bytes[4..]);
        var packet = new Ipv6Packet(
            new IPAddress(bytes.Slice(8, 16)),
            new IPAddress(bytes.Slice(24, 16)),
            bytes[6],
            bytes[7],
            bytes.Slice(HeaderLength, payloadLength).ToArray());
        return new Ipv6ReadResult(Ipv6ReadOutcome.Accepted, packet);
    }

    private static Ipv6ReadOutcome FindRejection(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderLength)
        {
            return Ipv6ReadOutcome.Truncated;
        }

        if (bytes[0] >> 4 != 6)
        {
            return Ipv6ReadOutcome.NotIpv6;
        }

        if (HeaderLength + BinaryPrimitives.ReadUInt16BigEndian(bytes[4..]) > bytes.Length)
        {
            return Ipv6ReadOutcome.PayloadLengthMismatch;
        }

        return bytes[6] switch
        {
            Ipv6NextHeaders.Fragment => Ipv6ReadOutcome.FragmentHeader,
            Ipv6NextHeaders.HopByHopOptions or Ipv6NextHeaders.Routing or Ipv6NextHeaders.DestinationOptions or Ipv6NextHeaders.Authentication
                => Ipv6ReadOutcome.ExtensionHeaderNotSupported,
            _ => Ipv6ReadOutcome.Accepted,
        };
    }
}
