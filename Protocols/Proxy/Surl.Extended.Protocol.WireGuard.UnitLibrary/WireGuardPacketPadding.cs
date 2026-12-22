using System.Buffers.Binary;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The padding of whitepaper section 5.4.6: a packet is padded with zeros to a multiple of 16 bytes before it is sealed, and an
/// empty packet is a keepalive and stays empty. The receiver takes the padding off by the length the packet's own IP header gives.
/// </summary>
internal static class WireGuardPacketPadding
{
    private const int PaddingUnit = 16;
    private const int Ipv4MinimumHeader = 20;
    private const int Ipv6Header = 40;

    /// <summary><paramref name="packet"/> followed by zeros up to the next multiple of 16 bytes.</summary>
    public static byte[] Pad(ReadOnlySpan<byte> packet)
    {
        byte[] padded = new byte[(packet.Length + PaddingUnit - 1) / PaddingUnit * PaddingUnit];
        packet.CopyTo(padded);

        return padded;
    }

    /// <summary>
    /// <paramref name="payload"/> cut to the length its IPv4 total length or IPv6 payload length says; a payload that is not IP, or
    /// whose header claims more than it holds, is returned as it is.
    /// </summary>
    public static byte[] Trim(byte[] payload)
    {
        int length = payload.Length == 0 ? 0 : (payload[0] >> 4) switch
        {
            4 when payload.Length >= Ipv4MinimumHeader => BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(2)),
            6 when payload.Length >= Ipv6Header => Ipv6Header + BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(4)),
            _ => payload.Length,
        };

        return length >= Ipv4MinimumHeader && length < payload.Length ? payload[..length] : payload;
    }
}
