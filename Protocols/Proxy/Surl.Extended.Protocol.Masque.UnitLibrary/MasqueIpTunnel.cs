using System.Collections.Concurrent;
using System.Net;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Quic;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// One open <c>connect-ip</c> tunnel (RFC 9484; ADR-0216 decision 5): a UDP and ICMP-echo gateway for IPv4 packets in HTTP
/// Datagrams with context ID 0. It sends <c>ADDRESS_ASSIGN</c> and <c>ROUTE_ADVERTISEMENT</c> first and answers
/// <c>ADDRESS_REQUEST</c>. A UDP packet is relayed through <see cref="IUdpOriginConnector"/>, one flow per (source port,
/// destination, destination port), at most <see cref="MaximumFlows"/>, each closed after <see cref="FlowIdleTimeout"/> idle
/// on the injected clock. An echo request to the proxy's address is answered; every other packet is dropped or answered with
/// an ICMP error as the decision lists, and an ICMP packet is never answered with an ICMP error (RFC 1122 section 3.2.2).
/// </summary>
/// <param name="session">The extended <c>CONNECT</c> session's capsules and datagrams.</param>
/// <param name="connector">Opens the outbound UDP flows.</param>
/// <param name="settings">The proxy's and the client's addresses.</param>
/// <param name="scope">The destinations and protocol the request is scoped to.</param>
/// <param name="connectTimeout">How long opening a flow may take.</param>
/// <param name="timeProvider">The clock the flow idle timeout runs on.</param>
/// <param name="log">Where a relay failure is noted.</param>
internal sealed class MasqueIpTunnel(
    IMasqueTunnelStream session,
    IUdpOriginConnector connector,
    MasqueIpSettings settings,
    MasqueIpScope scope,
    TimeSpan connectTimeout,
    TimeProvider timeProvider,
    IExchangeLog log)
{
    /// <summary>How long a flow with no datagram either way stays open (ADR-0216 decision 5).</summary>
    public static readonly TimeSpan FlowIdleTimeout = TimeSpan.FromSeconds(120);

    /// <summary>The most flows one tunnel holds open (ADR-0216 decision 5).</summary>
    public const int MaximumFlows = 64;

    /// <summary>The context ID of an IP packet (RFC 9484 section 5).</summary>
    public const ulong IpPacketContextId = 0;

    private const byte TimeToLive = 64;

    private readonly ConcurrentDictionary<FlowKey, IpFlow> flows = new();
    private readonly SemaphoreSlim flowGate = new(1, 1);
    private readonly List<Task> receivers = [];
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

    /// <summary>Relays until the tunnel ends; the caller closes the stream.</summary>
    /// <param name="cancellationToken">Cancelled when the connection ends.</param>
    /// <returns>A task that completes when the tunnel has ended and its flows are closed.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = ended.Token;
        Task[] loops = [ReadCapsulesAsync(token), ReadDatagramsAsync(token), SweepIdleFlowsAsync(token)];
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
    }

    private async Task ReadCapsulesAsync(CancellationToken token)
    {
        try
        {
            await session.WriteCapsuleAsync(MasqueIpCapsules.AddressAssign([new(0, settings.ClientAddress)]), token);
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

        var assigned = false;
        List<MasqueIpCapsules.Assignment> answers = [];
        foreach (var request in requests)
        {
            var isGrantable = !assigned && IsGrantable(request);
            assigned |= isGrantable;
            answers.Add(new(request.RequestId, isGrantable ? settings.ClientAddress : request.Version == 4 ? IPAddress.Any : IPAddress.IPv6Any));
        }

        await session.WriteCapsuleAsync(MasqueIpCapsules.AddressAssign(answers), token);
    }

    // A request is granted the one address when it is IPv4 and asks for no preference or for that address (RFC 9484 section 4.7.2).
    private bool IsGrantable(MasqueIpCapsules.AddressRequest request) =>
        request.Version == 4 && (request.Address.All(octet => octet == 0) || settings.ClientAddress.GetAddressBytes().AsSpan().SequenceEqual(request.Address));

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
        var read = Ipv4PacketReader.Read(packetBytes.Span);
        if (read.Packet is { } packet && packet.Source.Equals(settings.ClientAddress))
        {
            await RouteAsync(packet, packetBytes, token);
        }
    }

    private async Task RouteAsync(Ipv4Packet packet, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        if (packet.Destination.Equals(settings.ProxyAddress))
        {
            await AnswerProxyAddressAsync(packet, original, token);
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

    private async Task AnswerProxyAddressAsync(Ipv4Packet packet, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        if (packet.Protocol == Ipv4Protocols.Icmp)
        {
            if (IcmpMessages.AnswerEcho(packet.Payload.Span).Reply is { } reply)
            {
                await SendIcmpAsync(reply, token);
            }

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
        Ipv4Protocols.Udp => RelayUdpAsync(packet, original, token),
        Ipv4Protocols.Tcp => SendIcmpAsync(MasqueIcmpErrors.DestinationUnreachable(MasqueIcmpErrors.AdministrativelyProhibited, original.Span), token),
        _ => SendIcmpAsync(MasqueIcmpErrors.DestinationUnreachable(MasqueIcmpErrors.ProtocolUnreachable, original.Span), token),
    };

    private async Task RelayUdpAsync(Ipv4Packet packet, ReadOnlyMemory<byte> original, CancellationToken token)
    {
        var read = UdpDatagramReader.Read(packet.Payload.Span, packet.Source, packet.Destination);
        if (read.Datagram is not { DestinationPort: not 0 } datagram)
        {
            return;
        }

        var key = new FlowKey(datagram.SourcePort, MasqueIpAddressNumber.Of(packet.Destination), datagram.DestinationPort);
        if (await OpenFlowAsync(key, packet.Destination, original, token) is { } flow)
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
                await SendIcmpAsync(MasqueIcmpErrors.DestinationUnreachable(MasqueIcmpErrors.AdministrativelyProhibited, original.Span), token);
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
            var code = failure.Failure == OriginConnectionFailure.NotAllowed ? MasqueIcmpErrors.AdministrativelyProhibited : MasqueIcmpErrors.HostUnreachable;
            await SendIcmpAsync(MasqueIcmpErrors.DestinationUnreachable(code, original.Span), token);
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
        var udp = UdpDatagramWriter.Write(new UdpDatagram(flow.Key.DestinationPort, flow.Key.SourcePort, payload), flow.Destination, settings.ClientAddress);
        await SendPacketAsync(new Ipv4Packet(flow.Destination, settings.ClientAddress, Ipv4Protocols.Udp, 0, TimeToLive, udp), token);
    }

    private Task SendIcmpAsync(byte[] message, CancellationToken token) =>
        SendPacketAsync(new Ipv4Packet(settings.ProxyAddress, settings.ClientAddress, Ipv4Protocols.Icmp, 0, TimeToLive, message), token);

    private async Task SendPacketAsync(Ipv4Packet packet, CancellationToken token)
    {
        byte[] httpDatagramPayload = [.. QuicVariableLengthInteger.Encode(IpPacketContextId), .. Ipv4PacketWriter.Write(packet)];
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

    private readonly record struct FlowKey(ushort SourcePort, uint DestinationNumber, ushort DestinationPort);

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
