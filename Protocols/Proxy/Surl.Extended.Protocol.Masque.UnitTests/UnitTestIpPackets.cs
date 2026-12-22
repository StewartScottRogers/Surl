using System.Buffers.Binary;
using System.Net;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// Writes and picks apart the IPv4 packets of RFC 791, the UDP datagrams of RFC 768 and the ICMP messages of RFC 792 by hand,
/// with its own RFC 1071 checksum, so the tests do not lean on the codecs they check.
/// </summary>
internal static class UnitTestIpPackets
{
    public const string Client = "10.78.0.2";
    public const string Proxy = "10.78.0.1";

    /// <summary>The RFC 1071 checksum: the ones' complement of the ones' complement sum of 16-bit words.</summary>
    public static ushort Checksum(byte[] bytes, uint initial = 0)
    {
        var sum = initial;
        for (var index = 0; index < bytes.Length; index += 2)
        {
            sum += (uint)((bytes[index] << 8) | (index + 1 < bytes.Length ? bytes[index + 1] : 0));
        }

        while (sum >> 16 != 0)
        {
            sum = (sum & 0xFFFF) + (sum >> 16);
        }

        return (ushort)~sum;
    }

    /// <summary>An IPv4 header of 20 bytes (or <paramref name="ihl"/> words) and <paramref name="payload"/>, with a correct header checksum unless told otherwise.</summary>
    public static byte[] Ipv4(byte protocol, string source, string destination, byte[] payload, byte ttl = 64, ushort flagsAndOffset = 0x4000, int version = 4, int ihl = 5, bool breakChecksum = false, int totalLengthDelta = 0)
    {
        var header = new byte[ihl * 4];
        header[0] = (byte)((version << 4) | ihl);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2), (ushort)(header.Length + payload.Length + totalLengthDelta));
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), 0x1234);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(6), flagsAndOffset);
        header[8] = ttl;
        header[9] = protocol;
        IPAddress.Parse(source).TryWriteBytes(header.AsSpan(12), out _);
        IPAddress.Parse(destination).TryWriteBytes(header.AsSpan(16), out _);
        var checksum = Checksum(header);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10), breakChecksum ? (ushort)(checksum ^ 0x00FF) : checksum);
        return [.. header, .. payload];
    }

    /// <summary>A UDP datagram with the checksum over the IPv4 pseudo-header (RFC 768).</summary>
    public static byte[] Udp(ushort sourcePort, ushort destinationPort, byte[] payload, string source, string destination, bool breakChecksum = false)
    {
        var datagram = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt16BigEndian(datagram, sourcePort);
        BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(2), destinationPort);
        BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(4), (ushort)datagram.Length);
        payload.CopyTo(datagram, 8);
        var checksum = Checksum(datagram, PseudoHeaderSum(17, datagram.Length, source, destination));
        checksum = checksum == 0 ? (ushort)0xFFFF : checksum;
        BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(6), breakChecksum ? (ushort)(checksum ^ 0x00FF) : checksum);
        return datagram;
    }

    /// <summary>The whole IPv4 packet of a UDP datagram.</summary>
    public static byte[] UdpPacket(ushort sourcePort, ushort destinationPort, byte[] payload, string source = Client, string destination = "127.0.0.1", byte ttl = 64) =>
        Ipv4(17, source, destination, Udp(sourcePort, destinationPort, payload, source, destination), ttl);

    /// <summary>An ICMP echo request (RFC 792) of identifier 0x0102 and sequence number 0x0003.</summary>
    public static byte[] EchoRequest(byte[] data)
    {
        byte[] message = [8, 0, 0, 0, 0x01, 0x02, 0x00, 0x03, .. data];
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), Checksum(message));
        return message;
    }

    /// <summary>An HTTP Datagram payload of context ID 0 and <paramref name="packet"/>.</summary>
    public static byte[] InDatagram(byte[] packet) => [0x00, .. packet];

    /// <summary>The sum of the IPv4 pseudo-header of RFC 768 for a payload of <paramref name="length"/> bytes.</summary>
    public static uint PseudoHeaderSum(byte protocol, int length, string source, string destination)
    {
        var addresses = IPAddress.Parse(source).GetAddressBytes().Concat(IPAddress.Parse(destination).GetAddressBytes()).ToArray();
        uint sum = 0;
        for (var index = 0; index < addresses.Length; index += 2)
        {
            sum += (uint)((addresses[index] << 8) | addresses[index + 1]);
        }

        return sum + protocol + (uint)length;
    }

    /// <summary>One IPv4 packet the tunnel sent, checked and picked apart.</summary>
    /// <param name="Source">The source address.</param>
    /// <param name="Destination">The destination address.</param>
    /// <param name="Protocol">The IP protocol.</param>
    /// <param name="TimeToLive">The time to live.</param>
    /// <param name="Payload">The bytes after the header.</param>
    public sealed record Parsed(string Source, string Destination, byte Protocol, byte TimeToLive, byte[] Payload)
    {
        /// <summary>The ICMP type.</summary>
        public byte IcmpType => Payload[0];

        /// <summary>The ICMP code.</summary>
        public byte IcmpCode => Payload[1];
    }

    /// <summary>Picks apart the HTTP Datagram payload the tunnel sent, asserting context ID 0 and a correct header checksum.</summary>
    public static Parsed Parse(byte[] httpDatagramPayload)
    {
        Assert.AreEqual(0, httpDatagramPayload[0], "Context ID 0.");
        var packet = httpDatagramPayload[1..];
        Assert.AreEqual(0x45, packet[0]);
        Assert.AreEqual(packet.Length, BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(2)));
        Assert.AreEqual(0, Checksum(packet[..20]), "The header checksum holds.");
        return new Parsed(new IPAddress(packet[12..16]).ToString(), new IPAddress(packet[16..20]).ToString(), packet[9], packet[8], packet[20..]);
    }

    /// <summary>Asserts a UDP datagram's checksum holds over the pseudo-header, and returns its fields.</summary>
    public static (ushort SourcePort, ushort DestinationPort, byte[] Payload) ParseUdp(Parsed packet)
    {
        Assert.AreEqual(17, packet.Protocol);
        Assert.AreEqual(0, Checksum(packet.Payload, PseudoHeaderSum(17, packet.Payload.Length, packet.Source, packet.Destination)), "The UDP checksum holds.");
        return (BinaryPrimitives.ReadUInt16BigEndian(packet.Payload), BinaryPrimitives.ReadUInt16BigEndian(packet.Payload.AsSpan(2)), packet.Payload[8..]);
    }

    public const string Client6 = "fd78::2";
    public const string Proxy6 = "fd78::1";

    /// <summary>An IPv6 header of 40 bytes (RFC 8200 section 3) and <paramref name="payload"/>.</summary>
    public static byte[] Ipv6(byte nextHeader, string source, string destination, byte[] payload, byte hopLimit = 64, int version = 6, int payloadLengthDelta = 0)
    {
        var header = new byte[40];
        header[0] = (byte)(version << 4);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)(payload.Length + payloadLengthDelta));
        header[6] = nextHeader;
        header[7] = hopLimit;
        IPAddress.Parse(source).TryWriteBytes(header.AsSpan(8), out _);
        IPAddress.Parse(destination).TryWriteBytes(header.AsSpan(24), out _);
        return [.. header, .. payload];
    }

    /// <summary>The sum of the IPv6 pseudo-header of RFC 8200 section 8.1 for an upper-layer message of <paramref name="length"/> bytes.</summary>
    public static uint PseudoHeaderSum6(byte nextHeader, int length, string source, string destination)
    {
        var addresses = IPAddress.Parse(source).GetAddressBytes().Concat(IPAddress.Parse(destination).GetAddressBytes()).ToArray();
        uint sum = 0;
        for (var index = 0; index < addresses.Length; index += 2)
        {
            sum += (uint)((addresses[index] << 8) | addresses[index + 1]);
        }

        return sum + (uint)length + nextHeader;
    }

    /// <summary>A UDP datagram with the checksum over the IPv6 pseudo-header; a checksum of zero is sent as 0xFFFF, and <paramref name="omitChecksum"/> sends the forbidden zero (RFC 8200 section 8.1).</summary>
    public static byte[] Udp6(ushort sourcePort, ushort destinationPort, byte[] payload, string source, string destination, bool breakChecksum = false, bool omitChecksum = false)
    {
        var datagram = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt16BigEndian(datagram, sourcePort);
        BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(2), destinationPort);
        BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(4), (ushort)datagram.Length);
        payload.CopyTo(datagram, 8);
        var checksum = Checksum(datagram, PseudoHeaderSum6(17, datagram.Length, source, destination));
        checksum = checksum == 0 ? (ushort)0xFFFF : checksum;
        BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(6), omitChecksum ? (ushort)0 : breakChecksum ? (ushort)(checksum ^ 0x00FF) : checksum);
        return datagram;
    }

    /// <summary>The whole IPv6 packet of a UDP datagram.</summary>
    public static byte[] UdpPacket6(ushort sourcePort, ushort destinationPort, byte[] payload, string source = Client6, string destination = "::1", byte hopLimit = 64) =>
        Ipv6(17, source, destination, Udp6(sourcePort, destinationPort, payload, source, destination), hopLimit);

    /// <summary>An ICMPv6 echo request (RFC 4443 section 4.1) of identifier 0x0102 and sequence number 0x0003, with its checksum over the pseudo-header.</summary>
    public static byte[] EchoRequest6(byte[] data, string source = Client6, string destination = Proxy6)
    {
        byte[] message = [128, 0, 0, 0, 0x01, 0x02, 0x00, 0x03, .. data];
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), Checksum(message, PseudoHeaderSum6(58, message.Length, source, destination)));
        return message;
    }

    /// <summary>One IPv6 packet the tunnel sent, checked and picked apart.</summary>
    /// <param name="Source">The source address.</param>
    /// <param name="Destination">The destination address.</param>
    /// <param name="NextHeader">The next header.</param>
    /// <param name="HopLimit">The hop limit.</param>
    /// <param name="Packet">The whole packet.</param>
    /// <param name="Payload">The bytes after the 40-byte header.</param>
    public sealed record Parsed6(string Source, string Destination, byte NextHeader, byte HopLimit, byte[] Packet, byte[] Payload)
    {
        /// <summary>The ICMPv6 type.</summary>
        public byte IcmpType => Payload[0];

        /// <summary>The ICMPv6 code.</summary>
        public byte IcmpCode => Payload[1];
    }

    /// <summary>Picks apart the HTTP Datagram payload the tunnel sent, asserting context ID 0, version 6, the payload length and, for ICMPv6, the checksum.</summary>
    public static Parsed6 Parse6(byte[] httpDatagramPayload)
    {
        Assert.AreEqual(0, httpDatagramPayload[0], "Context ID 0.");
        var packet = httpDatagramPayload[1..];
        Assert.AreEqual(6, packet[0] >> 4);
        Assert.AreEqual(packet.Length - 40, BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(4)));
        var parsed = new Parsed6(new IPAddress(packet[8..24]).ToString(), new IPAddress(packet[24..40]).ToString(), packet[6], packet[7], packet, packet[40..]);
        if (parsed.NextHeader == 58)
        {
            Assert.AreEqual(0, Checksum(parsed.Payload, PseudoHeaderSum6(58, parsed.Payload.Length, parsed.Source, parsed.Destination)), "The ICMPv6 checksum holds.");
        }

        return parsed;
    }

    /// <summary>Asserts a UDP datagram's checksum holds over the IPv6 pseudo-header, and returns its fields.</summary>
    public static (ushort SourcePort, ushort DestinationPort, byte[] Payload) ParseUdp6(Parsed6 packet)
    {
        Assert.AreEqual(17, packet.NextHeader);
        Assert.AreEqual(0, Checksum(packet.Payload, PseudoHeaderSum6(17, packet.Payload.Length, packet.Source, packet.Destination)), "The UDP checksum holds.");
        return (BinaryPrimitives.ReadUInt16BigEndian(packet.Payload), BinaryPrimitives.ReadUInt16BigEndian(packet.Payload.AsSpan(2)), packet.Payload[8..]);
    }
}
