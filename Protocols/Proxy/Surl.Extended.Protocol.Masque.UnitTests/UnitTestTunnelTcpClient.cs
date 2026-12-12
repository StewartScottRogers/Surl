using System.Net;
using System.Net.Sockets;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// A hand-written TCP client inside a CONNECT-IP tunnel: it writes the segments of RFC 9293 as IP packets in HTTP Datagrams with context
/// ID 0 and reads what the tunnel sends back, waiting on the stream's sent queue and never on a delay.
/// </summary>
internal sealed class UnitTestTunnelTcpClient(UnitTestMasqueTunnelStream stream, IPAddress client, IPAddress server, CancellationToken token, ushort clientPort = 40000)
{
    private uint clientSequence = 1000;
    private uint serverSequence;

    /// <summary>The port connected to.</summary>
    public ushort Port { get; private set; }

    /// <summary>Sends a SYN to <paramref name="port"/> and returns the segment the tunnel answered with.</summary>
    public async Task<TcpSegment> SendSynAsync(ushort port)
    {
        Send(new TcpSegment(clientPort, port, clientSequence, 0, TcpFlags.Syn, 65535, 1200, default));
        return await NextSegmentAsync();
    }

    /// <summary>Runs the three-way handshake to <paramref name="port"/>.</summary>
    public async Task ConnectAsync(ushort port)
    {
        var synAck = await SendSynAsync(port);
        Assert.AreEqual(TcpFlags.Syn | TcpFlags.Ack, synAck.Flags);
        clientSequence++;
        serverSequence = synAck.Sequence + 1;
        Port = port;
        Send(new TcpSegment(clientPort, port, clientSequence, serverSequence, TcpFlags.Ack, 65535, null, default));
    }

    /// <summary>Sends data on the connection.</summary>
    public void SendData(byte[] data)
    {
        Send(new TcpSegment(clientPort, Port, clientSequence, serverSequence, TcpFlags.Psh | TcpFlags.Ack, 65535, null, data));
        clientSequence += (uint)data.Length;
    }

    /// <summary>Waits for the next segment that carries data, and acknowledges it.</summary>
    public async Task<byte[]> ReadDataAsync()
    {
        while (true)
        {
            var segment = await NextSegmentAsync();
            if (segment.Payload.Length > 0)
            {
                serverSequence += (uint)segment.Payload.Length;
                Send(new TcpSegment(clientPort, Port, clientSequence, serverSequence, TcpFlags.Ack, 65535, null, default));
                return segment.Payload.ToArray();
            }
        }
    }

    /// <summary>Waits for the next TCP segment the tunnel sends.</summary>
    public async Task<TcpSegment> NextSegmentAsync()
    {
        var payload = await stream.NextSentAsync(token);
        var packet = payload[1..];
        if (server.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var ipv6 = Ipv6PacketReader.Read(packet).Packet!;
            return TcpSegmentReader.Read(ipv6.Payload.Span, ipv6.Source, ipv6.Destination).Segment!;
        }

        var ipv4 = Ipv4PacketReader.Read(packet).Packet!;
        return TcpSegmentReader.Read(ipv4.Payload.Span, ipv4.Source, ipv4.Destination).Segment!;
    }

    private void Send(TcpSegment segment)
    {
        var bytes = TcpSegmentWriter.Write(segment, client, server);
        byte[] packet = server.AddressFamily == AddressFamily.InterNetworkV6
            ? Ipv6PacketWriter.Write(new Ipv6Packet(client, server, Ipv6NextHeaders.Tcp, 64, bytes))
            : Ipv4PacketWriter.Write(new Ipv4Packet(client, server, Ipv4Protocols.Tcp, 1, 64, bytes));
        stream.QueueDatagram([0, .. packet]);
    }
}
