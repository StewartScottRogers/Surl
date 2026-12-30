using System.Globalization;
using System.Net;
using Surl.Content;
using Surl.Cookies;
using Surl.Hpack;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Otlp;
using Surl.Protocol.Abstractions;
using Surl.WebDav;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Protocol.Http;

/// <summary>
/// The HTTP server: answers <c>GET</c> and <c>HEAD</c> for files in the content store over
/// HTTP/1.0 and HTTP/1.1, one request after another on a persistent connection (RFC 9110,
/// RFC 9112), within the exchange's hardening limits (ADR-0006). ADR-0008 and ADR-0019
/// record the answers below.
/// </summary>
/// <remarks>
/// <para>
/// Every response names the server <c>Server: surl</c>, with no version. A 4xx or 5xx the server
/// originates over HTTP/1.x, or its request answerer decides on any version, has ADR-0186's text
/// body (<see cref="HttpErrorText"/>): the status code, the reason phrase and a line feed, none
/// after a <c>HEAD</c>'s head; a fault rule's chosen error may name its own reason phrase and
/// <c>body=</c> text. The text repeats nothing of the request, so no path, exception text or host
/// detail reaches a client (ADR-0006, section 3). The HTTP/2 connection refusal below has no body.
/// </para>
/// <para>
/// A file is answered <c>200 OK</c> with <c>Date</c>, <c>Server</c>, <c>ETag</c>, <c>Last-Modified</c>,
/// <c>Content-Type</c> (the media type <see cref="ContentMediaTypes.Of"/> names from the
/// file's extension, else <c>application/octet-stream</c>, ADR-0142) and <c>Content-Length</c>, then the file's bytes for
/// <c>GET</c> and none for <c>HEAD</c>. The status line always names HTTP/1.1.
/// </para>
/// <para>
/// <c>404 Not Found</c> answers a path the content store refuses
/// (such as <c>/%2e%2e/x</c>), a path where nothing exists, and, unless the content store
/// lists directories (<c>--list-directories</c>), a directory, since a refused listing is
/// answered as absent (ADR-0006 section 2). A 404 leaves the connection as the request's
/// version and <c>Connection</c> field decide. With the option, a directory named with its
/// trailing slash is answered <c>200</c> with an HTML index and one named without it
/// <c>301</c> to the name with the slash (ADR-0006, amendment 10).
/// </para>
/// <para>
/// A method RFC 9110 defines that is not served (<c>POST</c>, <c>PUT</c>,
/// <c>DELETE</c>, <c>CONNECT</c>, <c>OPTIONS</c>, <c>TRACE</c>, and <c>PATCH</c> from
/// RFC 5789) is answered <c>405 Method Not Allowed</c> with <c>Allow: GET, HEAD</c> - under
/// <c>--allow-uploads</c> a <c>PUT</c> is served (ADR-0133) and <c>Allow</c> names it too; any
/// other method <c>501 Not Implemented</c>. A malformed head, and an HTTP/1.1 request
/// without exactly one <c>Host</c> field, is answered <c>400 Bad Request</c>; a head past
/// <see cref="ExchangeLimits.MaxRequestHeadBytes"/> <c>431 Request Header Fields Too
/// Large</c>, without reading more of it; a major version other than 1 <c>505 HTTP Version
/// Not Supported</c>. Each of these refusals says <c>Connection: close</c>, carries the
/// text body above, gets one second to be written, and is followed by a half-close; a refusal
/// that misses the second is given up and the connection closed without it, never reset.
/// </para>
/// <para>
/// The head timeout (<see cref="ExchangeLimits.HeadTimeout"/>, on the exchange's
/// <see cref="ExchangeContext.TimeProvider"/>) bounds every HTTP/1.x head. The first has what
/// <see cref="ExchangeContext.GetFirstHeadTimeLeft"/> gives (ADR-0006, amendment 6): the head
/// timeout less the time elapsed since
/// <see cref="ExchangeContext.FirstHeadClockStartTimestamp"/>, or, with no start, the whole head
/// timeout from where the read starts. Each later head has the whole head timeout from its first
/// byte; the wait for that first byte on a kept-alive connection is left to the engine's idle
/// timeout. When the time runs out part way through a head the answer is
/// <c>408 Request Timeout</c> as a refusal; when no byte of the head has arrived, the connection
/// closes with no bytes. Bytes still being matched against the HTTP/2 connection preface, below,
/// close with no bytes too.
/// </para>
/// <para>
/// Authentication (ADR-0032, sections 4 and 6): each connection gets one
/// <see cref="IHttpAuthenticationSession"/> from the <see cref="IAuthenticationPolicy"/>,
/// started with the connection's <see cref="IConnection.TlsSession"/> before its first
/// request, so a connection-bound handshake (NTLM, Negotiate) lives and dies with it. Every
/// request whose head passes the <c>Host</c> check and has a well-formed
/// <c>Content-Length</c> is judged, before the upload limit, before <c>100 Continue</c>,
/// before any body byte is read and before method dispatch. <c>Challenge</c> is answered
/// <c>401 Unauthorized</c> with one <c>WWW-Authenticate</c> field per value the session gave,
/// after <c>Content-Length</c>; it keeps the connection as a <c>404</c> does, unless the
/// request announced a body, when it is a refusal. <c>Forbidden</c> is answered
/// <c>403 Forbidden</c> as a refusal. <c>Proceed</c> goes on to the answers below, and any
/// values it carries are written on that answer the same way. A <c>Proceed</c> carrying a
/// <see cref="HttpAuthenticationVerdict.BodyCheck"/> - a login bound to the body, AWS Signature
/// Version 4 (ADR-0045) - is held until the body is read: the upload limit is checked, the body
/// is read (after <c>100 Continue</c> when expected) and hashed with SHA-256, and the request is
/// answered as the body check's verdict says, as one with no body left to read. A body that
/// ends early is <c>400</c>, and one the server cannot frame is <c>400</c> unread; both are
/// refusals. Neither the log nor any response repeats the request's <c>Authorization</c>.
/// </para>
/// <para>
/// Request bodies: the upload limit (<see cref="ExchangeLimits.MaxUploadBytes"/>) is
/// checked after the <c>Host</c> check and before method dispatch, so any method whose
/// <c>Content-Length</c> is past it is answered <c>413 Content Too Large</c> as a refusal
/// before any body byte is read; a request with <c>Expect: 100-continue</c> gets that 413
/// in place of <c>100 Continue</c>. After dispatch, the body of a <c>GET</c> or
/// <c>HEAD</c> is read and discarded before the answer, after <c>HTTP/1.1 100 Continue</c>
/// when an HTTP/1.1 request carries <c>Expect: 100-continue</c> (ADR-0027): a chunked one is answered 413 as
/// soon as its chunk data and trailer lines pass the limit, and one that is malformed or
/// ends early <c>400 Bad Request</c>. A body the server cannot frame (a transfer coding
/// other than <c>chunked</c>) is not read, and the connection closes after the response.
/// Refused methods never read the body to answer. Without <c>Transfer-Encoding</c>, a
/// <c>Content-Length</c> that is not one field of decimal digits is answered
/// <c>400 Bad Request</c> as a refusal, before method dispatch (RFC 9112, section 6.3; ADR-0024).
/// </para>
/// <para>
/// Lingering close (ADR-0024): after any response that half-closes the connection, the
/// server reads and discards what the client still sends until the client half-closes, for
/// at most one second on the exchange's clock and at most 1 MiB, so the unread bytes of a
/// refused request do not turn the close into a TCP reset that destroys the response.
/// </para>
/// <para>
/// A connection closes after a response when the request said <c>Connection: close</c>,
/// was HTTP/1.0 without <c>Connection: keep-alive</c>, or had a body the server cannot
/// frame; otherwise the next request is read from it. A client that closes before a whole
/// head arrives gets no bytes. If a file shrinks while it is sent, the connection is
/// aborted, because its <c>Content-Length</c> can no longer be met.
/// </para>
/// <para>
/// File-system failures (ADR-0023): a file whose status the content store cannot read
/// (<see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>) is answered
/// <c>404 Not Found</c>, exactly as a missing file, and the reason goes to the exchange log
/// only. A file that cannot be opened or read after the <c>200</c> head was sent aborts the
/// connection with a log note naming the file.
/// </para>
/// <para>
/// HTTP/2 with prior knowledge (ADR-0081, decision 3; ADR-0090): on a connection that is not
/// secured with TLS, and on a TLS connection that agreed <c>h2</c>, the first bytes are read
/// within what is left of the first head clock until they stop matching the HTTP/2 connection
/// preface. The whole preface hands the connection to
/// <see cref="Http2ConnectionServer"/>, which answers each request stream through the same
/// answerer and times each header block with its own clock (ADR-0081, decision 5); anything else
/// is read as an HTTP/1.x request, the bytes already read first, and answered exactly as above,
/// its first head within what is then left of the same clock - with no
/// <see cref="ExchangeContext.FirstHeadClockStartTimestamp"/>, a whole head timeout of its own.
/// A clock that runs out with part of the preface read closes the connection with no bytes. On a
/// stream, the <c>413</c> of a size limit that is not written within one second closes the whole
/// connection, never an abort (ADR-0006, amendment 7).
/// </para>
/// <para>
/// HTTP/2 by <c>Upgrade: h2c</c> (ADR-0081, decision 3; ADR-0091): on a cleartext connection, an
/// HTTP/1.1 request with no body that names <c>h2c</c> in <c>Upgrade</c>, carries one
/// <c>HTTP2-Settings</c> that decodes, and names both in <c>Connection</c>
/// (<see cref="Http2CleartextUpgrade"/>) is answered <c>HTTP/1.1 101 Switching Protocols</c>,
/// <c>Connection: Upgrade</c>, <c>Upgrade: h2c</c>, and the connection becomes HTTP/2 with that
/// request answered on stream 1 once the client's preface arrives. Any other request, and every
/// request over TLS, ignores the upgrade and is answered HTTP/1.1 as above.
/// </para>
/// <para>
/// As an <see cref="IConnectionRefusalWriter"/>, the server answers a connection past a
/// connection limit with <c>503 Service Unavailable</c>, <c>Server: surl</c>,
/// <c>Content-Type</c>, <c>Content-Length</c> and <c>Connection: close</c>, and the <c>503 Service Unavailable</c> text body of ADR-0186, then half-closes it; it carries no
/// <c>Date</c>, which RFC 9110 section 6.6.1 leaves optional for a 5xx. It first reads the
/// client's first bytes within the engine's refusal deadline: a client that opens with the HTTP/2
/// preface gets a <c>503</c> as HTTP/2 on its first stream, with no text body (ADR-0186,
/// Amendment 1) - an empty <c>SETTINGS</c>, <c>HEADERS</c> <c>:status 503</c>,
/// <c>server: surl</c> and <c>content-length: 0</c> with <c>END_STREAM</c>, and <c>GOAWAY</c> naming
/// that stream, <c>NO_ERROR</c> (ADR-0081, decision 5) - and one that sends nothing, or no <c>HEADERS</c>
/// after the preface, before the deadline gets no bytes.
/// </para>
/// </remarks>
public sealed class HttpProtocolServer : IConnectionProtocolServer, IConnectionRefusalWriter, IExchangeBytesRedactingServer
{
    // The refusal's head, then ADR-0186's text body.
    private static readonly byte[] ServiceUnavailableResponse =
    [
        .. new HttpResponseHead(HttpStatus.ServiceUnavailable)
            .AddField("Server", HttpResponseHead.ServerName)
            .AddField("Content-Type", HttpErrorText.ContentType)
            .AddField("Content-Length", HttpErrorText.BytesOf(HttpStatus.ServiceUnavailable).Length.ToString(CultureInfo.InvariantCulture))
            .AddField("Connection", "close")
            .ToBytes(),
        .. HttpErrorText.BytesOf(HttpStatus.ServiceUnavailable),
    ];

