using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// One open <c>connect-udp</c> tunnel (RFC 9298 sections 4 and 5; ADR-0216 decisions 3 and 4): it relays the payloads of
/// HTTP Datagrams with context ID 0 between the client and one outbound UDP flow, until the request stream ends, the flow
/// has been idle for <see cref="IdleTimeout"/> on the injected clock, or the connection ends.
/// </summary>
/// <remarks>
/// A datagram arrives as a QUIC <c>DATAGRAM</c> or as a <c>DATAGRAM</c> capsule (RFC 9297 section 3.5), and a reply goes
/// out as the first when the client takes datagrams and the frame fits, else as the second
/// (<see cref="IMasqueTunnelStream.SendHttpDatagramAsync"/>). A datagram whose context ID is not 0, whose context ID
/// is cut short, or whose payload cannot be a UDP payload is dropped (RFC 9298 section 4); other capsules are ignored
/// (RFC 9297 section 3.2). The counters count the context-0 payloads relayed, not the dropped ones.
/// </remarks>
/// <param name="session">The extended <c>CONNECT</c> session's capsules and datagrams.</param>
/// <param name="flow">The outbound UDP flow to the target.</param>
/// <param name="timeProvider">The clock the idle timeout runs on.</param>
/// <param name="log">Where a relay failure is noted.</param>
internal sealed class MasqueUdpTunnel(IMasqueTunnelStream session, IUdpOriginFlow flow, TimeProvider timeProvider, IExchangeLog log)
{
    /// <summary>How long a flow with no datagram either way stays open (RFC 9298 leaves it to the proxy; ADR-0216 decision 3).</summary>
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(120);

    /// <summary>The context ID of a UDP payload (RFC 9298 section 4).</summary>
    public const ulong UdpPayloadContextId = 0;

    /// <summary>The longest UDP payload over IPv4 (RFC 768, RFC 791).</summary>
    public const int MaximumUdpPayloadLength = 65507;

    private long lastActivityTicks = timeProvider.GetUtcNow().UtcTicks;
    private long datagramsFromClient;
    private long datagramsToClient;
    private long bytesFromClient;
    private long bytesToClient;

    /// <summary>The datagrams received from the client and relayed.</summary>
    public long DatagramsFromClient => Interlocked.Read(ref datagramsFromClient);

    /// <summary>The datagrams sent to the client.</summary>
    public long DatagramsToClient => Interlocked.Read(ref datagramsToClient);

    /// <summary>The payload bytes received from the client and relayed.</summary>
    public long BytesFromClient => Interlocked.Read(ref bytesFromClient);

    /// <summary>The payload bytes sent to the client.</summary>
    public long BytesToClient => Interlocked.Read(ref bytesToClient);

    /// <summary>Relays until the tunnel ends, which a failure of the flow also does (it is noted); the caller closes the flow and ends the exchange (the HTTP/3 handler ends the request stream, the Upgrade exchange leaves the connection to the serving engine to dispose).</summary>
    /// <param name="cancellationToken">Cancelled when the connection ends.</param>
    /// <returns>A task that completes when the tunnel has ended.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = ended.Token;
        Task[] loops = [ReadCapsulesAsync(token), ReadDatagramsAsync(token), RelayFromOriginAsync(token), WatchIdleAsync(token)];
        await Task.WhenAny(loops);
        await ended.CancelAsync();
        try
        {
            await Task.WhenAll(loops);
        }
        catch (Exception failure)
        {
            // A failed send or receive on the flow ends this tunnel alone; its text is for the operator, never the peer.
            log.Note($"The CONNECT-UDP relay failed: {failure.GetType().Name}: {failure.Message}");
        }
    }

    private async Task ReadCapsulesAsync(CancellationToken token)
    {
        try
        {
            while (await session.ReadCapsuleAsync(token) is { } capsule)
            {
                if (capsule.Type == Http3Capsule.DatagramType)
                {
                    await RelayToOriginAsync(capsule.Value, token);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The tunnel ended while a capsule was awaited.
        }
    }

    private async Task ReadDatagramsAsync(CancellationToken token)
    {
        try
        {
            while (await session.ReceiveDatagramAsync(token) is { } payload)
            {
                await RelayToOriginAsync(payload, token);
            }
        }
        catch (OperationCanceledException)
        {
            // The tunnel ended while a datagram was awaited.
        }
    }

    private async Task RelayToOriginAsync(byte[] httpDatagramPayload, CancellationToken token)
    {
        if (!QuicVariableLengthInteger.TryRead(httpDatagramPayload, out var contextId, out var contextIdLength)
            || contextId != UdpPayloadContextId
            || httpDatagramPayload.Length - contextIdLength > MaximumUdpPayloadLength)
        {
            return;
        }

        var payload = httpDatagramPayload.AsMemory(contextIdLength);
        await flow.SendAsync(payload, token);
        Interlocked.Increment(ref datagramsFromClient);
        Interlocked.Add(ref bytesFromClient, payload.Length);
        Touch();
    }

    private async Task RelayFromOriginAsync(CancellationToken token)
    {
        var buffer = new byte[MaximumUdpPayloadLength];
        try
        {
            while (await flow.ReceiveAsync(buffer, token) is var length and >= 0)
            {
                Touch();
                byte[] httpDatagramPayload = [.. QuicVariableLengthInteger.Encode(UdpPayloadContextId), .. buffer.AsSpan(0, length)];
                if (await session.SendHttpDatagramAsync(httpDatagramPayload, token))
                {
                    Interlocked.Increment(ref datagramsToClient);
                    Interlocked.Add(ref bytesToClient, length);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The tunnel ended while a datagram was awaited.
        }
    }

    private async Task WatchIdleAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                var idle = TimeSpan.FromTicks(timeProvider.GetUtcNow().UtcTicks - Interlocked.Read(ref lastActivityTicks));
                if (idle >= IdleTimeout)
                {
                    return;
                }

                await Task.Delay(IdleTimeout - idle, timeProvider, token);
            }
        }
        catch (OperationCanceledException)
        {
            // The tunnel ended while the flow was still active.
        }
    }

    private void Touch() => Interlocked.Exchange(ref lastActivityTicks, timeProvider.GetUtcNow().UtcTicks);
}
