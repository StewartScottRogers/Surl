using System.Globalization;
using Surl.Content;
using Surl.Http3;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.Qpack;
using Surl.WebSocket;

namespace Surl.Protocol.Ws;

/// <summary>
/// What the WebSocket server does with the extended <c>CONNECT</c> requests of one HTTP/3 connection (RFC 9220;
/// ADR-0227 decisions 1, 2 and 4): it answers each one with <c>:protocol</c> <c>websocket</c> as decision 2's table says -
/// the <c>:scheme</c>, the login, the path, the version, the subprotocol offer, then <c>200</c> - and runs the same
/// session body over the request stream's <c>DATA</c> frames as the HTTP/1.1 upgrade runs over its connection.
/// Composition registers it in <see cref="Http3ServerOptions.ExtendedConnectHandlers"/> (BL-2782), which makes the
/// connection's <c>SETTINGS</c> carry <c>SETTINGS_ENABLE_CONNECT_PROTOCOL</c>.
/// </summary>
/// <remarks>
/// Streams of the connection are independent: each runs on its own task of the connection, so two WebSockets are served
/// at once. An orderly end of the session ends the stream with <c>FIN</c>; an abortive one, a session given up on or a
/// fault rule's drop, is <c>H3_REQUEST_CANCELLED</c> (RFC 9220 section 3). A client's <c>FIN</c> ends the session, and its
/// reset ends it with no <c>CLOSE</c>. A fault rule's delay ends when the client resets or stops the stream; a login being
/// judged ends only with the exchange, so abandoning a stream never cuts a refusal delay short. Requests without <c>:protocol</c> never reach this handler.
/// </remarks>
public sealed class WebSocketHttp3ExtendedConnectHandler : IHttp3ExtendedConnectHandler
{
    /// <summary>RFC 9114 section 8.1's <c>H3_REQUEST_CANCELLED</c>, which <see cref="Http3ErrorCode"/> does not name.</summary>
    private const Http3ErrorCode RequestCancelled = (Http3ErrorCode)0x10c;

    // RFC 9220 section 3: the scheme of an HTTP/3 request is https.
    private const string ExpectedScheme = "https";

    private readonly ExchangeContext context;
    private readonly ContentStore contentStore;
    private readonly WebSocketHandshakePolicy policy;
    private readonly WebSocketLoginJudge loginJudge;

    /// <summary>Creates the handler of one HTTP/3 connection.</summary>
    /// <param name="context">The connection's exchange.</param>
    /// <param name="contentStore">Where request paths are looked up and read.</param>
    /// <param name="authenticationSession">The connection's authentication session, which judges every request.</param>
    /// <param name="echoesMessages">Whether a WebSocket that chooses no subprotocol echoes client messages (<c>--ws-echo</c>).</param>
    /// <param name="subprotocols">The subprotocols the server speaks.</param>
    /// <param name="requiresSubprotocol">Whether an offer naming none of them is refused.</param>
    public WebSocketHttp3ExtendedConnectHandler(
        ExchangeContext context,
        ContentStore contentStore,
        IHttpAuthenticationSession authenticationSession,
        bool echoesMessages,
        WebSocketSubprotocolSet subprotocols,
        bool requiresSubprotocol)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(contentStore);
        ArgumentNullException.ThrowIfNull(authenticationSession);
        ArgumentNullException.ThrowIfNull(subprotocols);

