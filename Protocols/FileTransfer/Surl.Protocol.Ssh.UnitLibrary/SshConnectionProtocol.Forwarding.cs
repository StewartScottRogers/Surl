using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ssh;

/// <summary>
/// The <c>direct-tcpip</c> half of the connection protocol (RFC 4254, section 7.2; ADR-0051
/// Amendment 3 decisions 3, 4 and 6): a channel to a destination the forwarding rule admits is
/// opened through the origin connector and relayed by <see cref="SshForwardedChannelRun"/>.
/// </summary>
internal sealed partial class SshConnectionProtocol
{
    private const uint HighestPort = 65535;

    private static readonly TimeSpan OriginConnectTimeout = TimeSpan.FromSeconds(10);

    private async ValueTask AnswerDirectTcpIpAsync(SshTcpForwarding allowed, SshWireReader reader, ChannelOffer offer, CancellationToken cancellationToken)
    {
        var request = ReadDirectTcpIp(reader);
        if (ReserveOpen(allowed, request) is { } reason)
        {
            await RefuseForwardedOpenAsync(request, offer, reason, cancellationToken);

            return;
        }

        // The fault and the connect can take long: they run beside the message loop, which goes on
        // reading the connection's other channels. The reservation counts the open toward the limit.
        handlerRuns.Add(OpenForwardedOffLoopAsync(allowed, request, offer, cancellationToken));
    }

    private async Task OpenForwardedOffLoopAsync(SshTcpForwarding allowed, DirectTcpIpRequest request, ChannelOffer offer, CancellationToken cancellationToken)
    {
        try
        {
            var attempt = await TryConnectAsync(allowed, request, cancellationToken);
            if (attempt.Refusal is { } reason)
            {
                ReleaseReservation();
                await RefuseForwardedOpenAsync(request, offer, reason, cancellationToken);
            }
            else if (attempt.Origin is { } origin)
            {
                await OpenForwardedChannelAsync(origin, request, offer, cancellationToken);
            }
        }
        catch (Exception)
        {
            // The connection was cut off; nothing more can be sent on it.
        }
    }

    private async ValueTask RefuseForwardedOpenAsync(DirectTcpIpRequest request, ChannelOffer offer, SshChannelOpenFailureReason reason, CancellationToken cancellationToken)
    {
        context.Events.Publish(ForwardedChannelEvent(request, SshForwardedChannelPhase.Refused) with { ReasonCode = (uint)reason });
        await RefuseOpenAsync(SshForwardedChannelEvent.CommandName, offer.ClientNumber, reason, cancellationToken);
    }

    // Allowed? Room? (ADR-0051 Amendment 3 decision 6: a fault is asked after the allow check.) A open
    // with room holds a place until it is confirmed or refused, so ten slow opens cannot pass the limit.
    private SshChannelOpenFailureReason? ReserveOpen(SshTcpForwarding allowed, DirectTcpIpRequest request)
    {
        if (!allowed.Rule.Admits(request.Host, request.Port))
        {
            log.Note($"SSH direct-tcpip to {request.LoggedTarget} refused: the host and port are neither loopback nor listed");

            return SshChannelOpenFailureReason.AdministrativelyProhibited;
        }

        lock (channelsGate)
        {
            if (channels.Count + pendingOpens >= MaxOpenChannels)
            {
                return SshChannelOpenFailureReason.ResourceShortage;
            }

            pendingOpens++;

            return null;
        }
    }

    private void ReleaseReservation()
    {
        lock (channelsGate)
        {
            pendingOpens--;
        }
    }

    // Turns the reservation into a channel, unless the connection has begun ending meanwhile.
    private SshSessionChannel? RegisterReserved(ChannelOffer offer)
    {
        lock (channelsGate)
        {
            pendingOpens--;

            return ending ? null : Register(offer.ClientNumber, offer.ClientWindow, offer.ClientMaxPacket);
        }
    }

    // The type-specific fields of RFC 4254, section 7.2: host to connect to, port to connect to,
    // originator address, originator port. Fields cut short or running on are a protocol error.
    private static DirectTcpIpRequest ReadDirectTcpIp(SshWireReader reader)
    {
        var host = Encoding.UTF8.GetString(reader.ReadString().Span);
        var port = reader.ReadUInt32();
        var originatorAddress = Encoding.UTF8.GetString(reader.ReadString().Span);
        var originatorPort = reader.ReadUInt32();
        if (originatorPort > HighestPort || reader.Remaining != 0)
        {
            throw SshDisconnectRequiredException.ProtocolError("The client sent a malformed SSH direct-tcpip channel open.");
        }

        return new DirectTcpIpRequest(host, port, $"{originatorAddress}:{originatorPort}");
    }

