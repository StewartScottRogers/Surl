using System.Globalization;
using Surl.Content;
using Surl.Hpack;
using Surl.Http2;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.Protocol.Ws;

/// <summary>
/// What the WebSocket server does with one HTTP/2 connection (ADR-0227 decisions 1, 2 and 4; RFC 8441): it answers each
/// extended <c>CONNECT</c> with <c>:protocol</c> <c>websocket</c> as decision 2's table says - the login, the path, the
/// version, the subprotocol offer, then <c>200</c> - and runs the same session body over the stream that the HTTP/1.1
/// upgrade runs over its connection; any other request is answered as a request with no <c>Upgrade</c> is (ADR-0071).
/// </summary>
/// <remarks>
/// Streams of the connection are independent: each runs on its own task of <see cref="Http2ConnectionServer"/>, so two
/// WebSockets are served at once. An orderly end of the session ends the stream with <c>END_STREAM</c>; an abortive
/// one, a session given up on or a fault rule's drop, is <c>RST_STREAM</c> <c>CANCEL</c>. A client's <c>END_STREAM</c>
/// ends the session, and its <c>RST_STREAM</c> ends it with no <c>CLOSE</c>.
/// </remarks>
internal sealed class WebSocketHttp2Connection : IHttp2StreamHandler, IHttp2ExtendedConnectHandler
{
    private static readonly WebSocketUpgradeRefusal NotUpgradeRequest = new(
        WebSocketHttpStatuses.UpgradeRequired, "the request is not an extended CONNECT", [new("Sec-WebSocket-Version", WebSocketUpgradeChecks.SupportedVersion)]);

    private static readonly WebSocketUpgradeRefusal NotGet = new(
        HttpStatus.MethodNotAllowed, "the method is not GET or an extended CONNECT", [new("Allow", "GET")]);

    private static readonly WebSocketUpgradeRefusal NotVersion13 = new(
        WebSocketHttpStatuses.UpgradeRequired, "sec-websocket-version is not exactly one 13", [new("Sec-WebSocket-Version", WebSocketUpgradeChecks.SupportedVersion)]);

    private readonly ExchangeContext context;
    private readonly ContentStore contentStore;
    private readonly WebSocketHandshakePolicy policy;
    private readonly WebSocketLoginJudge loginJudge;

    // RFC 8441 section 5: the :scheme of the CONNECT is the one of the connection's own listener.
    private readonly string expectedScheme;

    /// <summary>Creates the handler of one connection.</summary>
    /// <param name="context">The connection's exchange.</param>
    /// <param name="contentStore">Where request paths are looked up and read.</param>
    /// <param name="authenticationSession">The connection's authentication session, which judges every request.</param>
    /// <param name="policy">What the HTTP/1.1 upgrade decides the same way.</param>
    public WebSocketHttp2Connection(ExchangeContext context, ContentStore contentStore, IHttpAuthenticationSession authenticationSession, WebSocketHandshakePolicy policy)
    {
        this.context = context;
        this.contentStore = contentStore;
        this.policy = policy;
        loginJudge = new WebSocketLoginJudge(authenticationSession, context);
        expectedScheme = string.Equals(context.Scheme, "wss", StringComparison.OrdinalIgnoreCase) ? "https" : "http";
    }

    /// <inheritdoc/>
    public string Protocol => "websocket";