        this.context = context;
        this.contentStore = contentStore;
        policy = new WebSocketHandshakePolicy(context, contentStore, echoesMessages, subprotocols, requiresSubprotocol);
        loginJudge = new WebSocketLoginJudge(authenticationSession, context);
    }

    /// <inheritdoc/>
    public string Protocol => "websocket";

    /// <inheritdoc/>
    public ulong? BidirectionalStreamSignal => null;

    /// <inheritdoc/>
    public ulong? UnidirectionalStreamType => null;

    /// <inheritdoc/>
    public async Task ServeSessionAsync(Http3ExtendedConnectSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var stream = session.RequestStream;
        var head = session.Head;
        if (head.Scheme != ExpectedScheme)
        {
            context.Log.Note($"Extended CONNECT refused: :scheme {head.Scheme} is not {ExpectedScheme}, the scheme of HTTP/3 (RFC 9220 section 3).");
            await stream.ResetAsync(Http3ErrorCode.MessageError, ":scheme is not https", cancellationToken);

            return;
        }

        var verdict = await loginJudge.JudgeAsync("GET", head.Target, head.Fields);
        if (await AnswerUnlessLetInAsync(stream, verdict, cancellationToken))
        {
            return;
        }

        var offer = WebSocketSubprotocolOffer.Read(WebSocketHandshakePolicy.AsHttp1Head(head.Target, head.Fields));
        var chosen = policy.Subprotocols.Choose(offer.Names);
        var path = WebSocketHandshakePolicy.PathOf(head.Target);
        var (entry, refusal) = chosen is null && !policy.EchoesMessages ? policy.LookUpPath(path) : (null, null);
        refusal ??= WebSocketHandshakePolicy.FindVersionRefusal(head.Fields) ?? policy.FindSubprotocolRefusal(offer);
        if (refusal is not null)
        {
            await RefuseAsync(stream, refusal, verdict, cancellationToken);

            return;
        }

        await OpenAsync(new Opening(stream, path, verdict, offer, chosen, entry), cancellationToken);
    }

    /// <inheritdoc/>
    public Task ServeStreamWithoutSessionAsync(Http3SessionStream stream, CancellationToken cancellationToken) => Task.CompletedTask;

    // True when the request was answered, because the login did not let it in.
    private async Task<bool> AnswerUnlessLetInAsync(Http3RequestStream stream, HttpAuthenticationVerdict verdict, CancellationToken cancellationToken)
    {
        switch (verdict.Outcome)
        {
            case HttpAuthenticationOutcome.Proceed:
                return false;
            case HttpAuthenticationOutcome.Challenge:
                await RefuseAsync(stream, WebSocketUpgradeRefusal.WithoutFields(HttpStatus.Unauthorized, "a login is needed"), verdict, cancellationToken);
                break;
            default:
                await RefuseAsync(stream, WebSocketUpgradeRefusal.WithoutFields(HttpStatus.Forbidden, "the authentication policy forbade the request"), verdict, cancellationToken);
                break;
        }

        return true;
    }

    // The fault plan, then 200 and the session; a drop is an abortive end, a chosen close the 200 and a CLOSE.
    // A delay's hold ends when the client abandons the stream; the login before it ends only with the exchange.
    private async Task OpenAsync(Opening opening, CancellationToken cancellationToken)
    {
        var stream = opening.Stream;
        var account = opening.Verdict.AccountName;
        using var cutOff = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, cancellationToken);
        FaultRule? rule;
        try
        {
            rule = await stream.UntilClientAbandonsAsync(
                token => HttpCommandFaults.FindAndApplyAsync(context with { CancellationToken = token }, "GET", opening.Path, account).AsTask(),
                cutOff.Token);
        }
        catch (OperationCanceledException) when (!cutOff.IsCancellationRequested)
        {
            context.Log.Note("The client abandoned the stream during a fault rule's hold.");

            return;
        }

        if (rule is { Kind: FaultKind.Drop })
        {
            await stream.ResetAsync(RequestCancelled, "a fault rule dropped the exchange", cancellationToken);

            return;
        }

        if (policy.ChosenCloseOf(rule, opening.Path) is { } chosenClose)
        {
            await AcceptAndCloseAsync(opening, chosenClose, cancellationToken);

            return;
        }

        context.Log.Note(opening.Entry is null
            ? $"WebSocket extended CONNECT accepted for {opening.Path}, {WebSocketHandshakePolicy.DescribeNonFile(opening.Chosen)}"
            : $"WebSocket extended CONNECT accepted for {opening.Path}");
        policy.PublishOpened("3", opening.Path, account, opening.Offer, opening.Chosen);
        await stream.WriteHeadersAsync(AcceptanceFields(opening), endStream: false, cancellationToken);
        await RunSessionAsync(opening, cancellationToken);
    }

    private async Task RunSessionAsync(Opening opening, CancellationToken cancellationToken)
    {
        var stream = opening.Stream;
        var transport = new Http3StreamWebSocketTransport(stream);
        using var exchange = new WebSocketExchange(transport, context, contentStore);
        try
        {
            await exchange.RunAsync(opening.Entry, opening.Chosen?.StartSession(policy.SessionContextOf(opening.Verdict.AccountName, exchange)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            context.Log.Note("The stream or the connection ended before the session did.");
        }

        // An end with no FIN, unless the client's own reset already ended the stream, is abortive (RFC 9220 section 3).
        if (!transport.HasEndedServerHalf && !stream.HasRequestBodyEndedEarly && !cancellationToken.IsCancellationRequested)
        {
            await stream.ResetAsync(RequestCancelled, "the session was given up on", cancellationToken);
        }
    }

    // The 200, then the chosen CLOSE and FIN; the content store is never touched. No subprotocol is chosen for it.
    private async Task AcceptAndCloseAsync(Opening opening, WebSocketChosenClose chosenClose, CancellationToken cancellationToken)
    {
        var stream = opening.Stream;
        policy.PublishNegotiated(opening.Verdict.AccountName, opening.Offer, null);
        HttpCommandFaults.PublishApplied(context, chosenClose.Rule, "GET", chosenClose.Path, $"200 then CLOSE {chosenClose.Code}");
        await stream.WriteHeadersAsync(AcceptanceFields(opening with { Chosen = null }), endStream: false, cancellationToken);
        await stream.WriteDataAsync(WebSocketFrameEncoder.EncodeClose(chosenClose.Code, chosenClose.Reason), endStream: true, cancellationToken);
    }

    // RFC 9220 section 3: 200, never 101; no sec-websocket-accept, connection or upgrade; the one subprotocol chosen (ADR-0225).
    private List<QpackFieldLine> AcceptanceFields(Opening opening)
    {
        var fields = new List<QpackFieldLine> { new(":status", "200"), new("date", policy.FormatHttpDate()), new("server", HttpResponseHead.ServerName) };
        if (opening.Chosen is { } chosen)
        {
            fields.Add(new QpackFieldLine("sec-websocket-protocol", chosen.Name));
        }

        fields.AddRange(opening.Verdict.WwwAuthenticateValues.Select(value => new QpackFieldLine("www-authenticate", value)));

        return fields;
    }

    // Every refusal is a status with content-length: 0 and FIN, never a body (ADR-0227 decision 2).
    private async Task RefuseAsync(Http3RequestStream stream, WebSocketUpgradeRefusal refusal, HttpAuthenticationVerdict verdict, CancellationToken cancellationToken)
    {
        context.Log.Note($"WebSocket request refused: {refusal.Status.Code} {refusal.Status.ReasonPhrase}: {refusal.FailedCheck}.");
        var fields = new List<QpackFieldLine>
        {
            new(":status", refusal.Status.Code.ToString(CultureInfo.InvariantCulture)),
            new("date", policy.FormatHttpDate()),
            new("server", HttpResponseHead.ServerName),
        };
        fields.AddRange(refusal.Fields.Select(field => new QpackFieldLine(field.Key.ToLowerInvariant(), field.Value)));
        fields.Add(new QpackFieldLine("content-length", "0"));
        fields.AddRange(verdict.WwwAuthenticateValues.Select(value => new QpackFieldLine("www-authenticate", value)));
        await stream.WriteHeadersAsync(fields, endStream: true, cancellationToken);
    }

    // An extended CONNECT that passed every check: its stream, path, login, what the client offered, the subprotocol chosen and the entry served.
    private sealed record Opening(
        Http3RequestStream Stream, string Path, HttpAuthenticationVerdict Verdict, WebSocketSubprotocolOffer Offer, IWebSocketSubprotocol? Chosen, WebSocketServedEntry? Entry);
}
