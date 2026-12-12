using System.Net;
using System.Net.Sockets;

namespace Surl.TunnelIp;

/// <summary>
/// The datagram side of a <see cref="TunnelEndpoint"/>: its UDP listeners and its flows (RFC 768). A datagram to a served port opens or
/// feeds the flow of its inner source address and port; a datagram to a port nobody serves is the endpoint's to answer with ICMP port unreachable.
/// </summary>
internal sealed class UdpStack(IPAddress address, Action<IPAddress, ushort, ushort, byte[]> sendDatagram)
{
    /// <summary>Datagrams that wait in one flow for its server; later ones are dropped, as a full socket buffer drops them.</summary>
    internal const int FlowInboxCapacity = 64;

    /// <summary>Flows opened and not yet accepted, per listener; the next datagram from a new endpoint is dropped.</summary>
    internal const int MaxPendingAccepts = 128;

    /// <summary>Table entries, one per flow and one more for a flow that moved to a port of its own; a datagram that would open a flow beyond it is dropped.</summary>
    internal const int MaxFlowEntries = 1024;

    /// <summary>The first port a flow can move to; ports run from here to 65535.</summary>
    internal const int FirstEphemeralPort = 49152;

    private const int EphemeralPortCount = ushort.MaxValue + 1 - FirstEphemeralPort;
    private const int Ipv4MaximumPayload = ushort.MaxValue - Ipv4PacketReader.HeaderLength - UdpDatagramReader.HeaderLength;
    private const int Ipv6MaximumPayload = ushort.MaxValue - UdpDatagramReader.HeaderLength;

    private readonly Lock gate = new();
    private readonly Dictionary<ushort, TunnelUdpListener> listeners = [];
    private readonly Dictionary<UdpFlowKey, TunnelUdpFlow> flows = [];
    private readonly HashSet<ushort> movedPorts = [];
    private ulong nextEphemeral;

    internal IPAddress Address => address;

    internal TunnelUdpListener Listen(ushort port)
    {
        lock (gate)
        {
            if (listeners.ContainsKey(port))
            {
                throw new InvalidOperationException($"UDP port {port} is already served.");
            }

            var listener = new TunnelUdpListener(this, port);
            listeners.Add(port, listener);
            return listener;
        }
    }

    internal void RemoveListener(ushort port)
    {
        lock (gate)
        {
            listeners.Remove(port);
        }
    }

    /// <summary>Hands a datagram to its flow, opens a flow for it, or says nobody serves its port (null).</summary>
    internal TunnelReceiveOutcome? Deliver(IPAddress source, UdpDatagram datagram)
    {
        lock (gate)
        {
            var key = new UdpFlowKey(source, datagram.SourcePort, datagram.DestinationPort);
            if (flows.TryGetValue(key, out var flow))
            {
                return flow.Deliver(key.LocalPort, datagram.Payload) ? TunnelReceiveOutcome.UdpDelivered : TunnelReceiveOutcome.UdpDropped;
            }

            if (listeners.TryGetValue(key.LocalPort, out var listener))
            {
                return Open(key, listener, datagram);
            }

            return movedPorts.Contains(key.LocalPort) ? TunnelReceiveOutcome.UdpDropped : null;
        }
    }

    private TunnelReceiveOutcome Open(UdpFlowKey key, TunnelUdpListener listener, UdpDatagram datagram)
    {
        if (flows.Count >= MaxFlowEntries)
        {
            return TunnelReceiveOutcome.UdpDropped;
        }

        var flow = new TunnelUdpFlow(this, new IPEndPoint(key.RemoteAddress, key.RemotePort), key.LocalPort, datagram.Payload);
        flows.Add(key, flow);
        if (listener.TryEnqueue(flow))
        {
            return TunnelReceiveOutcome.UdpDelivered;
        }

        flows.Remove(key);
        return TunnelReceiveOutcome.UdpDropped;
    }

    /// <summary>Gives <paramref name="flow"/> a fresh port; the port it moved to before is released.</summary>
    internal void Move(TunnelUdpFlow flow)
    {
        lock (gate)
        {
            var port = TakeFreePort();
            var remote = (IPEndPoint)flow.RemoteEndPoint;
            if (flow.MovedPort is { } previous)
            {
                flows.Remove(new UdpFlowKey(remote.Address, (ushort)remote.Port, previous));
                movedPorts.Remove(previous);
            }

            flows[new UdpFlowKey(remote.Address, (ushort)remote.Port, port)] = flow;
            movedPorts.Add(port);
            flow.SetMovedPort(port);
        }
    }

    /// <summary>Takes a flow out of the table, with the port it moved to and the entry the listen port gave it.</summary>
    internal void Remove(TunnelUdpFlow flow, IPEndPoint remote)
    {
        lock (gate)
        {
            flows.Remove(new UdpFlowKey(remote.Address, (ushort)remote.Port, flow.ListenPort));
            if (flow.MovedPort is { } moved)
            {
                flows.Remove(new UdpFlowKey(remote.Address, (ushort)remote.Port, moved));
                movedPorts.Remove(moved);
            }
        }
    }

    /// <summary>Ends every flow, so each one's reads and sends throw <see cref="ObjectDisposedException"/>. The listeners stay until disposed.</summary>
    internal void EndAllFlows()
    {
        lock (gate)
        {
            foreach (var flow in flows.Values.Distinct().ToArray())
            {
                flow.End();
            }

            flows.Clear();
            movedPorts.Clear();
        }
    }

    /// <summary>Writes one datagram from a flow's current local port to its inner peer.</summary>
    internal void Send(IPEndPoint remote, ushort localPort, ReadOnlyMemory<byte> datagram)
    {
        var maximum = address.AddressFamily == AddressFamily.InterNetworkV6 ? Ipv6MaximumPayload : Ipv4MaximumPayload;
        if (datagram.Length > maximum)
        {
            throw new IOException($"A datagram of {datagram.Length} bytes does not fit one IP packet.");
        }

        sendDatagram(remote.Address, (ushort)remote.Port, localPort, datagram.ToArray());
    }

    private ushort TakeFreePort()
    {
        for (var attempt = 0; attempt < EphemeralPortCount; attempt++)
        {
            var port = (ushort)(FirstEphemeralPort + (int)(nextEphemeral++ % EphemeralPortCount));
            if (!listeners.ContainsKey(port) && !movedPorts.Contains(port))
            {
                return port;
            }
        }

        throw new IOException("Every ephemeral UDP port inside the tunnel is taken.");
    }
}

/// <summary>Names a flow by what the peer's datagrams carry: its address and port and the local port it sent to.</summary>
internal readonly record struct UdpFlowKey(IPAddress RemoteAddress, ushort RemotePort, ushort LocalPort);
