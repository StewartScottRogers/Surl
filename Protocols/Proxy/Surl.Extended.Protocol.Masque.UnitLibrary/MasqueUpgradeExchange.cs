using System.Globalization;
using System.Text;
using Surl.Http3;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.Qpack;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// One connection of <see cref="MasqueUpgradeProtocolServer"/>: reads the request head, judges it with
/// <see cref="MasqueRequestJudge"/> as the HTTP/3 handlers do (the head mapped as an extended <c>CONNECT</c> over <c>https</c>),
/// asks the fault plan, opens what the tunnel needs, answers <c>101</c> and runs a <see cref="MasqueUdpTunnel"/> or
/// <see cref="MasqueIpTunnel"/> over an <see cref="Http1MasqueTunnelStream"/>.
/// </summary>
internal sealed class MasqueUpgradeExchange(
    IConnection connection,
    ExchangeContext context,
    IAuthenticationPolicy authenticationPolicy,
    IUdpOriginConnector connector,
    MasqueIpSettings ipSettings,
    MasqueTunnelListeners? tunnelListeners)
{
    private static readonly HashSet<HttpRequestHeadReadOutcome> SilentOutcomes =
    [
        HttpRequestHeadReadOutcome.ConnectionClosed,
        HttpRequestHeadReadOutcome.ConnectionClosedBeforeHeadEnded,
        HttpRequestHeadReadOutcome.HeadTimedOut,
        HttpRequestHeadReadOutcome.HeadTimedOutBeforeAnyByte,
    ];

    private static readonly Dictionary<int, string> ReasonPhrases = new()
    {
        [101] = "Switching Protocols",
        [400] = "Bad Request",
        [403] = "Forbidden",
        [404] = "Not Found",
        [405] = "Method Not Allowed",
        [407] = "Proxy Authentication Required",
        [502] = "Bad Gateway",
        [504] = "Gateway Timeout",
    };

    private readonly HttpConnectionReader reader = new(connection, context.Limits.MaxRequestHeadBytes);

    /// <summary>Serves the connection's one request.</summary>
    /// <returns>A task that completes when the tunnel has ended or the request has been refused.</returns>
    public async Task RunAsync()
    {
        var cancellationToken = context.CancellationToken;
        var read = await reader.ReadNextRequestHeadAsync(context, isFirstHead: true);
        if (read.Head is not { } head)
        {
            await AnswerUnreadableHeadAsync(read.Outcome, cancellationToken);
            return;
        }

        var upgrade = UpgradeProtocolOf(head);
        var isConnectUdp = upgrade == MasqueConnectUdpHandler.ProtocolName;
        var isConnectIp = upgrade == MasqueConnectIpHandler.ProtocolName;
        var session = authenticationPolicy.StartHttpConnection(connection.TlsSession, LoginExchange.Of(context));
        var judge = new MasqueRequestJudge(new MasqueProxyAuthentication(session, cancellationToken), context.ListenUrl.Path ?? string.Empty);
        var request = AsExtendedConnect(head);
        var verdict = await judge.JudgeAsync(request, isConnectUdp, cancellationToken, isConnectIp);
        var kind = isConnectUdp ? MasqueTunnelEvent.ConnectUdp : MasqueTunnelEvent.ConnectIp;
        if (verdict.Refusal is not null)
        {
            await RefuseAsync(verdict.Refusal, upgrade is null ? null : kind, verdict.Path.TargetText, cancellationToken);
            return;
        }

        if (await MasqueConnectFaults.FindAsync(context, request.Target, verdict.AccountName, connection) is { } fault)
        {
            await AnswerFaultAsync(fault, kind, verdict.Path.TargetText, cancellationToken);
            return;
        }

        var stream = new MasqueFaultingTunnelStream(new Http1MasqueTunnelStream(connection, reader), context, request.Target, verdict.AccountName, upgradedConnection: connection);
        await (isConnectUdp
            ? ServeConnectUdpAsync(stream, verdict, cancellationToken)
            : ServeConnectIpAsync(stream, verdict, cancellationToken));
    }

    // The protocol the request upgrades to, lower case: a GET whose Connection lists upgrade and whose Upgrade lists connect-udp or connect-ip.
    private static string? UpgradeProtocolOf(HttpRequestHead head)
    {
        if (head.Method != "GET" || !TokensOf(head, "connection").Contains("upgrade", StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        return TokensOf(head, "upgrade")
            .Select(token => token.ToLowerInvariant())
            .FirstOrDefault(token => token is MasqueConnectUdpHandler.ProtocolName or MasqueConnectIpHandler.ProtocolName);
    }

    private static IEnumerable<string> TokensOf(HttpRequestHead head, string fieldName) =>
        head.GetFieldValues(fieldName).SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    // The request as the judge reads an extended CONNECT: the connection is TLS, so the scheme is https, and the authority is the
    // absolute-form target's or else Host (RFC 9112 section 3.2.2: a server accepts absolute-form, whose authority replaces Host).
    private static Http3RequestHead AsExtendedConnect(HttpRequestHead head)
    {
        var (authority, path) = SplitTarget(head.RequestTarget);
        return new(
            head.Method,
            path,
            authority ?? head.GetFieldValues("host").FirstOrDefault(),
            [.. head.Fields.Select(field => new KeyValuePair<string, string>(field.Name.ToLowerInvariant(), field.Value))],
            ContentLength: null,
            ExpectsContinue: false)
        {
            Scheme = "https",
        };
    }

    // An origin-form target is its own path; an absolute-form one, scheme://authority/path, is split into its authority and path.
    private static (string? Authority, string Path) SplitTarget(string target)
    {
        var schemeEnd = target.IndexOf("://", StringComparison.Ordinal);
        if (target.StartsWith('/') || schemeEnd < 0)
        {
            return (null, target);
        }

        var pathStart = target.IndexOf('/', schemeEnd + 3);
        return pathStart < 0 ? (target[(schemeEnd + 3)..], "/") : (target[(schemeEnd + 3)..pathStart], target[pathStart..]);
    }

    private async Task AnswerUnreadableHeadAsync(HttpRequestHeadReadOutcome outcome, CancellationToken cancellationToken)
    {
        if (!SilentOutcomes.Contains(outcome))
        {
            await WriteResponseAsync(MasqueStatuses.BadRequest, [], null, cancellationToken);
        }
    }

    private async Task ServeConnectUdpAsync(MasqueFaultingTunnelStream stream, MasqueRequestVerdict verdict, CancellationToken cancellationToken)
    {
        var target = verdict.Path.TargetText;
        IUdpOriginFlow flow;
        try
        {
            flow = await connector.ConnectAsync(verdict.Path.Host, verdict.Path.Port, context.Limits.HeadTimeout, cancellationToken);
        }
        catch (OriginConnectionException failure)
        {
            context.Log.Note($"CONNECT-UDP could not open its flow: {failure.Failure}.");
            await RefuseAsync(MasqueProxyStatus.ForFailure(failure.Failure), MasqueTunnelEvent.ConnectUdp, target, cancellationToken);
            return;
        }

        await using (flow)
        {
            var tunnel = new MasqueUdpTunnel(stream, flow, context.TimeProvider, context.Log);
            await SwitchProtocolsAsync(MasqueConnectUdpHandler.ProtocolName, cancellationToken);
            Publish(MasqueTunnelEvent.ConnectUdp, target, MasqueTunnelEvent.Opened, tunnel.DatagramsFromClient, tunnel.DatagramsToClient, tunnel.BytesFromClient, tunnel.BytesToClient);
            await tunnel.RunAsync(cancellationToken);
            Publish(MasqueTunnelEvent.ConnectUdp, target, MasqueTunnelEvent.Closed, tunnel.DatagramsFromClient, tunnel.DatagramsToClient, tunnel.BytesFromClient, tunnel.BytesToClient);
        }
    }

    private async Task ServeConnectIpAsync(MasqueFaultingTunnelStream stream, MasqueRequestVerdict verdict, CancellationToken cancellationToken)
    {
        var target = verdict.Path.TargetText;
        var scope = MasqueIpScope.TryCreate(verdict.Path.Host, verdict.Path.Port, ipSettings, out var failure);
        if (scope is null)
        {
            await RefuseAsync(MasqueProxyStatus.ForFailure(failure), MasqueTunnelEvent.ConnectIp, target, cancellationToken);
            return;
        }

        var tunnel = new MasqueIpTunnel(stream, connector, ipSettings, scope, context.Limits.HeadTimeout, context.TimeProvider, context.Log, tunnelListeners);
        await SwitchProtocolsAsync(MasqueConnectIpHandler.ProtocolName, cancellationToken);
        Publish(MasqueTunnelEvent.ConnectIp, target, MasqueTunnelEvent.Opened, tunnel.DatagramsFromClient, tunnel.DatagramsToClient, tunnel.BytesFromClient, tunnel.BytesToClient);
        await tunnel.RunAsync(cancellationToken);
        Publish(MasqueTunnelEvent.ConnectIp, target, MasqueTunnelEvent.Closed, tunnel.DatagramsFromClient, tunnel.DatagramsToClient, tunnel.BytesFromClient, tunnel.BytesToClient);
        if (tunnel.IsAborted)
        {
            // RFC 9484 section 4.7: a malformed capsule aborts the stream, which on a connection is a reset.
            connection.Abort();
        }
    }

    private Task SwitchProtocolsAsync(string protocol, CancellationToken cancellationToken)
    {
        var head = $"HTTP/1.1 101 {ReasonPhrases[101]}\r\nconnection: Upgrade\r\nupgrade: {protocol}\r\ncapsule-protocol: ?1\r\n\r\n";
        return connection.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).AsTask();
    }

    private async Task RefuseAsync(QpackFieldLine[] answer, string? tunnelKind, string target, CancellationToken cancellationToken)
    {
        context.Log.Note($"MASQUE upgrade was answered {answer[0].Value}.");
        if (tunnelKind is not null)
        {
            context.Events.Publish(new MasqueTunnelEvent(context.ExchangeId, tunnelKind, target, MasqueTunnelEvent.Refused, 0, 0, 0, 0));
        }

        var status = int.Parse(answer[0].Value, CultureInfo.InvariantCulture);
        await WriteResponseAsync(status, [.. answer.Skip(1).Select(MasqueHeaderOf)], null, cancellationToken);
    }

    private async Task AnswerFaultAsync(MasqueConnectFaults.Answer fault, string tunnelKind, string target, CancellationToken cancellationToken)
    {
        if (fault.IsAbandoned)
        {
            return;
        }

        context.Events.Publish(new MasqueTunnelEvent(context.ExchangeId, tunnelKind, target, MasqueTunnelEvent.Refused, 0, 0, 0, 0));
        if (fault.IsDrop)
        {
            connection.Abort();
            return;
        }

        await WriteResponseAsync(fault.Status, [], fault.Text, cancellationToken);
    }

    // An HTTP/3 answer's field as an HTTP/1.1 one. A 405's "allow: CONNECT" names the HTTP/3 method; an upgrade is a GET.
    private static KeyValuePair<string, string> MasqueHeaderOf(QpackFieldLine line) =>
        new(line.Name, line.Name == "allow" ? "GET" : line.Value);

    private async Task WriteResponseAsync(int status, KeyValuePair<string, string>[] fields, string? text, CancellationToken cancellationToken)
    {
        var body = string.IsNullOrEmpty(text) ? [] : Encoding.UTF8.GetBytes(text);
        var head = new StringBuilder($"HTTP/1.1 {status.ToString(CultureInfo.InvariantCulture)} {ReasonPhrases.GetValueOrDefault(status, "Error")}\r\n");
        foreach (var (name, value) in fields)
        {
            head.Append(name).Append(": ").Append(value).Append("\r\n");
        }

        if (body.Length > 0)
        {
            head.Append("content-type: text/plain; charset=utf-8\r\n");
        }

        head.Append("content-length: ").Append(body.Length.ToString(CultureInfo.InvariantCulture)).Append("\r\nconnection: close\r\n\r\n");
        await connection.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), cancellationToken);
        if (body.Length > 0)
        {
            await connection.WriteAsync(body, cancellationToken);
        }
    }

    private void Publish(string tunnelKind, string target, string state, long datagramsFromClient, long datagramsToClient, long bytesFromClient, long bytesToClient)
    {
        context.Log.Note($"MASQUE upgrade {tunnelKind} is {state}.");
        context.Events.Publish(new MasqueTunnelEvent(context.ExchangeId, tunnelKind, target, state, datagramsFromClient, datagramsToClient, bytesFromClient, bytesToClient));
    }
}