    // The 503 as one HTTP/2 header block (ADR-0081, decision 5): server, and content-length 0,
    // because the HTTP/2 form of this refusal has no text body (ADR-0186, Amendment 1).
    private static readonly HpackHeaderField[] Http2ServiceUnavailableFields =
    [
        new(":status", "503"),
        new("server", HttpResponseHead.ServerName),
        new("content-length", "0"),
    ];

    // The ALPN protocol ID of HTTP/2 over TLS (RFC 9113, section 3.2). A TLS connection that
    // agreed it is read for the connection preface, as a cleartext one is; one that agreed
    // http/1.1, or no ALPN at all, is served HTTP/1.x (ADR-0081, decision 2).
    private const string Http2OverTlsApplicationProtocol = "h2";

    private readonly ContentStore contentStore;

    private readonly IAuthenticationPolicy authenticationPolicy;

    private readonly bool advertisesHttp3;

    private readonly IReadOnlyList<CookieDefinition> cookies;

    /// <summary>
    /// Creates an HTTP server that serves <paramref name="contentStore"/> to the requests
    /// <paramref name="authenticationPolicy"/> lets in (ADR-0032, sections 4 and 6).
    /// </summary>
    /// <param name="contentStore">The content store every request path is looked up in.</param>
    /// <param name="authenticationPolicy">
    /// Judges every request: served, challenged with <c>401</c>, or refused with <c>403</c>.
    /// </param>
    public HttpProtocolServer(ContentStore contentStore, IAuthenticationPolicy authenticationPolicy)
        : this(contentStore, authenticationPolicy, advertisesHttp3: false)
    {
    }