    // Faulted? Connectable? Neither refusal nor origin means the connection was dropped by a fault rule.
    private async ValueTask<ForwardAttempt> TryConnectAsync(SshTcpForwarding allowed, DirectTcpIpRequest request, CancellationToken cancellationToken)
    {
        var fault = await SshCommandFaults.FindForwardFaultAsync(context, Connection, authentication.AccountName, request.Target);
        if (fault is { Kind: FaultKind.Drop })
        {
            return default;
        }

        var origin = fault is null ? await ConnectOriginAsync(allowed.Connector, request, cancellationToken) : null;

        return origin is null ? ForwardAttempt.RefusedWith(SshChannelOpenFailureReason.ConnectFailed) : new ForwardAttempt(origin, null);
    }

    private async ValueTask<IConnection?> ConnectOriginAsync(IOriginConnector connector, DirectTcpIpRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await connector.ConnectAsync(request.Host, (int)request.Port, OriginConnectTimeout, cancellationToken);
        }
        catch (OriginConnectionException failure)
        {
            log.Note(DescribeConnectFailure(request, failure.Failure));

            return null;
        }
    }

    // NotAllowed is the connector's check on the resolved addresses, after the rule admitted the host and port.
    private static string DescribeConnectFailure(DirectTcpIpRequest request, OriginConnectionFailure connectorAnswer) =>
        connectorAnswer == OriginConnectionFailure.NotAllowed
            ? $"SSH direct-tcpip to {request.LoggedTarget} refused: the host and port pass, but none of the addresses the host resolves to is loopback or listed"
            : $"SSH direct-tcpip to {request.LoggedTarget} failed: {connectorAnswer}";

    private async ValueTask OpenForwardedChannelAsync(IConnection origin, DirectTcpIpRequest request, ChannelOffer offer, CancellationToken cancellationToken)
    {
        if (RegisterReserved(offer) is not { } channel)
        {
            await origin.DisposeAsync();

            return;
        }

        log.Note($"SSH direct-tcpip channel {channel.Number} opened to {request.LoggedTarget}");
        context.Events.Publish(ForwardedChannelEvent(request, SshForwardedChannelPhase.Opened));
        await ConfirmOpenAsync(channel, cancellationToken);
        await RunForwardedChannelAsync(new SshForwardedChannelRun(this, channel, origin), request, cancellationToken);
    }

    // Runs the relay, then publishes how it went. A connection that is cut off meanwhile ends it silently.
    private async Task RunForwardedChannelAsync(SshForwardedChannelRun run, DirectTcpIpRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await run.RunAsync(cancellationToken);
        }
        catch (Exception)
        {
            // The connection was cut off; nothing more can be sent on it.
        }

        context.Events.Publish(
            ForwardedChannelEvent(request, SshForwardedChannelPhase.Closed)
            with
            { BytesToOrigin = run.BytesToOrigin, BytesFromOrigin = run.BytesFromOrigin, ClosedBy = run.ClosedBy });
    }

    private SshForwardedChannelEvent ForwardedChannelEvent(DirectTcpIpRequest request, SshForwardedChannelPhase phase) =>
        new(context.ExchangeId, authentication.AccountName, request.Target, phase) { Originator = request.Originator };

    private readonly record struct ChannelOffer(uint ClientNumber, uint ClientWindow, uint ClientMaxPacket);

    private readonly record struct DirectTcpIpRequest(string Host, uint Port, string Originator)
    {
        public string Target => $"{Host}:{Port}";

        // The host is the client's text, so the log gets it with no control characters (ADR-0006 section 3).
        public string LoggedTarget => SshLogText.Render(Encoding.UTF8.GetBytes(Target));
    }

    private readonly record struct ForwardAttempt(IConnection? Origin, SshChannelOpenFailureReason? Refusal)
    {
        public static ForwardAttempt RefusedWith(SshChannelOpenFailureReason reason) => new(null, reason);
    }
}
