using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Quic;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// One open <c>connect-ip</c> tunnel (RFC 9484; ADR-0216 decision 5): a UDP and ICMP-echo gateway for IPv4 packets, and when
/// <see cref="MasqueIpSettings.IsIpv6Enabled"/> for IPv6 packets (RFC 8200, answered with ICMPv6, RFC 4443), in HTTP
/// Datagrams with context ID 0. It sends <c>ADDRESS_ASSIGN</c> and <c>ROUTE_ADVERTISEMENT</c> first and answers
/// <c>ADDRESS_REQUEST</c>. A UDP packet is relayed through <see cref="IUdpOriginConnector"/>, one flow per (source port,
/// destination, destination port), at most <see cref="MaximumFlows"/>, each closed after <see cref="FlowIdleTimeout"/> idle
/// on the injected clock. An echo request to the tunnel address is answered; every other packet is dropped or answered with
/// an ICMP error as the decision lists, and an ICMP packet is never answered with an ICMP error (RFC 1122 section 3.2.2).
/// </summary>
/// <param name="session">The extended <c>CONNECT</c> session's capsules and datagrams.</param>
/// <param name="connector">Opens the outbound UDP flows.</param>
/// <param name="settings">The proxy's and the client's addresses.</param>
/// <param name="scope">The destinations and protocol the request is scoped to.</param>
/// <param name="connectTimeout">How long opening a flow may take.</param>
/// <param name="timeProvider">The clock the flow idle timeout runs on.</param>
/// <param name="log">Where a relay failure is noted.</param>
/// <param name="listeners">The listen URLs served on the tunnel address (BL-2800): TCP to a tunnel address a listen URL serves is handed to this session's endpoints; null refuses TCP as before.</param>
internal sealed class MasqueIpTunnel(
    IMasqueTunnelStream session,
    IUdpOriginConnector connector,
    MasqueIpSettings settings,
    MasqueIpScope scope,
    TimeSpan connectTimeout,
    TimeProvider timeProvider,
    IExchangeLog log,
    MasqueTunnelListeners? listeners = null)
{
    /// <summary>How long a flow with no datagram either way stays open (ADR-0216 decision 5).</summary>
    public static readonly TimeSpan FlowIdleTimeout = TimeSpan.FromSeconds(120);

    /// <summary>The most flows one tunnel holds open (ADR-0216 decision 5).</summary>
    public const int MaximumFlows = 64;

    /// <summary>The context ID of an IP packet (RFC 9484 section 5).</summary>
    public const ulong IpPacketContextId = 0;

    private const byte TimeToLive = 64;
    private const int Ipv6Version = 6;
    private const byte Ipv6MulticastPrefix = 0xFF;
    private const uint Ipv6NextHeaderOffset = 6;

    private readonly ConcurrentDictionary<FlowKey, IpFlow> flows = new();
    private readonly SemaphoreSlim flowGate = new(1, 1);
    private readonly List<Task> receivers = [];
    private readonly Channel<byte[]> endpointPackets = Channel.CreateUnbounded<byte[]>();
    private MasqueTunnelSession? endpoints;
    private long datagramsFromClient;
    private long datagramsToClient;
    private long bytesFromClient;
    private long bytesToClient;
    private volatile bool isAborted;

    /// <summary>The IP packets received from the client, relayed or not.</summary>
    public long DatagramsFromClient => Interlocked.Read(ref datagramsFromClient);

    /// <summary>The IP packets sent to the client.</summary>
    public long DatagramsToClient => Interlocked.Read(ref datagramsToClient);

    /// <summary>The bytes of the IP packets received from the client.</summary>
    public long BytesFromClient => Interlocked.Read(ref bytesFromClient);

    /// <summary>The bytes of the IP packets sent to the client.</summary>
    public long BytesToClient => Interlocked.Read(ref bytesToClient);

    /// <summary>Whether the client sent a malformed capsule, or an <c>ADDRESS_REQUEST</c> with no address, which RFC 9484 section 4.7 says aborts the stream.</summary>
    public bool IsAborted => isAborted;

    /// <summary>Relays until the tunnel ends; the caller ends the exchange (an HTTP/3 request stream is ended or, when <see cref="IsAborted"/>, reset; an upgraded connection is aborted when <see cref="IsAborted"/>, else left to the serving engine to dispose).</summary>
    /// <param name="cancellationToken">Cancelled when the connection ends.</param>
    /// <returns>A task that completes when the tunnel has ended and its flows are closed.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = ended.Token;
        endpoints = listeners?.OpenSession(new EndpointPacketSink(endpointPackets.Writer));
        Task[] loops = [ReadCapsulesAsync(token), ReadDatagramsAsync(token), SweepIdleFlowsAsync(token), SendEndpointPacketsAsync(token)];
        await Task.WhenAny(loops);
        await ended.CancelAsync();
        try
        {
            await Task.WhenAll(loops);
        }
        catch (Exception failure)
        {
            LogFailure(failure);
        }

        await CloseFlowsAsync();
        if (endpoints is not null)
        {
            await listeners!.CloseSessionAsync(endpoints);
        }
    }

    private async Task ReadCapsulesAsync(CancellationToken token)
    {
        try
        {
            await session.WriteCapsuleAsync(MasqueIpCapsules.AddressAssign(UnsolicitedAssignments()), token);
            await session.WriteCapsuleAsync(MasqueIpCapsules.RouteAdvertisement(scope), token);
            while (!isAborted && await session.ReadCapsuleAsync(token) is { } capsule)
            {
                await HandleCapsuleAsync(capsule, token);
            }
        }
        catch (OperationCanceledException)
        {
            // The tunnel ended while a capsule was awaited.
        }
    }

    private async Task HandleCapsuleAsync(Http3Capsule capsule, CancellationToken token)
    {
        if (capsule.Type == Http3Capsule.DatagramType)
        {
            await HandleHttpDatagramAsync(capsule.Value, token);
        }
        else if (capsule.Type == MasqueIpCapsules.AddressRequestType)
        {
            await AnswerAddressRequestAsync(capsule.Value, token);
        }
    }

    private async Task AnswerAddressRequestAsync(byte[] value, CancellationToken token)
    {
        if (MasqueIpCapsules.TryReadAddressRequests(value) is not { } requests)
        {
            isAborted = true;
            return;
        }

        HashSet<byte> grantedVersions = [];
        List<MasqueIpCapsules.Assignment> answers = [];
        foreach (var request in requests)
        {
            var address = AssignedAddress(request.Version);
            var isGrantable = address is not null && !grantedVersions.Contains(request.Version) && IsNoPreferenceOrAssigned(request, address);
            if (isGrantable)
            {
                grantedVersions.Add(request.Version);
            }

            answers.Add(new(request.RequestId, isGrantable ? address! : request.Version == 4 ? IPAddress.Any : IPAddress.IPv6Any));
        }

        await session.WriteCapsuleAsync(MasqueIpCapsules.AddressAssign(answers), token);
    }

    // The unsolicited ADDRESS_ASSIGN gives the client its one address of each family the tunnel carries (request ID 0, RFC 9484 section 4.7.1).
    private List<MasqueIpCapsules.Assignment> UnsolicitedAssignments()
    {
        List<MasqueIpCapsules.Assignment> assignments = [new(0, settings.ClientAddress)];
        if (settings.IsIpv6Enabled)
        {
            assignments.Add(new(0, ClientV6));
        }

        return assignments;
    }

    private IPAddress? AssignedAddress(byte version) => version == 4 ? settings.ClientAddress : settings.IsIpv6Enabled ? settings.ClientAddressV6 : null;

    // A request is granted the family's one address when it asks for no preference or for that address (RFC 9484 section 4.7.2).
    private static bool IsNoPreferenceOrAssigned(MasqueIpCapsules.AddressRequest request, IPAddress assigned) =>
        request.Address.All(octet => octet == 0) || assigned.GetAddressBytes().AsSpan().SequenceEqual(request.Address);

    private async Task ReadDatagramsAsync(CancellationToken token)
    {
        try
        {
            while (await session.ReceiveDatagramAsync(token) is { } payload)
            {
                await HandleHttpDatagramAsync(payload, token);
            }
        }
        catch (OperationCanceledException)
        {
            // The tunnel ended while a datagram was awaited.
        }
    }

    private async Task HandleHttpDatagramAsync(byte[] httpDatagramPayload, CancellationToken token)
    {
        if (!QuicVariableLengthInteger.TryRead(httpDatagramPayload, out var contextId, out var contextIdLength) || contextId != IpPacketContextId)
        {
            return;
        }

        var packetBytes = httpDatagramPayload.AsMemory(contextIdLength);
        Interlocked.Increment(ref datagramsFromClient);
        Interlocked.Add(ref bytesFromClient, packetBytes.Length);
        if (packetBytes.Length > 0 && packetBytes.Span[0] >> 4 == Ipv6Version)
        {
            await HandleIpv6PacketAsync(packetBytes, token);
            return;
        }

        var read = Ipv4PacketReader.Read(packetBytes.Span);
        if (read.Packet is { } packet && packet.Source.Equals(settings.ClientAddress))
        {
            await RouteAsync(packet, packetBytes, token);
        }
    }

    // IPv6 is carried only when the settings give the tunnel its two IPv6 addresses; a malformed packet, one with an extension
    // header the reader does not take (RFC 8200 section 4) and one from any source but the assigned address are dropped.
    private async Task HandleIpv6PacketAsync(ReadOnlyMemory<byte> packetBytes, CancellationToken token)
    {
        if (!settings.IsIpv6Enabled)
        {
            return;
        }

        var read = Ipv6PacketReader.Read(packetBytes.Span);
        if (read.Packet is { } packet && packet.Source.Equals(settings.ClientAddressV6))
        {
            await RouteIpv6Async(packet, packetBytes[..(Ipv6PacketReader.HeaderLength + packet.Payload.Length)], token);
        }
    }

    private async Task RouteIpv6Async(Ipv6Packet packet, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        if (packet.Destination.Equals(settings.TunnelAddressV6))
        {
            await AnswerIpv6TunnelAddressAsync(packet, original, token);
        }
        else if (packet.Destination.GetAddressBytes()[0] == Ipv6MulticastPrefix || packet.NextHeader == Ipv6NextHeaders.Icmpv6)
        {
            // No error answers a multicast destination (RFC 4443 section 2.4 (e.3)), and no raw socket exists for ICMPv6 to another address.
        }
        else if (!scope.Covers(packet.Destination, packet.NextHeader))
        {
            await SendIpv6IcmpAsync(Icmpv6Messages.WriteDestinationUnreachable(Icmpv6Messages.AdministrativelyProhibitedCode, original.Span, ClientV6, TunnelV6), token);
        }
        else if (packet.HopLimit <= 1)
        {
            await SendIpv6IcmpAsync(Icmpv6Messages.WriteHopLimitExceeded(original.Span, ClientV6, TunnelV6), token);
        }
        else
        {
            await RelayIpv6ByProtocolAsync(packet, original, token);
        }
    }

    private async Task AnswerIpv6TunnelAddressAsync(Ipv6Packet packet, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        if (packet.NextHeader == Ipv6NextHeaders.Icmpv6)
        {
            if (Icmpv6Messages.AnswerEcho(packet.Payload.Span, ClientV6, TunnelV6).Reply is { } reply)
            {
                await SendIpv6IcmpAsync(reply, token);
            }

            return;
        }

        if (IsServedByAnEndpoint(packet.NextHeader == Ipv6NextHeaders.Tcp, packet.NextHeader == Ipv6NextHeaders.Udp, packet.Destination))
        {
            endpoints!.Receive(packet.Destination, original.Span);
            return;
        }

        var error = packet.NextHeader switch
        {
            Ipv6NextHeaders.Udp => Icmpv6Messages.WritePortUnreachable(original.Span, ClientV6, TunnelV6),
            Ipv6NextHeaders.Tcp => Icmpv6Messages.WriteDestinationUnreachable(Icmpv6Messages.AdministrativelyProhibitedCode, original.Span, ClientV6, TunnelV6),
            _ => Icmpv6Messages.WriteUnrecognizedNextHeader(Ipv6NextHeaderOffset, original.Span, ClientV6, TunnelV6),
        };
        await SendIpv6IcmpAsync(error, token);
    }

    private Task RelayIpv6ByProtocolAsync(Ipv6Packet packet, ReadOnlyMemory<byte> original, CancellationToken token) => packet.NextHeader switch
    {
        Ipv6NextHeaders.Udp => RelayUdpAsync(packet.Source, packet.Destination, packet.Payload, original, token),
        Ipv6NextHeaders.Tcp => SendIpv6IcmpAsync(Icmpv6Messages.WriteDestinationUnreachable(Icmpv6Messages.AdministrativelyProhibitedCode, original.Span, ClientV6, TunnelV6), token),
        _ => SendIpv6IcmpAsync(Icmpv6Messages.WriteUnrecognizedNextHeader(Ipv6NextHeaderOffset, original.Span, ClientV6, TunnelV6), token),
    };

    // TCP or UDP to a tunnel address a listen URL serves belongs to this session's endpoints, which answer an unserved port with a RST or ICMP port unreachable.
    private bool IsServedByAnEndpoint(bool isTcp, bool isUdp, IPAddress destination) =>
        endpoints is not null && (isTcp && listeners!.IsListeningOn(destination) || isUdp && listeners!.IsServingDatagramsOn(destination));

    private async Task SendEndpointPacketsAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                await SendPacketAsync(await endpointPackets.Reader.ReadAsync(token), token);
            }
        }
        catch (OperationCanceledException)
        {
            // The tunnel ended while a packet was awaited.
        }
    }

    private IPAddress ClientV6 => settings.ClientAddressV6!;

    private IPAddress TunnelV6 => settings.TunnelAddressV6!;

    private async Task RouteAsync(Ipv4Packet packet, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        if (packet.Destination.Equals(settings.TunnelAddress))
        {
            await AnswerTunnelAddressAsync(packet, original, token);
        }
        else if (packet.Protocol == Ipv4Protocols.Icmp)
        {
            // No raw socket exists, so an ICMP packet to another address is dropped.
        }
        else if (!scope.Covers(packet.Destination, packet.Protocol))
        {
            await SendIcmpAsync(MasqueIcmpErrors.DestinationUnreachable(MasqueIcmpErrors.AdministrativelyProhibited, original.Span), token);
        }
        else if (packet.TimeToLive <= 1)
        {
            await SendIcmpAsync(MasqueIcmpErrors.TimeExceeded(original.Span), token);
        }
        else
        {
            await RelayByProtocolAsync(packet, original, token);
        }
    }

    private async Task AnswerTunnelAddressAsync(Ipv4Packet packet, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        if (packet.Protocol == Ipv4Protocols.Icmp)
        {
            if (IcmpMessages.AnswerEcho(packet.Payload.Span).Reply is { } reply)
            {
                await SendIcmpAsync(reply, token);
            }

            return;
        }

        if (IsServedByAnEndpoint(packet.Protocol == Ipv4Protocols.Tcp, packet.Protocol == Ipv4Protocols.Udp, packet.Destination))
        {
            endpoints!.Receive(packet.Destination, original.Span);
            return;
        }

        var code = packet.Protocol switch
        {
            Ipv4Protocols.Udp => MasqueIcmpErrors.PortUnreachable,
            Ipv4Protocols.Tcp => MasqueIcmpErrors.AdministrativelyProhibited,
            _ => MasqueIcmpErrors.ProtocolUnreachable,
        };
        await SendIcmpAsync(MasqueIcmpErrors.DestinationUnreachable(code, original.Span), token);
    }

    private Task RelayByProtocolAsync(Ipv4Packet packet, ReadOnlyMemory<byte> original, CancellationToken token) => packet.Protocol switch
    {
        Ipv4Protocols.Udp => RelayUdpAsync(packet.Source, packet.Destination, packet.Payload, original, token),
        Ipv4Protocols.Tcp => SendIcmpAsync(MasqueIcmpErrors.DestinationUnreachable(MasqueIcmpErrors.AdministrativelyProhibited, original.Span), token),
        _ => SendIcmpAsync(MasqueIcmpErrors.DestinationUnreachable(MasqueIcmpErrors.ProtocolUnreachable, original.Span), token),
    };

    // The source and destination are of one family; an IPv6 datagram must carry a checksum (RFC 8200 section 8.1), which the reader checks.
    private async Task RelayUdpAsync(IPAddress source, IPAddress destination, ReadOnlyMemory<byte> udpBytes, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        var read = UdpDatagramReader.Read(udpBytes.Span, source, destination);
        if (read.Datagram is not { DestinationPort: not 0 } datagram)
        {
            return;
        }

        var key = new FlowKey(datagram.SourcePort, destination, datagram.DestinationPort);
        if (await OpenFlowAsync(key, destination, original, token) is { } flow)
        {
            await flow.Origin.SendAsync(datagram.Payload, token);
        }
    }

    // Finds or opens the flow under the gate, so the sweep never closes it between the lookup and the send.
    private async Task<IpFlow?> OpenFlowAsync(FlowKey key, IPAddress destination, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        await flowGate.WaitAsync(token);
        try
        {
            if (flows.TryGetValue(key, out var existing))
            {
                existing.Touch(timeProvider);
                return existing;
            }

            if (flows.Count >= MaximumFlows)
            {
                await SendUnreachableAsync(destination, isProhibited: true, original, token);
                return null;
            }

            return await ConnectFlowAsync(key, destination, original, token);
        }
        finally
        {
            flowGate.Release();
        }
    }

    private async Task<IpFlow?> ConnectFlowAsync(FlowKey key, IPAddress destination, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        IUdpOriginFlow origin;
        try
        {
            origin = await connector.ConnectAsync(destination.ToString(), key.DestinationPort, connectTimeout, token);
        }
        catch (OriginConnectionException failure)
        {
            await SendUnreachableAsync(destination, failure.Failure == OriginConnectionFailure.NotAllowed, original, token);
            return null;
        }

        var flow = new IpFlow(key, destination, origin, timeProvider);
        flows[key] = flow;
        receivers.Add(RelayFromOriginAsync(flow, token));
        return flow;
    }

    // Never throws: a failure of one flow is noted and closes that flow alone.
    private async Task RelayFromOriginAsync(IpFlow flow, CancellationToken token)
    {
        var buffer = new byte[MasqueUdpTunnel.MaximumUdpPayloadLength];
        try
        {
            while (await flow.Origin.ReceiveAsync(buffer, token) is var length and >= 0)
            {
                flow.Touch(timeProvider);
                await SendUdpReplyAsync(flow, buffer.AsMemory(0, length), token);
            }
        }
        catch (OperationCanceledException)
        {
            // The tunnel ended while a datagram was awaited.
        }
        catch (Exception failure)
        {
            LogFailure(failure);
        }

        // Every way out of the loop above is caught, so this always runs: the flow leaves the table and is closed.
        flows.TryRemove(new KeyValuePair<FlowKey, IpFlow>(flow.Key, flow));
        await flow.Origin.DisposeAsync();
    }

    private async Task SendUdpReplyAsync(IpFlow flow, ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        var isIpv6 = flow.Destination.AddressFamily == AddressFamily.InterNetworkV6;
        var client = isIpv6 ? ClientV6 : settings.ClientAddress;
        var udp = UdpDatagramWriter.Write(new UdpDatagram(flow.Key.DestinationPort, flow.Key.SourcePort, payload), flow.Destination, client);
        await SendPacketAsync(
            isIpv6
                ? Ipv6PacketWriter.Write(new Ipv6Packet(flow.Destination, client, Ipv6NextHeaders.Udp, TimeToLive, udp))
                : Ipv4PacketWriter.Write(new Ipv4Packet(flow.Destination, client, Ipv4Protocols.Udp, 0, TimeToLive, udp)),
            token);
    }

    // Destination unreachable in the family of the packet that provoked it: code 13 or 1 when prohibited, host or address unreachable otherwise.
    private Task SendUnreachableAsync(IPAddress destination, bool isProhibited, ReadOnlyMemory<byte> original, CancellationToken token) =>
        destination.AddressFamily == AddressFamily.InterNetworkV6
            ? SendIpv6IcmpAsync(
                Icmpv6Messages.WriteDestinationUnreachable(isProhibited ? Icmpv6Messages.AdministrativelyProhibitedCode : Icmpv6Messages.AddressUnreachableCode, original.Span, ClientV6, TunnelV6),
                token)
            : SendIcmpAsync(MasqueIcmpErrors.DestinationUnreachable(isProhibited ? MasqueIcmpErrors.AdministrativelyProhibited : MasqueIcmpErrors.HostUnreachable, original.Span), token);

    private Task SendIcmpAsync(byte[] message, CancellationToken token) =>
        SendPacketAsync(Ipv4PacketWriter.Write(new Ipv4Packet(settings.TunnelAddress, settings.ClientAddress, Ipv4Protocols.Icmp, 0, TimeToLive, message)), token);

    private Task SendIpv6IcmpAsync(byte[] message, CancellationToken token) =>
        SendPacketAsync(Ipv6PacketWriter.Write(new Ipv6Packet(TunnelV6, ClientV6, Ipv6NextHeaders.Icmpv6, TimeToLive, message)), token);

    private async Task SendPacketAsync(byte[] packet, CancellationToken token)
    {
        byte[] httpDatagramPayload = [.. QuicVariableLengthInteger.Encode(IpPacketContextId), .. packet];
        if (await session.SendHttpDatagramAsync(httpDatagramPayload, token))
        {
            Interlocked.Increment(ref datagramsToClient);
            Interlocked.Add(ref bytesToClient, httpDatagramPayload.Length - 1);
        }
    }

    private async Task SweepIdleFlowsAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                var next = await CloseIdleFlowsAsync(token);
                await Task.Delay(next, timeProvider, token);
            }
        }
        catch (OperationCanceledException)
        {
            // The tunnel ended while the flows were still active.
        }
    }

    // Closes the flows idle for FlowIdleTimeout and says how long until the next could be.
    private async Task<TimeSpan> CloseIdleFlowsAsync(CancellationToken token)
    {
        await flowGate.WaitAsync(token);
        try
        {
            var next = FlowIdleTimeout;
            foreach (var flow in flows.Values)
            {
                var idle = flow.IdleFor(timeProvider);
                if (idle < FlowIdleTimeout)
                {
                    next = TimeSpan.FromTicks(Math.Min(next.Ticks, (FlowIdleTimeout - idle).Ticks));
                    continue;
                }

                flows.TryRemove(new KeyValuePair<FlowKey, IpFlow>(flow.Key, flow));
                await flow.Origin.DisposeAsync();
            }

            return next;
        }
        finally
        {
            flowGate.Release();
        }
    }

    // Every receiver disposes its own flow as it ends, which the tunnel's cancellation makes it do.
    private Task CloseFlowsAsync() => Task.WhenAll(receivers);

    private void LogFailure(Exception failure) =>
        log.Note($"The CONNECT-IP relay failed: {failure.GetType().Name}: {failure.Message}");

    // The endpoints write in order into one queue, which one loop sends, so TCP segments keep their order.
    private sealed class EndpointPacketSink(ChannelWriter<byte[]> writer) : ITunnelPacketSink
    {
        public void Send(IPAddress destination, ReadOnlyMemory<byte> packet) => writer.TryWrite(packet.ToArray());
    }

    private readonly record struct FlowKey(ushort SourcePort, IPAddress Destination, ushort DestinationPort);

    private sealed class IpFlow(FlowKey key, IPAddress destination, IUdpOriginFlow origin, TimeProvider timeProvider)
    {
        private long lastActivityTicks = timeProvider.GetUtcNow().UtcTicks;

        public FlowKey Key => key;

        public IPAddress Destination => destination;

        public IUdpOriginFlow Origin => origin;

        public void Touch(TimeProvider clock) => Interlocked.Exchange(ref lastActivityTicks, clock.GetUtcNow().UtcTicks);

        public TimeSpan IdleFor(TimeProvider clock) => TimeSpan.FromTicks(clock.GetUtcNow().UtcTicks - Interlocked.Read(ref lastActivityTicks));
    }
}