    /// <summary>
    /// Creates an HTTP server that serves <paramref name="contentStore"/> to the requests
    /// <paramref name="authenticationPolicy"/> lets in, and, when
    /// <paramref name="advertisesHttp3"/>, adds <c>Alt-Svc: h3=":&lt;port&gt;"; ma=86400</c> to every
    /// answer on a TLS connection, the port being the connection's own (ADR-0082, decision 6).
    /// </summary>
    /// <param name="contentStore">The content store every request path is looked up in.</param>
    /// <param name="authenticationPolicy">
    /// Judges every request: served, challenged with <c>401</c>, or refused with <c>403</c>.
    /// </param>
    /// <param name="advertisesHttp3">Whether HTTP/3 is served on the port of every TLS connection (<c>--http3</c>).</param>
    public HttpProtocolServer(ContentStore contentStore, IAuthenticationPolicy authenticationPolicy, bool advertisesHttp3)
        : this(contentStore, authenticationPolicy, advertisesHttp3, [])
    {
    }

    /// <summary>
    /// Creates an HTTP server as the constructor above does, which also adds a <c>Set-Cookie</c> field for each of
    /// <paramref name="cookies"/> to the replies it is scoped to (ADR-0189). Every server publishes the cookies clients send
    /// back as <see cref="CookieReceivedEvent"/>s, whether or not any is set.
    /// </summary>
    /// <param name="contentStore">The content store every request path is looked up in.</param>
    /// <param name="authenticationPolicy">Judges every request.</param>
    /// <param name="advertisesHttp3">Whether HTTP/3 is served on the port of every TLS connection (<c>--http3</c>).</param>
    /// <param name="cookies">The cookies to set; none leaves every reply unchanged.</param>
    public HttpProtocolServer(ContentStore contentStore, IAuthenticationPolicy authenticationPolicy, bool advertisesHttp3, IReadOnlyList<CookieDefinition> cookies)
    {
        ArgumentNullException.ThrowIfNull(cookies);
        this.cookies = cookies;
        ArgumentNullException.ThrowIfNull(contentStore);
        ArgumentNullException.ThrowIfNull(authenticationPolicy);

        this.contentStore = contentStore;
        this.authenticationPolicy = authenticationPolicy;
        this.advertisesHttp3 = advertisesHttp3;
    }

