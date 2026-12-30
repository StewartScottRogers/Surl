using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Qpack;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The extended <c>CONNECT</c> handler for <c>connect-udp</c> (RFC 9298 section 3; ADR-0216 decisions 3 and 4): it judges
/// the request with <see cref="MasqueRequestJudge"/>, opens the outbound UDP flow through <see cref="IUdpOriginConnector"/>,
/// answers <c>200</c> with <c>capsule-protocol: ?1</c> and relays the tunnel with a <see cref="MasqueUdpTunnel"/>. Each
/// refusal, opening and closing is a <see cref="MasqueTunnelEvent"/>.
/// </summary>
/// <param name="judge">Judges each request.</param>
/// <param name="connector">Opens the outbound UDP flows.</param>
/// <param name="context">The exchange: its clock, limits, log and events.</param>
internal sealed class MasqueConnectUdpHandler(MasqueRequestJudge judge, IUdpOriginConnector connector, ExchangeContext context) : IHttp3ExtendedConnectHandler
{
    /// <summary>The <c>:protocol</c> RFC 9298 section 3.4 names.</summary>
    public const string ProtocolName = "connect-udp";

    /// <inheritdoc />
    public string Protocol => ProtocolName;

    /// <inheritdoc />
    public ulong? BidirectionalStreamSignal => null;

    /// <inheritdoc />
    public ulong? UnidirectionalStreamType => null;

    /// <inheritdoc />
    public async Task ServeSessionAsync(Http3ExtendedConnectSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var verdict = await judge.JudgeAsync(session.Head, isConnectUdp: true, cancellationToken);
        if (verdict.Refusal is not null)
        {
            await RefuseAsync(session, verdict.Refusal, verdict.Path.TargetText, cancellationToken);
            return;
        }

        if (await MasqueConnectFaults.FindOnStreamAsync(context, session.RequestStream, session.Head.Target, verdict.AccountName, cancellationToken) is { } fault)
        {
            await MasqueConnectFaults.AnswerAsync(context, session, fault, MasqueTunnelEvent.ConnectUdp, verdict.Path.TargetText, cancellationToken);
            return;
        }

        IUdpOriginFlow flow;
        try
        {
            flow = await connector.ConnectAsync(verdict.Path.Host, verdict.Path.Port, context.Limits.HeadTimeout, cancellationToken);
        }
        catch (OriginConnectionException failure)
        {
            context.Log.Note($"CONNECT-UDP {session.Id} could not open its flow: {failure.Failure}.");
            await RefuseAsync(session, MasqueProxyStatus.ForFailure(failure.Failure), verdict.Path.TargetText, cancellationToken);
            return;
        }

        await ServeTunnelAsync(session, flow, verdict, cancellationToken);
    }

    /// <inheritdoc />
    public Task ServeStreamWithoutSessionAsync(Http3SessionStream stream, CancellationToken cancellationToken) =>
        Task.CompletedTask; // No stream signal or type is registered, so no stream names a session and none is ever handed here.

    private async Task ServeTunnelAsync(Http3ExtendedConnectSession session, IUdpOriginFlow flow, MasqueRequestVerdict verdict, CancellationToken cancellationToken)
    {
        var target = verdict.Path.TargetText;
        var stream = new MasqueFaultingTunnelStream(new Http3MasqueTunnelStream(session), context, session.Head.Target, verdict.AccountName, session.RequestStream);
        var tunnel = new MasqueUdpTunnel(stream, flow, context.TimeProvider, context.Log);
        Exception? answerFailure = null;
        try
        {
            await session.RequestStream.WriteHeadersAsync([new(":status", "200"), new("capsule-protocol", "?1")], endStream: false, cancellationToken);
        }
        catch (Exception failure)
        {
            answerFailure = failure;
        }

        if (answerFailure is not null)
        {
            // The client stopped the stream or the connection ended while the flow was being opened: close the flow, then fail as the write did.
            await flow.DisposeAsync();
            throw answerFailure;
        }

        Publish(session, target, MasqueTunnelEvent.Opened, tunnel);
        await tunnel.RunAsync(cancellationToken);
        await flow.DisposeAsync();
        Publish(session, target, MasqueTunnelEvent.Closed, tunnel);
        await session.RequestStream.WriteDataAsync(ReadOnlyMemory<byte>.Empty, endStream: true, cancellationToken);
    }

    private async Task RefuseAsync(Http3ExtendedConnectSession session, QpackFieldLine[] answer, string target, CancellationToken cancellationToken)
    {
        context.Log.Note($"CONNECT-UDP {session.Id} was answered {answer[0].Value}.");
        context.Events.Publish(new MasqueTunnelEvent(context.ExchangeId, MasqueTunnelEvent.ConnectUdp, target, MasqueTunnelEvent.Refused, 0, 0, 0, 0));
        await session.RequestStream.WriteHeadersAsync(answer, endStream: true, cancellationToken);
    }

    private void Publish(Http3ExtendedConnectSession session, string target, string state, MasqueUdpTunnel tunnel)
    {
        context.Log.Note($"CONNECT-UDP {session.Id} is {state}.");
        context.Events.Publish(new MasqueTunnelEvent(
            context.ExchangeId, MasqueTunnelEvent.ConnectUdp, target, state, tunnel.DatagramsFromClient, tunnel.DatagramsToClient, tunnel.BytesFromClient, tunnel.BytesToClient));
    }
}
