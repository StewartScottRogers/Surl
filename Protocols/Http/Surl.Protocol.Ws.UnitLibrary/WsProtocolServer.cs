using Surl.Content;
using Surl.Http2;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.Protocol.Ws;

/// <summary>
/// The WebSocket server: answers the HTTP/1.1 upgrade request upstream curl sends for a
/// <c>ws://</c> URL (RFC 6455 section 4) as ADR-0071 decides.
/// </summary>
/// <remarks>
/// <para>
/// The request head is read with <see cref="HttpConnectionReader"/> within
/// <see cref="ExchangeLimits.MaxRequestHeadBytes"/> and <see cref="ExchangeLimits.HeadTimeout"/>
/// (ADR-0070). A head that cannot be read is answered as the HTTP server answers it:
/// <c>431</c>, <c>408</c>, <c>505</c> or <c>400</c>, or nothing when the client closed or sent
/// no byte before the head timeout. A head that was read is checked in ADR-0071 decision 1's
/// order, the first failure answering: exactly one <c>Host</c> (<c>400</c>); the login through
/// the connection's <see cref="IHttpAuthenticationSession"/> (<c>401</c> with one
/// <c>WWW-Authenticate</c> field per value the session gives, or <c>403</c>); the method
/// <c>GET</c> (<c>405</c>, <c>Allow: GET</c>); <c>HTTP/1.1</c> (<c>400</c>); <c>Upgrade</c>
/// listing <c>websocket</c> (<c>426</c>, <c>Upgrade: websocket</c>,
/// <c>Sec-WebSocket-Version: 13</c>); <c>Connection</c> listing <c>Upgrade</c> (<c>400</c>); no
/// body announced (<c>400</c>); one <c>Sec-WebSocket-Key</c> of 16 base64 bytes (<c>400</c>);
/// <c>Sec-WebSocket-Version: 13</c> (<c>426</c>, <c>Sec-WebSocket-Version: 13</c>); and a path
/// that names a file, or a directory when listings are on, in the content store (<c>404</c>).
/// </para>
/// <para>
/// Every refusal carries <c>Date</c>, <c>Server: surl</c>, its own fields,
/// <c>Content-Length: 0</c>, any challenges and <c>Connection: close</c>, gets one second to be
/// written, and is followed by a half-close and a lingering read. A <c>401</c> keeps the
/// connection, without <c>Connection: close</c>, and its next request is read as a new upgrade
/// request - unless the request was HTTP/1.0, said <c>Connection: close</c> or announced a body.
/// </para>
/// <para>
/// An upgrade that passes every check is answered <c>101 Switching Protocols</c> with
/// <c>Date</c>, <c>Server: surl</c>, <c>Upgrade: websocket</c>, <c>Connection: Upgrade</c> and
/// <c>Sec-WebSocket-Accept</c>, and <c>Sec-WebSocket-Protocol</c> naming the one subprotocol chosen when the
/// client offered one the server speaks (ADR-0225 decision 2); no extension is ever selected. Every refusal and
/// every <c>101</c> is noted in the exchange log (decision 9).
/// </para>
/// <para>
/// After the <c>101</c> the server sends the file at the path as one binary message, or a
/// directory's listing as one text message, in frames of at most 65536 payload bytes, then an
/// empty <c>CLOSE</c>; or, when it echoes (<c>--ws-echo</c>), sends every client message back
/// whole. Throughout, it answers a <c>PING</c> with a <c>PONG</c>, a client <c>CLOSE</c> with a
/// <c>CLOSE</c> echoing its code, and an invalid client frame or message with a <c>CLOSE</c>
/// carrying <c>1002</c>, <c>1007</c> or <c>1009</c> (past <see cref="ExchangeLimits.MaxMessageBytes"/>).
/// An exchange cancelled for its idle timeout or maximum duration is answered <c>CLOSE</c>
/// <c>1001</c>. After its <c>CLOSE</c> the server half-closes and reads what the client still
/// sends for at most one second (ADR-0071 decisions 4 to 7). When any data frame still being
/// written, a <c>CLOSE</c> <c>1009</c> behind it and the completion of writes do not finish within
/// one second of the server reading the violation - or before the idle timeout or maximum duration,
/// if that comes first - they are given up on: nothing more is written, no linger follows and the
/// connection is not aborted (ADR-0006 section 5). No frame is read while a <c>PONG</c> or an echo
/// is written, nor behind a <c>PING</c> that arrives during a data frame until that frame is
/// written, so that second does not start before then.
/// </para>
/// </remarks>
public sealed class WsProtocolServer : IConnectionProtocolServer, IExchangeBytesRedactingServer
{
    private readonly ContentStore contentStore;

    private readonly IAuthenticationPolicy authenticationPolicy;

    private readonly bool echoesMessages;

    private readonly WebSocketSubprotocolSet subprotocols;

    private readonly bool requiresSubprotocol;