    /// <summary>
    /// The scripted answers a test added (ADR-0201), asked of every request after the login, faults and the upload limit
    /// and before the content store; <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public ScriptedHttpResponses? ScriptedResponses { get; init; }

    /// <summary>
    /// The event streams (ADR-0220), asked of every request after the login, faults, the upload limit and the routes and before
    /// WebDAV and the content store; <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public ServerSentEventStreams? EventStreams { get; init; }

    /// <summary>
    /// The resumable uploads in progress (ADR-0221), asked after the routes and the event streams and before WebDAV and the content store; <see langword="null"/> for none, which leaves every answer unchanged.
    /// Served only under <c>--allow-uploads</c>.
    /// </summary>
    public ResumableUploads? ResumableUploads { get; init; }

    /// <summary>
    /// The OTLP/HTTP receiver (ADR-0212), asked after the login, faults, the upload limit and the routes and before the event
    /// streams, WebDAV and the content store; <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public OtlpReceiver? OtlpReceiver { get; init; }

    /// <summary>
    /// The Privacy Pass issuer (ADR-0224): its directory is answered before the login and its request path after the login, faults and routes;
    /// <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public PrivacyPassIssuerEndpoint? PrivacyPassIssuer { get; init; }

    /// <summary>
    /// The Privacy Pass origin (ADR-0224): each chosen path is answered <c>401</c> with a <c>PrivateToken</c> challenge until a request carries a valid,
    /// unspent token, after a fault rule's chosen error and before the login and the routes; <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public PrivacyPassOriginRequirement? PrivacyPassOrigin { get; init; }

