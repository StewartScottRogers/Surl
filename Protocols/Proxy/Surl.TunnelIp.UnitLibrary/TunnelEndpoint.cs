using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>
/// The user-space IPv4 endpoint of ADR-0219 decision 4, as far as BL-2708 to BL-2710 build it: it takes packets in, answers ICMP echo,
/// answers UDP to a port nobody serves with ICMP port unreachable, accepts passive TCP connections on the ports it listens on
/// (see <see cref="ListenTcp"/>) and keeps them alive across loss with retransmission, and hands what it writes to a sink. All its state is its own.
/// </summary>
public sealed class TunnelEndpoint
{
    private const byte TimeToLive = 64;
    private const int MinimumMtu = 576;
    private const int MaximumMtu = 1500;
    private const int IpAndTcpHeaderLength = 40;

    private readonly IPAddress address;
    private readonly ITunnelPacketSink sink;
    private readonly TcpStack tcp;
    private int nextIdentification;

    /// <summary>Creates an endpoint.</summary>
    /// <param name="address">The endpoint's own address inside the tunnel.</param>
    /// <param name="sink">Where the packets it writes go.</param>
    /// <param name="timeProvider">The clock TIME-WAIT is measured on and the source of the retransmission, persist and FIN-WAIT-2 timers.</param>
    /// <param name="random">Where initial sequence numbers come from; a seeded source makes them repeat (ADR-0219 decision 4).</param>
    /// <param name="mtu">The tunnel MTU, 576 to 1500; the MSS offered is the MTU less 40.</param>
    /// <param name="tcpLimits">The TCP bounds; null for <see cref="TcpLimits.Default"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The MTU or a limit is out of range.</exception>
    public TunnelEndpoint(IPAddress address, ITunnelPacketSink sink, TimeProvider timeProvider, IIdentifierRandom random, int mtu = 1420, TcpLimits? tcpLimits = null)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfLessThan(mtu, MinimumMtu);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mtu, MaximumMtu);
        var limits = tcpLimits ?? TcpLimits.Default;
        limits.Validate();
        this.address = address;
        this.sink = sink;
        tcp = new TcpStack(address, SendTcp, timeProvider, random, mtu - IpAndTcpHeaderLength, limits);
    }

    /// <summary>Starts accepting TCP connections to a port of the endpoint's address.</summary>
    /// <param name="port">The port to listen on.</param>
    /// <returns>The listener; disposing it stops listening.</returns>
    /// <exception cref="InvalidOperationException">The port is already listened on.</exception>
    public TunnelTcpListener ListenTcp(ushort port) => tcp.Listen(port);

    /// <summary>Resets every TCP connection, so each peer is told with a RST and each accepted connection's reads and writes throw <see cref="IOException"/>. The listeners stay until disposed.</summary>
    public void AbortConnections() => tcp.AbortAll();

    /// <summary>Takes one packet in. Hostile bytes give a named result and never an exception.</summary>
    /// <param name="packetBytes">The whole IPv4 packet as the tunnel delivered it.</param>
    /// <returns>What the endpoint did with it.</returns>
    public TunnelReceiveResult Receive(ReadOnlySpan<byte> packetBytes)
    {
        var read = Ipv4PacketReader.Read(packetBytes);
        if (read.Packet is not { } packet)
        {
            return new TunnelReceiveResult(TunnelReceiveOutcome.Ipv4Rejected, read.Outcome);
        }

        var outcome = packet.Destination.Equals(address) ? Dispatch(packet, packetBytes) : TunnelReceiveOutcome.NotForThisEndpoint;
        return new TunnelReceiveResult(outcome, Ipv4ReadOutcome.Accepted);
    }

    private TunnelReceiveOutcome Dispatch(Ipv4Packet packet, ReadOnlySpan<byte> packetBytes)
    {
        return packet.Protocol switch
        {
            Ipv4Protocols.Icmp => AnswerIcmp(packet),
            Ipv4Protocols.Udp => AnswerUdp(packet, packetBytes),
            Ipv4Protocols.Tcp => tcp.Receive(packet),
            _ => TunnelReceiveOutcome.ProtocolNotSupported,
        };
    }

    private TunnelReceiveOutcome AnswerIcmp(Ipv4Packet packet)
    {
        var answer = IcmpMessages.AnswerEcho(packet.Payload.Span);
        if (answer.Reply is null)
        {
            return TunnelReceiveOutcome.IcmpIgnored;
        }

        Send(packet.Source, Ipv4Protocols.Icmp, answer.Reply);
        return TunnelReceiveOutcome.EchoReplied;
    }

    private TunnelReceiveOutcome AnswerUdp(Ipv4Packet packet, ReadOnlySpan<byte> packetBytes)
    {
        if (UdpDatagramReader.Read(packet.Payload.Span, packet.Source, packet.Destination).Datagram is null)
        {
            return TunnelReceiveOutcome.UdpRejected;
        }

        Send(packet.Source, Ipv4Protocols.Icmp, IcmpMessages.WritePortUnreachable(packetBytes));
        return TunnelReceiveOutcome.UdpPortUnreachableSent;
    }

    private void SendTcp(IPAddress destination, TcpSegment segment) =>
        Send(destination, Ipv4Protocols.Tcp, TcpSegmentWriter.Write(segment, address, destination));

    private void Send(IPAddress destination, byte protocol, byte[] payload)
    {
        var identification = (ushort)Interlocked.Increment(ref nextIdentification);
        var bytes = Ipv4PacketWriter.Write(new Ipv4Packet(address, destination, protocol, identification, TimeToLive, payload));
        sink.Send(destination, bytes);
    }
}
