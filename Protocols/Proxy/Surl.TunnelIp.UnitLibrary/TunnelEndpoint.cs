using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>
/// The user-space IP endpoint of ADR-0219 decision 4, as far as BL-2708 to BL-2710 and BL-2791 build it: it takes IPv4 or IPv6 packets in
/// (its own address says which family it speaks), answers ICMP or ICMPv6 echo, hands UDP to the flow of a port it serves (see <see cref="ListenUdp"/>) and answers UDP to a port nobody serves with port unreachable,
/// accepts passive TCP connections on the ports it listens on (see <see cref="ListenTcp"/>) and keeps them alive across loss with
/// retransmission, and hands what it writes to a sink. All its state is its own.
/// </summary>
public sealed class TunnelEndpoint
{
    private const byte TimeToLive = 64;
    private const int MinimumIpv4Mtu = 576;
    private const int MaximumMtu = 1500;
    private const int Ipv4AndTcpHeaderLength = 40;
    private const int Ipv6AndTcpHeaderLength = 60;

    private readonly IPAddress address;
    private readonly bool speaksIpv6;
    private readonly ITunnelPacketSink sink;
    private readonly TcpStack tcp;
    private readonly UdpStack udp;
    private int nextIdentification;

    /// <summary>Creates an endpoint.</summary>
    /// <param name="address">The endpoint's own address inside the tunnel, IPv4 or IPv6; it fixes the family the endpoint speaks.</param>
    /// <param name="sink">Where the packets it writes go.</param>
    /// <param name="timeProvider">The clock TIME-WAIT is measured on and the source of the retransmission, persist and FIN-WAIT-2 timers.</param>
    /// <param name="random">Where initial sequence numbers come from; a seeded source makes them repeat (ADR-0219 decision 4).</param>
    /// <param name="mtu">The tunnel MTU, 576 to 1500 over IPv4 and 1280 to 1500 over IPv6 (RFC 8200 section 5); the MSS offered is the MTU less 40, or less 60 over IPv6.</param>
    /// <param name="tcpLimits">The TCP bounds; null for <see cref="TcpLimits.Default"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The MTU or a limit is out of range.</exception>
    public TunnelEndpoint(IPAddress address, ITunnelPacketSink sink, TimeProvider timeProvider, IIdentifierRandom random, int mtu = 1420, TcpLimits? tcpLimits = null)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(random);
        speaksIpv6 = address.AddressFamily == AddressFamily.InterNetworkV6;
        ArgumentOutOfRangeException.ThrowIfLessThan(mtu, speaksIpv6 ? Icmpv6Messages.MinimumMtu : MinimumIpv4Mtu);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mtu, MaximumMtu);
        var limits = tcpLimits ?? TcpLimits.Default;
        limits.Validate();
        this.address = address;
        this.sink = sink;
        udp = new UdpStack(address, SendUdp);
        tcp = new TcpStack(address, SendTcp, timeProvider, random, mtu - (speaksIpv6 ? Ipv6AndTcpHeaderLength : Ipv4AndTcpHeaderLength), limits);
    }

    /// <summary>Starts accepting TCP connections to a port of the endpoint's address.</summary>
    /// <param name="port">The port to listen on.</param>
    /// <param name="tlsUpgrader">Runs the server TLS handshake over a connection of this listener when its server calls <c>UpgradeToTlsAsync</c> (ADR-0219 decision 5); null serves no TLS, and the call throws <see cref="NotSupportedException"/>.</param>
    /// <param name="tlsListenUrl">The listen URL the upgrader is told; required with <paramref name="tlsUpgrader"/>.</param>
    /// <returns>The listener; disposing it stops listening.</returns>
    /// <exception cref="InvalidOperationException">The port is already listened on.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="tlsUpgrader"/> is given without <paramref name="tlsListenUrl"/>.</exception>
    public TunnelTcpListener ListenTcp(ushort port, ITlsStreamUpgrader? tlsUpgrader = null, ListenUrl? tlsListenUrl = null)
    {
        if (tlsUpgrader is not null)
        {
            ArgumentNullException.ThrowIfNull(tlsListenUrl);
        }

        return tcp.Listen(port, tlsUpgrader, tlsListenUrl);
    }

    /// <summary>Starts serving UDP datagrams to a port of the endpoint's address: the first datagram from each inner address and port opens a flow.</summary>
    /// <param name="port">The port to serve.</param>
    /// <returns>The listener; disposing it stops serving the port.</returns>
    /// <exception cref="InvalidOperationException">The port is already served.</exception>
    public TunnelUdpListener ListenUdp(ushort port) => udp.Listen(port);

    /// <summary>Ends every UDP flow, so each one's reads and sends throw <see cref="ObjectDisposedException"/>. The listeners stay until disposed.</summary>
    public void EndDatagramFlows() => udp.EndAllFlows();

    /// <summary>Resets every TCP connection, so each peer is told with a RST and each accepted connection's reads and writes throw <see cref="IOException"/>. The listeners stay until disposed.</summary>
    public void AbortConnections() => tcp.AbortAll();

    /// <summary>Takes one packet in. Hostile bytes give a named result and never an exception.</summary>
    /// <param name="packetBytes">The whole IPv4 or IPv6 packet as the tunnel delivered it; the version field says which.</param>
    /// <returns>What the endpoint did with it.</returns>
    public TunnelReceiveResult Receive(ReadOnlySpan<byte> packetBytes) =>
        packetBytes.Length > 0 && packetBytes[0] >> 4 == 6 ? ReceiveIpv6(packetBytes) : ReceiveIpv4(packetBytes);

    private TunnelReceiveResult ReceiveIpv4(ReadOnlySpan<byte> packetBytes)
    {
        var read = Ipv4PacketReader.Read(packetBytes);
        if (read.Packet is not { } packet)
        {
            return new TunnelReceiveResult(TunnelReceiveOutcome.Ipv4Rejected, read.Outcome);
        }

        var outcome = packet.Destination.Equals(address) ? DispatchIpv4(packet, packetBytes) : TunnelReceiveOutcome.NotForThisEndpoint;
        return new TunnelReceiveResult(outcome, Ipv4ReadOutcome.Accepted);
    }

    private TunnelReceiveResult ReceiveIpv6(ReadOnlySpan<byte> packetBytes)
    {
        var read = Ipv6PacketReader.Read(packetBytes);
        if (read.Packet is not { } packet)
        {
            return new TunnelReceiveResult(TunnelReceiveOutcome.Ipv6Rejected, Ipv4ReadOutcome.Accepted, read.Outcome);
        }

        var outcome = packet.Destination.Equals(address) ? DispatchIpv6(packet, packetBytes) : TunnelReceiveOutcome.NotForThisEndpoint;
        return new TunnelReceiveResult(outcome, Ipv4ReadOutcome.Accepted);
    }

    private TunnelReceiveOutcome DispatchIpv4(Ipv4Packet packet, ReadOnlySpan<byte> packetBytes)
    {
        return packet.Protocol switch
        {
            Ipv4Protocols.Icmp => AnswerIcmp(packet),
            Ipv4Protocols.Udp => AnswerUdp(packet.Source, packet.Destination, packet.Payload.Span, packetBytes),
            Ipv4Protocols.Tcp => tcp.Receive(packet.Source, packet.Destination, packet.Payload.Span),
            _ => TunnelReceiveOutcome.ProtocolNotSupported,
        };
    }

    private TunnelReceiveOutcome DispatchIpv6(Ipv6Packet packet, ReadOnlySpan<byte> packetBytes)
    {
        return packet.NextHeader switch
        {
            Ipv6NextHeaders.Icmpv6 => AnswerIcmpv6(packet),
            Ipv6NextHeaders.Udp => AnswerUdp(packet.Source, packet.Destination, packet.Payload.Span, packetBytes),
            Ipv6NextHeaders.Tcp => tcp.Receive(packet.Source, packet.Destination, packet.Payload.Span),
            _ => TunnelReceiveOutcome.ProtocolNotSupported,
        };
    }

    private TunnelReceiveOutcome AnswerIcmp(Ipv4Packet packet) =>
        SendEchoReply(IcmpMessages.AnswerEcho(packet.Payload.Span), packet.Source, Ipv4Protocols.Icmp);

    private TunnelReceiveOutcome AnswerIcmpv6(Ipv6Packet packet) =>
        SendEchoReply(Icmpv6Messages.AnswerEcho(packet.Payload.Span, packet.Source, packet.Destination), packet.Source, Ipv6NextHeaders.Icmpv6);

    private TunnelReceiveOutcome SendEchoReply(IcmpEchoAnswer answer, IPAddress requester, byte protocol)
    {
        if (answer.Reply is null)
        {
            return TunnelReceiveOutcome.IcmpIgnored;
        }

        Send(requester, protocol, answer.Reply);
        return TunnelReceiveOutcome.EchoReplied;
    }

    private TunnelReceiveOutcome AnswerUdp(IPAddress source, IPAddress destination, ReadOnlySpan<byte> datagramBytes, ReadOnlySpan<byte> packetBytes)
    {
        if (UdpDatagramReader.Read(datagramBytes, source, destination).Datagram is not { } datagram)
        {
            return TunnelReceiveOutcome.UdpRejected;
        }

        if (udp.Deliver(source, datagram) is { } delivered)
        {
            return delivered;
        }

        if (speaksIpv6)
        {
            Send(source, Ipv6NextHeaders.Icmpv6, Icmpv6Messages.WritePortUnreachable(packetBytes, source, destination));
        }
        else
        {
            Send(source, Ipv4Protocols.Icmp, IcmpMessages.WritePortUnreachable(packetBytes));
        }

        return TunnelReceiveOutcome.UdpPortUnreachableSent;
    }

    private void SendUdp(IPAddress destination, ushort destinationPort, ushort sourcePort, byte[] payload) =>
        Send(destination, Ipv4Protocols.Udp, UdpDatagramWriter.Write(new UdpDatagram(sourcePort, destinationPort, payload), address, destination));

    private void SendTcp(IPAddress destination, TcpSegment segment) =>
        Send(destination, Ipv4Protocols.Tcp, TcpSegmentWriter.Write(segment, address, destination));

    /// <summary>Wraps a payload in the endpoint's own family's header; the protocol numbers 6 and 17 are the same in both families, ICMP (1) and ICMPv6 (58) are passed by the caller.</summary>
    private void Send(IPAddress destination, byte protocol, byte[] payload)
    {
        var bytes = speaksIpv6
            ? Ipv6PacketWriter.Write(new Ipv6Packet(address, destination, protocol, TimeToLive, payload))
            : Ipv4PacketWriter.Write(new Ipv4Packet(address, destination, protocol, (ushort)Interlocked.Increment(ref nextIdentification), TimeToLive, payload));
        sink.Send(destination, bytes);
    }
}