    /// <summary>
    /// The Oblivious HTTP gateway (ADR-0215): outside every other handler, it answers its paths without a login and answers the request sealed in a POST through them all;
    /// <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public ObliviousGatewayEndpoint? ObliviousGateway { get; init; }

    /// <summary>
    /// The Oblivious HTTP relays (ADR-0215 decision 4): each answers its path outside every other handler, anonymously, by forwarding a sealed request to its gateway;
    /// <see langword="null"/> or empty for none, which leaves every answer unchanged.
    /// </summary>
    public IReadOnlyList<ObliviousRelayEndpoint>? ObliviousRelays { get; init; }

    /// <summary>
    /// The extra response fields (ADR-0209), each added to every answer whose request path its pattern matches, after the
    /// answer's own fields and its cookies; <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public IReadOnlyList<ResponseHeaderDefinition>? ResponseHeaders { get; init; }

    /// <summary>
    /// The <c>Accept-CH</c> and <c>Critical-CH</c> advertisements (ADR-0226); <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public ClientHintHeaderRules? ClientHintHeaders { get; init; }

    /// <summary>
    /// The <c>--vary</c> rules (ADR-0226): each chooses the content-store file a <c>GET</c> or <c>HEAD</c> is served from by a request field, and <c>Vary</c> names the fields;
    /// <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public ClientHintVariantRules? ClientHintVariants { get; init; }

    /// <summary>
    /// The compression dictionaries (ADR-0214): the <c>200</c> answer to a <c>GET</c> or <c>HEAD</c> of a dictionary's path
    /// gains <c>Use-As-Dictionary</c>; <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public CompressionDictionaryRules? CompressionDictionaries { get; init; }

    /// <summary>
    /// The OpenID provider (ADR-0211): it answers every path it claims before the login and the content store, and its live
    /// tokens are accepted as Bearer logins; <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public OpenIdProviderHost? OpenIdProvider { get; init; }

    /// <summary>
    /// The DPoP requirement (ADR-0223): a token is taken only as <c>Authorization: DPoP</c> with a valid proof, and a Bearer token is
    /// answered <c>401</c> <c>invalid_token</c>; <see langword="null"/> for none, which leaves every answer unchanged.
    /// </summary>
    public DpopRequirement? Dpop { get; init; }

    /// <summary>
    /// The WebDAV answerer (ADR-0213), asked after the routes and before the content store; <see langword="null"/> when
    /// <c>--webdav</c> is off, which leaves every answer unchanged.
    /// </summary>
    public PropfindAnswerer? WebDav { get; init; }

    /// <summary>The WebDAV locks (ADR-0213 decision 7), which a <c>PUT</c> honours while <see cref="WebDav"/> is set; null for none.</summary>
    public WebDavState? WebDavState { get; init; }

