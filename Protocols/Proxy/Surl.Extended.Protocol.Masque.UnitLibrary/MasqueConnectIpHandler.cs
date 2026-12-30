using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Qpack;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The extended <c>CONNECT</c> handler for <c>connect-ip</c> (RFC 9484 section 4; ADR-0216 decisions 3 and 5): it judges the
/// request with <see cref="MasqueRequestJudge"/>, scopes the tunnel to the request's <c>target</c> and <c>ipproto</c>, answers
/// <c>200</c> with <c>capsule-protocol: ?1</c> and relays the tunnel with a <see cref="MasqueIpTunnel"/>. Each refusal, opening
/// and closing is a <see cref="MasqueTunnelEvent"/>; a tunnel the client aborted is reset <c>H3_MESSAGE_ERROR</c>.
/// </summary>
/// <param name="judge">Judges each request.</param>
/// <param name="connector">Opens the outbound UDP flows of the tunnel.</param>
/// <param name="settings">The proxy's and the client's addresses and the routes.</param>
/// <param name="context">The exchange: its clock, limits, log and events.</param>
/// <param name="listeners">The listen URLs served inside the tunnel on the tunnel address (BL-2800); null serves none.</param>
internal sealed class MasqueConnectIpHandler(MasqueRequestJudge judge, IUdpOriginConnector connector, MasqueIpSettings settings, ExchangeContext context, MasqueTunnelListeners? listeners = null) : IHttp3ExtendedConnectHandler
{
    /// <summary>The <c>:protocol</c> RFC 9484 section 4.2 names.</summary>
    public const string ProtocolName = "connect-ip";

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
        var verdict = await judge.JudgeAsync(session.Head, isConnectUdp: false, cancellationToken, isConnectIp: true);
        if (verdict.Refusal is not null)
        {
            await RefuseAsync(session, verdict.Refusal, verdict.Path.TargetText, cancellationToken);
            return;
        }

        var scope = MasqueIpScope.TryCreate(verdict.Path.Host, verdict.Path.Port, settings, out var failure);
        if (scope is null)
        {
            await RefuseAsync(session, MasqueProxyStatus.ForFailure(failure), verdict.Path.TargetText, cancellationToken);
            return;
        }

        if (await MasqueConnectFaults.FindOnStreamAsync(context, session.RequestStream, session.Head.Target, verdict.AccountName, cancellationToken) is { } fault)
        {
            await MasqueConnectFaults.AnswerAsync(context, session, fault, MasqueTunnelEvent.ConnectIp, verdict.Path.TargetText, cancellationToken);
            return;
        }

        await ServeTunnelAsync(session, scope, verdict, cancellationToken);
    }

    /// <inheritdoc />
    public Task ServeStreamWithoutSessionAsync(Http3SessionStream stream, CancellationToken cancellationToken) =>
        Task.CompletedTask; // No stream signal or type is registered, so no stream names a session and none is ever handed here.

    private async Task ServeTunnelAsync(Http3ExtendedConnectSession session, MasqueIpScope scope, MasqueRequestVerdict verdict, CancellationToken cancellationToken)
    {
        var target = verdict.Path.TargetText;
        var stream = new MasqueFaultingTunnelStream(new Http3MasqueTunnelStream(session), context, session.Head.Target, verdict.AccountName, session.RequestStream);
        var tunnel = new MasqueIpTunnel(stream, connector, settings, scope, context.Limits.HeadTimeout, context.TimeProvider, context.Log, listeners);
        await session.RequestStream.WriteHeadersAsync([new(":status", "200"), new("capsule-protocol", "?1")], endStream: false, cancellationToken);
        Publish(session, target, MasqueTunnelEvent.Opened, tunnel);
        await tunnel.RunAsync(cancellationToken);
        Publish(session, target, MasqueTunnelEvent.Closed, tunnel);
        if (tunnel.IsAborted)
        {
            await session.RequestStream.ResetAsync(Http3ErrorCode.MessageError, "a malformed or empty ADDRESS_REQUEST capsule", cancellationToken);
            return;
        }

        await session.RequestStream.WriteDataAsync(ReadOnlyMemory<byte>.Empty, endStream: true, cancellationToken);
    }

    private async Task RefuseAsync(Http3ExtendedConnectSession session, QpackFieldLine[] answer, string target, CancellationToken cancellationToken)
    {
        context.Log.Note($"CONNECT-IP {session.Id} was answered {answer[0].Value}.");
        context.Events.Publish(new MasqueTunnelEvent(context.ExchangeId, MasqueTunnelEvent.ConnectIp, target, MasqueTunnelEvent.Refused, 0, 0, 0, 0));
        await session.RequestStream.WriteHeadersAsync(answer, endStream: true, cancellationToken);
    }

    private void Publish(Http3ExtendedConnectSession session, string target, string state, MasqueIpTunnel tunnel)
    {
        context.Log.Note($"CONNECT-IP {session.Id} is {state}.");
        context.Events.Publish(new MasqueTunnelEvent(
            context.ExchangeId, MasqueTunnelEvent.ConnectIp, target, state, tunnel.DatagramsFromClient, tunnel.DatagramsToClient, tunnel.BytesFromClient, tunnel.BytesToClient));
    }
}
