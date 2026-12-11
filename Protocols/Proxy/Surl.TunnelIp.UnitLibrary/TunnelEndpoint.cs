using System.Net;

namespace Surl.TunnelIp;

/// <summary>
/// The user-space IPv4 endpoint of ADR-0219 decision 4, as far as BL-2708 builds it: it takes packets in, answers ICMP echo,
/// answers UDP to a port nobody serves with ICMP port unreachable, and hands what it writes to a sink. All its state is its own.
/// </summary>
/// <param name="address">The endpoint's own address inside the tunnel.</param>
/// <param name="sink">Where the packets it writes go.</param>
public sealed class TunnelEndpoint(IPAddress address, ITunnelPacketSink sink)
{
    private const byte TimeToLive = 64;

    private int nextIdentification;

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

    private void Send(IPAddress destination, byte protocol, byte[] payload)
    {
        var identification = (ushort)Interlocked.Increment(ref nextIdentification);
        var bytes = Ipv4PacketWriter.Write(new Ipv4Packet(address, destination, protocol, identification, TimeToLive, payload));
        sink.Send(destination, bytes);
    }
}