    /// <summary>
    /// The one scheme answered: <c>http</c>. <c>surl</c> serves <c>https</c> with this same
    /// server, registered through <c>Surl.Composition</c>'s <c>ImplicitTlsSchemeServer</c> on
    /// connections the serving engine has already secured with TLS (ADR-0020).
    /// </summary>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["http"]);

    /// <summary>
    /// Creates the redactor that masks the <c>Authorization</c> and <c>Proxy-Authorization</c> credentials of
    /// the HTTP/1.x request heads on one connection, so the exchange log never holds them (ADR-0182,
    /// decision 7). HTTP/2 header blocks are redacted by <see cref="Http2RequestBytesRedactor"/> once the connection is HTTP/2 (BL-1423); HTTP/3 by <c>Http3ProtocolServer</c> (BL-1424).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor for that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) =>
        new HttpConnectionBytesRedactor(OpenIdProvider is null ? null : ClaimsTarget, Dpop is null ? null : DpopRequirement.WithheldFieldNames);

    private bool ClaimsTarget(string target) => OpenIdProvider!.Claims(HttpRequestAnswerer.RequestPath(target));

    /// <summary>
    /// Answers every request on <paramref name="connection"/> until the client closes it or
    /// a response closes it.
    /// </summary>
    /// <param name="connection">The accepted connection.</param>
    /// <param name="context">What the server is told about this exchange.</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        var policySession = authenticationPolicy.StartHttpConnection(connection.TlsSession, LoginExchange.Of(context));
        var providerSession = OpenIdProvider is null ? policySession : new OpenIdProviderAuthenticationSession(policySession, OpenIdProvider, context);
        var authenticationSession = Dpop is null ? providerSession : new DpopAuthenticationSession(providerSession, Dpop, context, OpenIdProvider);
        var answerer = AdvertiseHttp3(new HttpRequestAnswerer(context, contentStore, authenticationSession, connection, ScriptedResponses, webDav: WebDav, eventStreams: EventStreams, resumableUploads: ResumableUploads, otlpReceiver: OtlpReceiver, privacyPassIssuer: PrivacyPassIssuer, webDavState: WebDavState, clientHintVariants: ClientHintVariants), connection, context);
        if (connection.TlsSession is { ApplicationProtocol: not Http2OverTlsApplicationProtocol })
        {
            await new Http1ConnectionServer(answerer, context).ServeAsync(connection);

            return;
        }

        // HTTP/2 streams share the connection, so their answerer holds none (ADR-0141 amendment 2).
        var streamAnswerer = AdvertiseHttp3(new HttpRequestAnswerer(context, contentStore, authenticationSession, scriptedResponses: ScriptedResponses, webDav: WebDav, eventStreams: EventStreams, resumableUploads: ResumableUploads, otlpReceiver: OtlpReceiver, privacyPassIssuer: PrivacyPassIssuer, webDavState: WebDavState, clientHintVariants: ClientHintVariants), connection, context);
        var preface = new Http2ConnectionPreface();
        if (!await ReadPrefaceWithinFirstHeadTimeLeftAsync(preface, connection, context))
        {
            return;
        }

        if (preface.IsComplete)
        {
            await new Http2ConnectionServer(new Http2StreamAnswerWriter(streamAnswerer, context), context, new AlreadyReadBytesConnection(connection, preface.BytesReadAfterPreface)).ServeAsync();

            return;
        }

