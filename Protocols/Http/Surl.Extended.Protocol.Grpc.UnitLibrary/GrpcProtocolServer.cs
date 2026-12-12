using Surl.Http2;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The server for <c>grpc</c> and <c>grpcs</c> (ADR-0116 decision 0 and amendment 2): native gRPC over one HTTP/2
/// connection whose first bytes are the HTTP/2 preface, and gRPC-Web over HTTP/2 or HTTP/1.1, serving
/// <see cref="EchoService"/> and server reflection.
/// </summary>
/// <remarks>
/// <c>grpc</c> is HTTP/2 with prior knowledge and <c>grpcs</c> is the same inside TLS from the first byte
/// (the serving engine wraps it; ALPN offers <c>h2</c> then <c>http/1.1</c>). Native gRPC is HTTP/2 only; gRPC-Web is
/// also answered on HTTP/1.1, which a first read that is an HTTP/1.x request line (not the preface) starts. Any
/// other first bytes are answered with <c>GOAWAY</c> <c>PROTOCOL_ERROR</c> (RFC 9113 section 3.4) and the
/// connection is closed. A connection that agreed ALPN <c>h2</c> is served as HTTP/2 only; with any other ALPN
/// result (<c>http/1.1</c> or none) the first bytes decide, so TLS-SRP, which never agrees <c>h2</c>, is unchanged.
/// <para>
/// The preface is read against the connection's first head clock (ADR-0006, Amendment 6): it has the time
/// <see cref="ExchangeContext.GetFirstHeadTimeLeft"/> gives when <see cref="ServeAsync"/> starts. When
/// that runs out first, the server notes it in the exchange log and returns having written nothing. An
/// infinite head timeout, or a time left longer than a timer can wait (<see cref="uint.MaxValue"/> - 1
/// milliseconds), starts no timer. The clock ends with the preface: each header block after it has the
/// head timeout of <c>Surl.Http2</c> (ADR-0081, decision 5).
/// </para>
/// </remarks>
/// <param name="authenticationPolicy">Judges each call's <c>authorization</c> through one session per connection.</param>
/// <param name="scriptedMethods">The methods a test scripted, answered before the built-in services (ADR-0116 amendment 3); none when null.</param>
public sealed class GrpcProtocolServer(IAuthenticationPolicy authenticationPolicy, GrpcScriptedMethods? scriptedMethods = null) : IConnectionProtocolServer, IExchangeBytesRedactingServer
{
    /// <summary>The scheme served in plain text.</summary>
    public const string PlainScheme = "grpc";

    /// <summary>The scheme served inside TLS from the first byte.</summary>
    public const string TlsScheme = "grpcs";

    // The ALPN protocol ID of RFC 7301 that makes a grpcs connection HTTP/2 only (BL-2871).
    private const string Http2ApplicationProtocol = "h2";

    // RFC 9113 section 6.8: GOAWAY, stream 0, last stream 0, PROTOCOL_ERROR (1), no debug data.
    private static readonly byte[] GoAwayProtocolError = [0, 0, 8, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1];

    // RFC 9110 section 5.6.2: the token characters a method is made of.
    private static readonly System.Buffers.SearchValues<byte> MethodTokenBytes =
        System.Buffers.SearchValues.Create("!#$%&'*+-.^_`|~0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"u8);

    // The longest a timer can wait; a time left past it (about 49.7 days) never runs out in practice.
    private static readonly TimeSpan LongestTimerDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1.0);

    private static readonly GrpcService[] ServedServices =
    [
        EchoService.Service,
        .. new ServerReflectionService([EchoService.File]).Services,
    ];

    /// <inheritdoc />
    public IReadOnlyList<string> Schemes { get; } = [PlainScheme, TlsScheme];

    /// <summary>
    /// Creates the redactor that withholds the HTTP/2 header blocks on one connection that carry a field of
    /// <see cref="HttpWithheldHeaderNames.All"/> (credentials, API keys and session tokens), so the exchange
    /// log never holds those values (ADR-0182, amendment 13).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor for that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) =>
        new GrpcConnectionBytesRedactor();

    /// <inheritdoc />
    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        var preface = new Http2ConnectionPreface();
        if (!await ReadPrefaceWithinFirstHeadClockAsync(preface, connection, context))
        {
            return;
        }

        var session = authenticationPolicy.StartHttpConnection(connection.TlsSession, LoginExchange.Of(context));
        var handler = new GrpcStreamHandler(ServedServices, session, context, scriptedMethods);
        // ADR-0116 decision 13: a connection that agreed h2 is HTTP/2 only; any other, http/1.1, no ALPN and
        // TLS-SRP (which never agrees h2) included, is told apart by its first bytes.
        var negotiated = connection.TlsSession?.ApplicationProtocol;
        if (preface.IsComplete)
        {
            await new Http2ConnectionServer(handler, context, new AlreadyReadBytesConnection(connection, preface.BytesReadAfterPreface)).ServeAsync();

            return;
        }

        if (negotiated != Http2ApplicationProtocol
            && IsStartOfHttp1Request(preface.BytesRead.Span)
            && await new GrpcHttp1Connection(handler, context, connection, preface.BytesRead).ServeAsync())
        {
            return;
        }

        await connection.WriteAsync(GoAwayProtocolError, context.CancellationToken);
        await connection.CompleteWritesAsync(context.CancellationToken);
    }

    // The bytes read are the start of an HTTP/1.x request line (ADR-0116 decision 13): a method token, which
    // the HTTP/2 preface's own prefix is not told from until a byte differs, so a half-closed prefix of it is not one.
    private static bool IsStartOfHttp1Request(ReadOnlySpan<byte> bytesRead)
    {
        var methodLength = bytesRead.IndexOf((byte)' ');
        var method = methodLength < 0 ? bytesRead : bytesRead[..methodLength];

        return !method.IsEmpty
            && !Http2ConnectionPreface.Preface.StartsWith(bytesRead)
            && method.IndexOfAnyExcept(MethodTokenBytes) < 0;
    }

    // False, with the head timeout noted, when the first head clock ran out part way through the read.
    // A cancellation of the exchange itself is thrown on to the caller.
    private static async Task<bool> ReadPrefaceWithinFirstHeadClockAsync(Http2ConnectionPreface preface, IConnection connection, ExchangeContext context)
    {
        var timeLeft = context.GetFirstHeadTimeLeft();
        using var headTimeout = new CancellationTokenSource(
            timeLeft > LongestTimerDelay ? Timeout.InfiniteTimeSpan : timeLeft,
            context.TimeProvider);
        using var headTimeoutOrExchange = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, headTimeout.Token);
        try
        {
            await preface.ReadAsync(connection, headTimeoutOrExchange.Token);

            return true;
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            context.Log.Note("The HTTP/2 connection preface was not complete within the head timeout; closed with no bytes.");

            return false;
        }
    }
}
