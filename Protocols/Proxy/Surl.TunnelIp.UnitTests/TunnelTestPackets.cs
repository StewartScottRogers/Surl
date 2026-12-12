using System.Net;

namespace Surl.TunnelIp;

/// <summary>Packets written by hand from the RFCs, each field commented; every checksum was summed by hand, not by the library.</summary>
internal static class TunnelTestPackets
{
    internal static readonly IPAddress Client = IPAddress.Parse("10.77.0.2");
    internal static readonly IPAddress Tunnel = IPAddress.Parse("10.77.0.1");

    /// <summary>An IPv4 packet carrying a UDP datagram "hi" from 10.77.0.2:40000 to 10.77.0.1:5353 (RFC 791, RFC 768).</summary>
    internal static byte[] UdpPacket() =>
    [
        0x45,                   // version 4, header length 5 words
        0x00,                   // type of service
        0x00, 0x1E,             // total length 30 = 20 + 8 + 2
        0x12, 0x34,             // identification
        0x40, 0x00,             // flags: Don't Fragment; fragment offset 0
        0x40,                   // time to live 64
        0x11,                   // protocol 17, UDP
        0x13, 0xFF,             // header checksum
        0x0A, 0x4D, 0x00, 0x02, // source 10.77.0.2
        0x0A, 0x4D, 0x00, 0x01, // destination 10.77.0.1
        0x9C, 0x40,             // UDP source port 40000
        0x14, 0xE9,             // UDP destination port 5353
        0x00, 0x0A,             // UDP length 10
        0xD1, 0xAA,             // UDP checksum over pseudo-header, header and data
        0x68, 0x69,             // data "hi"
    ];

    /// <summary>An IPv4 packet carrying an ICMP echo request (identifier 1, sequence 2, data "ab") from 10.77.0.2 to 10.77.0.1.</summary>
    internal static byte[] EchoRequestPacket() =>
    [
        0x45, 0x00, 0x00, 0x1E, // version 4, header 5 words, TOS 0, total length 30
        0x00, 0x01,             // identification 1
        0x40, 0x00,             // Don't Fragment
        0x40, 0x01,             // time to live 64, protocol 1, ICMP
        0x26, 0x42,             // header checksum
        0x0A, 0x4D, 0x00, 0x02, // source 10.77.0.2
        0x0A, 0x4D, 0x00, 0x01, // destination 10.77.0.1
        .. EchoRequestMessage(),
    ];

    /// <summary>The ICMP echo request of RFC 792: type 8, code 0, checksum, identifier 1, sequence 2, data "ab".</summary>
    internal static byte[] EchoRequestMessage() => [0x08, 0x00, 0x96, 0x9A, 0x00, 0x01, 0x00, 0x02, 0x61, 0x62];

    /// <summary>The echo reply to <see cref="EchoRequestMessage"/>: type 0, the rest as it was.</summary>
    internal static byte[] EchoReplyMessage() => [0x00, 0x00, 0x9E, 0x9A, 0x00, 0x01, 0x00, 0x02, 0x61, 0x62];

    /// <summary>Sets the header checksum of a 20-byte header to what its other bytes sum to, after a test changed a field.</summary>
    internal static byte[] WithCorrectHeaderChecksum(byte[] packet)
    {
        packet[10] = 0;
        packet[11] = 0;
        var checksum = InternetChecksum.Compute(packet.AsSpan(0, 20));
        packet[10] = (byte)(checksum >> 8);
        packet[11] = (byte)checksum;
        return packet;
    }
}