        // Upgrade: h2c is cleartext only, so over TLS it is ignored (ADR-0081, decision 3).
        IHttpRequestHandler http1Handler = connection.TlsSession is null ? new Http2CleartextUpgradeHandler(answerer, context, streamAnswerer) : answerer;
        await new Http1ConnectionServer(http1Handler, context).ServeAsync(new AlreadyReadBytesConnection(connection, preface.BytesRead));
    }

    // With --http3, every answer on a TLS connection names HTTP/3 on the connection's own port;
    // a cleartext connection's, and every answer without --http3, are left as they are.
    // Cookies (ADR-0189) are added outside it, so they reach every answer.
    // The response header fields (ADR-0209) are added outside both, after the cookies, and the client hints (ADR-0226) outside those.
    // The OpenID provider's claimed paths (ADR-0211) are answered innermost, so the fields above reach them too.
    // The Oblivious HTTP gateway (ADR-0215) is outermost: its own answers are anonymous, and the request sealed in them meets everything above.
    private IHttpRequestHandler AdvertiseHttp3(HttpRequestAnswerer answerer, IConnection connection, ExchangeContext context)
    {
        IHttpRequestHandler inner = OpenIdProvider is null ? answerer : new OpenIdProviderHandler(answerer, OpenIdProvider, context);
        inner = PrivacyPassIssuer is null ? inner : new PrivacyPassDirectoryHandler(inner, answerer, PrivacyPassIssuer);
        inner = PrivacyPassOrigin is null ? inner : new PrivacyPassOriginHandler(inner, answerer, PrivacyPassOrigin);
        inner = CompressionDictionaries is null ? inner : new CompressionDictionaryHandler(inner, CompressionDictionaries, context.ExchangeId);

        var decorated = ClientHintHandler.Wrap(new ResponseHeaderHandler(
            new CookieHandler(
                advertisesHttp3 && connection is { TlsSession: not null, LocalEndPoint: IPEndPoint local }
                    ? new AltSvcAdvertisingHandler(inner, local.Port)
                    : inner,
                cookies,
                context),
            ResponseHeaders ?? []), ClientHintHeaders, ClientHintVariants);

        IHttpRequestHandler outermost = ObliviousGateway is null ? decorated : new ObliviousGatewayHandler(decorated, answerer, ObliviousGateway);

        return ObliviousRelays is { Count: > 0 } ? new ObliviousRelayHandler(outermost, answerer, ObliviousRelays) : outermost;
    }

    // The preface has what is left of the first head clock (ADR-0006, amendment 6), as the
    // HTTP/1.x head read after a mismatch does, so the two share that one clock. When it runs out
    // the connection closes with no bytes (ADR-0081, decision 5), as HTTP/1.x closes one that
    // sent no byte of its head. False when it ran out.
    private static async Task<bool> ReadPrefaceWithinFirstHeadTimeLeftAsync(Http2ConnectionPreface preface, IConnection connection, ExchangeContext context)
    {
        using var headTimeout = new CancellationTokenSource(HeadTimeoutDelay.For(context.GetFirstHeadTimeLeft()), context.TimeProvider);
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

    /// <summary>
    /// Answers either refusal with <c>503</c> in the client's own version, then half-closes the
    /// connection. The engine bounds the whole refusal, reading included, with its own deadline
    /// through <paramref name="cancellationToken"/>.
    /// </summary>
    /// <remarks>
    /// The first bytes are read with <see cref="Http2ConnectionPreface"/>. The whole HTTP/2
    /// preface is refused by <see cref="Http2ConnectionRefusal"/> on the client's first stream
    /// (ADR-0081, decision 5); anything else, a client that half-closes first included, gets the
    /// HTTP/1.1 <c>503</c>. A client that sends nothing before the deadline gets no bytes.
    /// </remarks>
    /// <param name="connection">The connection past the limit.</param>
    /// <param name="refusal">Which limit it is past; both are answered alike.</param>
    /// <param name="cancellationToken">Cancelled when the engine gives up on the refusal.</param>
    /// <returns>A task that completes when the refusal is written.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the refusal off.</exception>
    public async ValueTask WriteRefusalAsync(IConnection connection, ConnectionRefusal refusal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var preface = new Http2ConnectionPreface();
        await preface.ReadAsync(connection, cancellationToken);
        if (preface.IsComplete)
        {
            await Http2ConnectionRefusal.WriteAsync(new AlreadyReadBytesConnection(connection, preface.BytesReadAfterPreface), Http2ServiceUnavailableFields, cancellationToken);

            return;
        }

        await connection.WriteAsync(ServiceUnavailableResponse, cancellationToken);
        await connection.CompleteWritesAsync(cancellationToken);
    }
}