    private const string Http2OverTlsApplicationProtocol = "h2";

    private static readonly TimeSpan MaxTimerDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1.0);

    private readonly bool servesHttp2;

    /// <summary>
    /// Creates a WebSocket server that upgrades requests for paths in
    /// <paramref name="contentStore"/> that <paramref name="authenticationPolicy"/> lets in
    /// (ADR-0071, decisions 1 and 3).
    /// </summary>
    /// <param name="contentStore">The content store every request path is looked up in.</param>
    /// <param name="authenticationPolicy">
    /// Judges every upgrade request: upgraded, challenged with <c>401</c>, or refused with <c>403</c>.
    /// </param>
    public WsProtocolServer(ContentStore contentStore, IAuthenticationPolicy authenticationPolicy)
        : this(contentStore, authenticationPolicy, echoesMessages: false)
    {
    }

    /// <summary>
    /// Creates a WebSocket server that, when <paramref name="echoesMessages"/> is set
    /// (<c>--ws-echo</c>), upgrades any path <paramref name="authenticationPolicy"/> lets in and
    /// echoes every client message instead of sending the path (ADR-0071 decision 4).
    /// </summary>
    /// <param name="contentStore">The content store every request path is looked up in when the server does not echo.</param>
    /// <param name="authenticationPolicy">
    /// Judges every upgrade request: upgraded, challenged with <c>401</c>, or refused with <c>403</c>.
    /// </param>
    /// <param name="echoesMessages">Whether every upgrade echoes client messages instead of sending its path.</param>
    public WsProtocolServer(ContentStore contentStore, IAuthenticationPolicy authenticationPolicy, bool echoesMessages)
        : this(contentStore, authenticationPolicy, echoesMessages, new WebSocketSubprotocolSet([]), requiresSubprotocol: false)
    {
    }

    /// <summary>
    /// Creates a WebSocket server that also speaks <paramref name="subprotocols"/> (ADR-0225
    /// decision 2): an upgrade whose <c>Sec-WebSocket-Protocol</c> offer lists one of them gets the
    /// first the client lists, named in the <c>101</c>, and that subprotocol's session answers every
    /// client message instead of the file or the echo. An offer that lists none gets the <c>101</c>
    /// with no <c>Sec-WebSocket-Protocol</c> field, as a server with none does. A field that is
    /// not a list of tokens is refused <c>400</c>.
    /// </summary>
    /// <param name="contentStore">The content store every request path is looked up in when the server does not echo.</param>
    /// <param name="authenticationPolicy">Judges every upgrade request.</param>
    /// <param name="echoesMessages">Whether an upgrade that chooses no subprotocol echoes client messages instead of sending its path.</param>
    /// <param name="subprotocols">The subprotocols served; empty for none.</param>
    /// <param name="requiresSubprotocol">Whether an upgrade whose offer names none served is refused <c>400</c> (<c>--ws-subprotocol-required</c>).</param>
    public WsProtocolServer(ContentStore contentStore, IAuthenticationPolicy authenticationPolicy, bool echoesMessages, WebSocketSubprotocolSet subprotocols, bool requiresSubprotocol)
        : this(contentStore, authenticationPolicy, echoesMessages, subprotocols, requiresSubprotocol, servesHttp2: false)
    {
    }

    /// <summary>
    /// Creates a WebSocket server that, when <paramref name="servesHttp2"/> is set, also serves a connection that is HTTP/2:
    /// one whose first bytes are the client preface (prior knowledge, on <c>ws</c>), or, over TLS, whose agreed ALPN
    /// protocol is <c>h2</c> (<c>wss</c>). Its <c>SETTINGS</c> then carry <c>SETTINGS_ENABLE_CONNECT_PROTOCOL</c> and a
    /// WebSocket opens by extended <c>CONNECT</c> with <c>:protocol</c> <c>websocket</c> (RFC 8441; ADR-0227). Without it
    /// the server is byte for byte what it was: no preface is looked for. <c>Upgrade: h2c</c> is never served.
    /// </summary>
    /// <param name="contentStore">The content store every request path is looked up in when the server does not echo.</param>
    /// <param name="authenticationPolicy">Judges every upgrade request.</param>
    /// <param name="echoesMessages">Whether an upgrade that chooses no subprotocol echoes client messages instead of sending its path.</param>
    /// <param name="subprotocols">The subprotocols served; empty for none.</param>
    /// <param name="requiresSubprotocol">Whether an upgrade whose offer names none served is refused <c>400</c>.</param>
    /// <param name="servesHttp2">Whether an HTTP/2 connection is served (<c>--ws-extended-connect h2</c>).</param>
    public WsProtocolServer(ContentStore contentStore, IAuthenticationPolicy authenticationPolicy, bool echoesMessages, WebSocketSubprotocolSet subprotocols, bool requiresSubprotocol, bool servesHttp2)
    {
        ArgumentNullException.ThrowIfNull(contentStore);
        ArgumentNullException.ThrowIfNull(authenticationPolicy);
        ArgumentNullException.ThrowIfNull(subprotocols);

        this.contentStore = contentStore;
        this.authenticationPolicy = authenticationPolicy;
        this.echoesMessages = echoesMessages;
        this.subprotocols = subprotocols;
        this.requiresSubprotocol = requiresSubprotocol;
        this.servesHttp2 = servesHttp2;
    }

    /// <summary>
    /// The one scheme answered: <c>ws</c>. <c>wss</c> is this same server on connections the
    /// serving engine has already secured with TLS (ADR-0071 decision 8).
    /// </summary>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["ws"]);

    /// <summary>
    /// Creates the redactor that writes the credentials of every upgrade request's <c>Authorization</c>
    /// field as <c>****</c> in the exchange log (ADR-0182, amendment 27). It stops when the server
    /// sends <c>101</c>: the frames received after that are logged unchanged.
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor used by that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) =>
        servesHttp2 ? new WebSocketConnectionBytesRedactor() : new WebSocketUpgradeHeadBytesRedactor();

    /// <summary>
    /// Answers every upgrade request on <paramref name="connection"/> until the client closes
    /// it or an answer closes it.
    /// </summary>
    /// <param name="connection">The accepted connection.</param>
    /// <param name="context">What the server is told about this exchange.</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        if (servesHttp2 && connection.TlsSession is not { ApplicationProtocol: not Http2OverTlsApplicationProtocol })
        {
            var preface = new Http2ConnectionPreface();
            if (!await ReadPrefaceWithinFirstHeadTimeLeftAsync(preface, connection, context))
            {
                return;
            }

            if (preface.IsComplete)
            {
                await ServeHttp2Async(connection, context, preface.BytesReadAfterPreface);

                return;
            }

            connection = new PrefacedConnection(connection, preface.BytesRead);
        }

        await ServeHttp1Async(connection, context);
    }

    private async Task ServeHttp1Async(IConnection connection, ExchangeContext context)
    {
        var reader = new HttpConnectionReader(connection, context.Limits.MaxRequestHeadBytes);
        var authenticationSession = authenticationPolicy.StartHttpConnection(connection.TlsSession, LoginExchange.Of(context));
        var responder = new WebSocketUpgradeResponder(connection, reader, context, contentStore, authenticationSession, echoesMessages, subprotocols, requiresSubprotocol);
        var isFirstHead = true;
        var keepsConnectionOpen = true;

        while (keepsConnectionOpen)
        {
            var result = await reader.ReadNextRequestHeadAsync(context, isFirstHead);
            isFirstHead = false;
            keepsConnectionOpen = result.Head is { } head
                ? await responder.AnswerUpgradeRequestAsync(head)
                : await responder.AnswerHeadNotReadAsync(result.Outcome);
        }
    }

    // RFC 8441: the connection's SETTINGS carry SETTINGS_ENABLE_CONNECT_PROTOCOL because it is given the one handler.
    private async Task ServeHttp2Async(IConnection connection, ExchangeContext context, ReadOnlyMemory<byte> bytesReadAfterPreface)
    {
        var authenticationSession = authenticationPolicy.StartHttpConnection(connection.TlsSession, LoginExchange.Of(context));
        var policy = new WebSocketHandshakePolicy(context, contentStore, echoesMessages, subprotocols, requiresSubprotocol);
        var handler = new WebSocketHttp2Connection(context, contentStore, authenticationSession, policy);
        await new Http2ConnectionServer(handler, context, new PrefacedConnection(connection, bytesReadAfterPreface), [handler]).ServeAsync();
    }

    // The preface has what is left of the first head clock (ADR-0006, amendment 6), as the HTTP/1.1 head read after a
    // mismatch does, so the two share that one clock. False when it ran out: the connection closes with no bytes
    // (ADR-0081, decision 5), as one that sent no byte of its head does.
    private static async Task<bool> ReadPrefaceWithinFirstHeadTimeLeftAsync(Http2ConnectionPreface preface, IConnection connection, ExchangeContext context)
    {
        var headTime = context.GetFirstHeadTimeLeft();
        using var headTimeout = new CancellationTokenSource(headTime > MaxTimerDelay ? Timeout.InfiniteTimeSpan : headTime, context.TimeProvider);
        using var headTimeoutOrExchange = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, headTimeout.Token);
        try
        {
            await preface.ReadAsync(connection, headTimeoutOrExchange.Token);

            return true;
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            context.Log.Note(preface.BytesRead.IsEmpty
                ? $"No request head was read: {HttpRequestHeadReadOutcome.HeadTimedOutBeforeAnyByte}; closed with no bytes."
                : $"The {preface.BytesRead.Length} bytes read are the start of the HTTP/2 connection preface, which was not complete within the head timeout; closed with no bytes.");

            return false;
        }
    }
}