    /// <inheritdoc/>
    public async Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken)
    {
        var verdict = await JudgeLoginAsync(stream.Head);
        if (await AnswerUnlessLetInAsync(stream, verdict))
        {
            return;
        }

        await RefuseAsync(stream, stream.Head.Method == "GET" ? NotUpgradeRequest : NotGet, verdict);
    }

    /// <inheritdoc/>
    public async Task ServeSessionAsync(Http2ExtendedConnectSession session, CancellationToken cancellationToken)
    {
        var stream = session.RequestStream;
        var head = session.Head;
        if (head.Scheme != expectedScheme)
        {
            context.Log.Note($"Extended CONNECT refused: :scheme {head.Scheme} is not {expectedScheme}, the scheme of this listener (RFC 8441 section 5).");
            await stream.ResetAsync(Http2ErrorCode.ProtocolError, ":scheme does not match the listener");

            return;
        }

        var verdict = await JudgeLoginAsync(head);
        if (await AnswerUnlessLetInAsync(stream, verdict))
        {
            return;
        }

        var offer = WebSocketSubprotocolOffer.Read(AsHttp1Head(head));
        var chosen = policy.Subprotocols.Choose(offer.Names);
        var path = RequestPath(head.Target);
        var (entry, refusal) = chosen is null && !policy.EchoesMessages ? policy.LookUpPath(path) : (null, null);
        refusal ??= FindFieldRefusal(head) ?? policy.FindSubprotocolRefusal(offer);
        if (refusal is not null)
        {
            await RefuseAsync(stream, refusal, verdict);

            return;
        }

        await OpenAsync(new Opening(stream, path, verdict, offer, chosen, entry), cancellationToken);
    }

    // True when the request was answered, because the login did not let it in.
    private async Task<bool> AnswerUnlessLetInAsync(Http2RequestStream stream, HttpAuthenticationVerdict verdict)
    {
        switch (verdict.Outcome)
        {
            case HttpAuthenticationOutcome.Proceed:
                return false;
            case HttpAuthenticationOutcome.Challenge:
                await RefuseAsync(stream, WebSocketUpgradeRefusal.WithoutFields(HttpStatus.Unauthorized, "a login is needed"), verdict);
                break;
            default:
                await RefuseAsync(stream, WebSocketUpgradeRefusal.WithoutFields(HttpStatus.Forbidden, "the authentication policy forbade the request"), verdict);
                break;
        }

        return true;
    }

    private Task<HttpAuthenticationVerdict> JudgeLoginAsync(Http2RequestHead head) =>
        loginJudge.JudgeAsync("GET", head.Target, head.Fields);

    // Check 6 of ADR-0227 decision 2: exactly one sec-websocket-version field, 13.
    private static WebSocketUpgradeRefusal? FindFieldRefusal(Http2RequestHead head)
    {
        var versions = head.Fields.Where(field => field.Key == "sec-websocket-version").ToList();

        return versions.Count == 1 && versions[0].Value == WebSocketUpgradeChecks.SupportedVersion ? null : NotVersion13;
    }

    // The fault plan, then 200 and the session; a drop is an abortive end, a chosen close the 200 and a CLOSE.
    private async Task OpenAsync(Opening opening, CancellationToken cancellationToken)
    {
        var stream = opening.Stream;
        var account = opening.Verdict.AccountName;
        var rule = await HttpCommandFaults.FindAndApplyAsync(context, "GET", opening.Path, account);
        if (rule is { Kind: FaultKind.Drop })
        {
            await stream.ResetAsync(Http2ErrorCode.Cancel, "a fault rule dropped the exchange");

            return;
        }

        if (policy.ChosenCloseOf(rule, opening.Path) is { } chosenClose)
        {
            await AcceptAndCloseAsync(opening, chosenClose);

            return;
        }

        context.Log.Note(opening.Entry is null
            ? $"WebSocket extended CONNECT accepted for {opening.Path}, {WebSocketHandshakePolicy.DescribeNonFile(opening.Chosen)}"
            : $"WebSocket extended CONNECT accepted for {opening.Path}");
        policy.PublishOpened("2", opening.Path, account, opening.Offer, opening.Chosen);
        await stream.WriteHeadersAsync(AcceptanceFields(opening), endStream: false);
        await RunSessionAsync(opening, cancellationToken);
    }

    private async Task RunSessionAsync(Opening opening, CancellationToken cancellationToken)
    {
        var stream = opening.Stream;
        var transport = new Http2StreamWebSocketTransport(stream);
        using var exchange = new WebSocketExchange(transport, context, contentStore);
        try
        {
            await exchange.RunAsync(opening.Entry, opening.Chosen?.StartSession(policy.SessionContextOf(opening.Verdict.AccountName, exchange)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            context.Log.Note("The stream or the connection ended before the session did.");
        }

        // An end with no END_STREAM, unless the client's own reset already ended the stream, is abortive (RFC 8441 section 5).
        if (!transport.HasEndedServerHalf && !stream.HasRequestBodyEndedEarly && !cancellationToken.IsCancellationRequested)
        {
            await stream.ResetAsync(Http2ErrorCode.Cancel, "the session was given up on");
        }
    }

    // The 200, then the chosen CLOSE and END_STREAM; the content store is never touched. No subprotocol is chosen for it.
    private async Task AcceptAndCloseAsync(Opening opening, WebSocketChosenClose chosenClose)
    {
        var stream = opening.Stream;
        policy.PublishNegotiated(opening.Verdict.AccountName, opening.Offer, null);
        HttpCommandFaults.PublishApplied(context, chosenClose.Rule, "GET", chosenClose.Path, $"200 then CLOSE {chosenClose.Code}");
        await stream.WriteHeadersAsync(AcceptanceFields(opening with { Chosen = null }), endStream: false);
        await stream.WriteDataAsync(WebSocketFrameEncoder.EncodeClose(chosenClose.Code, chosenClose.Reason), endStream: true);
    }

    // RFC 8441 section 5: 200, never 101; no sec-websocket-accept, connection or upgrade; the one subprotocol chosen (ADR-0225).
    private List<HpackHeaderField> AcceptanceFields(Opening opening)
    {
        var fields = new List<HpackHeaderField> { new(":status", "200"), new("date", FormatHttpDate()), new("server", HttpResponseHead.ServerName) };
        if (opening.Chosen is { } chosen)
        {
            fields.Add(new HpackHeaderField("sec-websocket-protocol", chosen.Name));
        }

        fields.AddRange(opening.Verdict.WwwAuthenticateValues.Select(value => new HpackHeaderField("www-authenticate", value)));

        return fields;
    }

    // Every refusal is a status with content-length: 0 and END_STREAM, never a body (ADR-0227 decision 2).
    private async Task RefuseAsync(Http2RequestStream stream, WebSocketUpgradeRefusal refusal, HttpAuthenticationVerdict verdict)
    {
        context.Log.Note($"WebSocket request refused: {refusal.Status.Code} {refusal.Status.ReasonPhrase}: {refusal.FailedCheck}.");
        var fields = new List<HpackHeaderField>
        {
            new(":status", refusal.Status.Code.ToString(CultureInfo.InvariantCulture)),
            new("date", FormatHttpDate()),
            new("server", HttpResponseHead.ServerName),
        };
        fields.AddRange(refusal.Fields.Select(field => new HpackHeaderField(field.Key.ToLowerInvariant(), field.Value)));
        fields.Add(new HpackHeaderField("content-length", "0"));
        fields.AddRange(verdict.WwwAuthenticateValues.Select(value => new HpackHeaderField("www-authenticate", value)));
        await stream.WriteHeadersAsync(fields, endStream: true);
    }

    // The offer is read from the same fields the HTTP/1.1 upgrade reads it from.
    private static HttpRequestHead AsHttp1Head(Http2RequestHead head) =>
        new("GET", head.Target, new Version(1, 1), head.Fields.Select(field => new HttpRequestField(field.Key, field.Value)));

    // The path of the :path, without its query.
    private static string RequestPath(string target)
    {
        var query = target.IndexOf('?', StringComparison.Ordinal);

        return query < 0 ? target : target[..query];
    }

    // IMF-fixdate (RFC 9110, section 5.6.7): "r" is exactly that format, in UTC.
    private string FormatHttpDate() => context.TimeProvider.GetUtcNow().ToUniversalTime().ToString("r", CultureInfo.InvariantCulture);

    // An extended CONNECT that passed every check: its stream, path, login, what the client offered, the subprotocol chosen and the entry served.
    private sealed record Opening(
        Http2RequestStream Stream, string Path, HttpAuthenticationVerdict Verdict, WebSocketSubprotocolOffer Offer, IWebSocketSubprotocol? Chosen, WebSocketServedEntry? Entry);
}
