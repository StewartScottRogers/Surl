using System.Buffers.Binary;
using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>
/// IPv6 packets written by hand from RFC 8200 and RFC 4443 with code of the tests' own, so the library's reader, writers and checksums are checked
/// against something else: the pseudo-header is laid out here byte by byte (RFC 8200 section 8.1).
/// </summary>
internal static class Ipv6Wire
{
    internal static readonly IPAddress Client = IPAddress.Parse("2001:db8::2");
    internal static readonly IPAddress Tunnel = IPAddress.Parse("2001:db8::1");

    /// <summary>The checksum of RFC 8200 section 8.1: the pseudo-header of source, destination, upper-layer length (32 bits), three zero bytes and the next header, then the bytes.</summary>
    internal static ushort PseudoChecksum(IPAddress source, IPAddress destination, byte nextHeader, byte[] upperLayer)
    {
        byte[] pseudo =
        [
            .. source.GetAddressBytes(),
            .. destination.GetAddressBytes(),
            0, 0, (byte)(upperLayer.Length >> 8), (byte)upperLayer.Length,
            0, 0, 0, nextHeader,
        ];
        return TcpWire.Checksum([.. pseudo, .. upperLayer]);
    }

    /// <summary>The 40-byte header of RFC 8200 section 3 followed by <paramref name="payload"/>.</summary>
    internal static byte[] Packet(IPAddress source, IPAddress destination, byte nextHeader, byte[] payload, byte hopLimit = 64) =>
    [
        0x60, 0x00, 0x00, 0x00, // version 6, traffic class 0, flow label 0
        (byte)(payload.Length >> 8), (byte)payload.Length,
        nextHeader,
        hopLimit,
        .. source.GetAddressBytes(),
        .. destination.GetAddressBytes(),
        .. payload,
    ];

    /// <summary>A TCP segment as <see cref="TcpWire"/> writes it, its checksum redone over the IPv6 pseudo-header.</summary>
    internal static byte[] TcpPacket(TcpFlags flags, uint sequence, uint acknowledgement, byte[]? payload = null, ushort? maxSegmentSize = null, ushort sourcePort = 40000, ushort destinationPort = 80)
    {
        var tcp = TcpWire.Encode(Client, Tunnel, sourcePort, destinationPort, sequence, acknowledgement, flags, 65535, maxSegmentSize, payload ?? []);
        tcp[16] = 0;
        tcp[17] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(tcp.AsSpan(16), PseudoChecksum(Client, Tunnel, 6, tcp));
        return Packet(Client, Tunnel, 6, tcp);
    }

    /// <summary>An ICMPv6 message (RFC 4443 section 2.1) of the given type and code with the 4 body bytes of an echo (identifier 1, sequence 2) and data "ab", its checksum over the pseudo-header.</summary>
    internal static byte[] IcmpMessage(byte type, byte code = 0)
    {
        byte[] message = [type, code, 0, 0, 0x00, 0x01, 0x00, 0x02, 0x61, 0x62];
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), PseudoChecksum(Client, Tunnel, 58, message));
        return message;
    }

    /// <summary>An ICMPv6 echo request (type 128) from the client to the tunnel address.</summary>
    internal static byte[] EchoRequestPacket() => Packet(Client, Tunnel, 58, IcmpMessage(128));

    /// <summary>A UDP datagram "hi" from [client]:40000 to [tunnel]:5353 with a correct checksum, or 0 for none.</summary>
    internal static byte[] UdpPacket(bool withChecksum = true)
    {
        byte[] datagram = [0x9C, 0x40, 0x14, 0xE9, 0x00, 0x0A, 0x00, 0x00, 0x68, 0x69];
        if (withChecksum)
        {
            BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(6), PseudoChecksum(Client, Tunnel, 17, datagram));
        }

        return Packet(Client, Tunnel, 17, datagram);
    }

    /// <summary>Decodes a TCP packet the endpoint wrote, checking its IPv6 header and checksum with the tests' own code.</summary>
    internal static WireSegment DecodeTcp(byte[] packet)
    {
        var tcp = packet[40..];
        var headerLength = (tcp[12] >> 4) * 4;
        ushort? mss = headerLength == 24 && tcp[20] == 2 ? BinaryPrimitives.ReadUInt16BigEndian(tcp.AsSpan(22)) : null;
        var headerValid = packet[0] == 0x60 && packet[6] == 6 && packet[7] == 64 && BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(4)) == tcp.Length;
        var checksumValid = PseudoChecksum(new IPAddress(packet[8..24]), new IPAddress(packet[24..40]), 6, tcp) == 0;
        return new WireSegment(
            new IPAddress(packet[24..40]),
            BinaryPrimitives.ReadUInt16BigEndian(tcp.AsSpan(0)),
            BinaryPrimitives.ReadUInt16BigEndian(tcp.AsSpan(2)),
            BinaryPrimitives.ReadUInt32BigEndian(tcp.AsSpan(4)),
            BinaryPrimitives.ReadUInt32BigEndian(tcp.AsSpan(8)),
            (TcpFlags)tcp[13],
            BinaryPrimitives.ReadUInt16BigEndian(tcp.AsSpan(14)),
            mss,
            tcp[headerLength..],
            headerValid && checksumValid);
    }
}

/// <summary>An endpoint at 2001:db8::1 with a recording sink and a hand-moved clock, and a client at 2001:db8::2 that sends packets into it.</summary>
internal sealed class Ipv6Harness
{
    private readonly List<byte[]> sentPackets = [];

    internal Ipv6Harness(int mtu = 1420)
    {
        Time = new ManualTimeProvider();
        Endpoint = new TunnelEndpoint(Ipv6Wire.Tunnel, new Sink(sentPackets), Time, new CountingIdentifierRandom(), mtu);
    }

    internal TunnelEndpoint Endpoint { get; }

    internal ManualTimeProvider Time { get; }

    /// <summary>The whole packets the endpoint wrote since the last call.</summary>
    internal List<byte[]> TakePackets()
    {
        lock (sentPackets)
        {
            var packets = sentPackets.ToList();
            sentPackets.Clear();
            return packets;
        }
    }

    /// <summary>The TCP segments the endpoint wrote since the last call.</summary>
    internal List<WireSegment> TakeSegments() => TakePackets().Select(Ipv6Wire.DecodeTcp).ToList();

    /// <summary>Sends one client TCP segment in.</summary>
    internal TunnelReceiveOutcome SendTcp(TcpFlags flags, uint sequence, uint acknowledgement, byte[]? payload = null, ushort? maxSegmentSize = null, ushort destinationPort = 80) =>
        Endpoint.Receive(Ipv6Wire.TcpPacket(flags, sequence, acknowledgement, payload, maxSegmentSize, 40000, destinationPort)).Outcome;

    private sealed class Sink(List<byte[]> packets) : ITunnelPacketSink
    {
        public void Send(IPAddress destination, ReadOnlyMemory<byte> packet)
        {
            lock (packets)
            {
                packets.Add(packet.ToArray());
            }
        }
    }
}
