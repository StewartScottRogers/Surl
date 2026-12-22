using System.Net;
using System.Net.Sockets;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// A hand-written UDP client inside a CONNECT-IP tunnel: it writes UDP datagrams as IP packets in HTTP Datagrams with context ID 0 and
/// reads what the tunnel sends back, waiting on the stream's sent queue and never on a delay.
/// </summary>
internal sealed class UnitTestTunnelUdpClient(UnitTestMasqueTunnelStream stream, IPAddress client, IPAddress server, CancellationToken token, ushort clientPort = 40000)
{
    private bool IsIpv6 => server.AddressFamily == AddressFamily.InterNetworkV6;

    /// <summary>Sends <paramref name="payload"/> to <paramref name="port"/> of the tunnel address.</summary>
    public void Send(ushort port, byte[] payload)
    {
        var bytes = UdpDatagramWriter.Write(new UdpDatagram(clientPort, port, payload), client, server);
        byte[] packet = IsIpv6
            ? Ipv6PacketWriter.Write(new Ipv6Packet(client, server, Ipv6NextHeaders.Udp, 64, bytes))
            : Ipv4PacketWriter.Write(new Ipv4Packet(client, server, Ipv4Protocols.Udp, 1, 64, bytes));
        stream.QueueDatagram([0, .. packet]);
    }

    /// <summary>Waits for the next UDP datagram the tunnel sends.</summary>
    public async Task<UdpDatagram> NextDatagramAsync()
    {
        var (source, destination, payload) = await NextPacketAsync(Ipv4Protocols.Udp);
        return UdpDatagramReader.Read(payload, source, destination).Datagram!;
    }

    /// <summary>Waits for the next ICMP or ICMPv6 message the tunnel sends, as its type and code.</summary>
    public async Task<(byte Type, byte Code)> NextIcmpAsync()
    {
        var (_, _, payload) = await NextPacketAsync(IsIpv6 ? Ipv6NextHeaders.Icmpv6 : Ipv4Protocols.Icmp);
        return (payload[0], payload[1]);
    }

    private async Task<(IPAddress Source, IPAddress Destination, byte[] Payload)> NextPacketAsync(byte protocol)
    {
        var packet = (await stream.NextSentAsync(token))[1..];
        if (IsIpv6)
        {
            var ipv6 = Ipv6PacketReader.Read(packet).Packet!;
            Assert.AreEqual(protocol, ipv6.NextHeader);
            return (ipv6.Source, ipv6.Destination, ipv6.Payload.ToArray());
        }

        var ipv4 = Ipv4PacketReader.Read(packet).Packet!;
        Assert.AreEqual(protocol, ipv4.Protocol);
        return (ipv4.Source, ipv4.Destination, ipv4.Payload.ToArray());
    }
}
