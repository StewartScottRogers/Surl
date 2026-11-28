using System.Globalization;
using System.Text;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.HttpProxy;

/// <summary>
/// One curl connection to the proxy: reads each request head, and forwards it, tunnels it or
/// answers it itself, as <see cref="HttpProxyProtocolServer"/> describes. Holds the origin
/// connection kept between requests.
/// </summary>
internal sealed partial class HttpProxyExchange : IAsyncDisposable
{
    // Every other failure to read a head is a malformed head: 400, as the HTTP server answers it.
    private static readonly Dictionary<HttpRequestHeadReadOutcome, HttpStatus> StatusesForHeadsNotRead = new()
    {
        [HttpRequestHeadReadOutcome.UnsupportedVersion] = HttpStatus.HttpVersionNotSupported,
        [HttpRequestHeadReadOutcome.HeadTooLarge] = HttpStatus.RequestHeaderFieldsTooLarge,
        [HttpRequestHeadReadOutcome.HeadTimedOut] = HttpStatus.RequestTimeout,
    };

    private readonly IConnection client;
    private readonly HttpConnectionReader reader;
    private readonly ExchangeContext context;
    private readonly IOriginConnector originConnector;
    private readonly IHttpAuthenticationSession authenticationSession;
    private OriginLink? origin;

    /// <summary>
    /// Creates the exchange for one accepted connection, and starts its authentication session,
    /// which holds the connection's NTLM and Negotiate handshakes across every request on it.
    /// </summary>
    /// <param name="client">curl's connection.</param>
    /// <param name="context">The exchange: its clock, limits, log and cancellation.</param>
    /// <param name="originConnector">How origins are reached.</param>
    /// <param name="proxyAuthenticationPolicy">Who may use the proxy, and how.</param>
    public HttpProxyExchange(IConnection client, ExchangeContext context, IOriginConnector originConnector, IAuthenticationPolicy proxyAuthenticationPolicy)
    {
        this.client = client;
        this.context = context;
        this.originConnector = originConnector;
        reader = new HttpConnectionReader(client, context.Limits.MaxRequestHeadBytes);
        authenticationSession = proxyAuthenticationPolicy.StartHttpConnection(client.TlsSession, LoginExchange.Of(context));
    }

    private CancellationToken Cancellation => context.CancellationToken;

    /// <summary>
    /// Answers every request on curl's connection until curl closes it or an answer closes it.
    /// </summary>
    /// <returns>A task that completes when the exchange is over.</returns>
    public async Task ServeAsync()
    {
        if (client.TlsSession is { ApplicationProtocol: Http2ApplicationProtocol } tls)
        {
            await ServeHttp2Async(tls);

            return;
        }

        var isFirstHead = true;
        var keepsConnectionOpen = NotesTlsToTheProxy();
        while (keepsConnectionOpen)
        {
            var result = await reader.ReadNextRequestHeadAsync(context, isFirstHead);
            isFirstHead = false;
            keepsConnectionOpen = result.Head is { } head
                ? await AnswerRequestAsync(head)
                : await AnswerHeadNotReadAsync(result.Outcome);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await DropOriginAsync();

    /// <summary>
    /// On a connection secured before the first request (the HTTPS proxy, ADR-0088 decision 6
    /// and Amendments 2 and 9) and not agreed as <c>h2</c>, notes that curl's connection to the
    /// proxy is TLS; true unless the handshake agreed an ALPN protocol other than
    /// <c>http/1.1</c>, which the proxy does not serve, so the connection closes without a byte
    /// written. A plain connection notes nothing.
    /// </summary>
    private bool NotesTlsToTheProxy()
    {
        if (client.TlsSession is not { } tls)
        {
            return true;
        }

        var applicationProtocol = tls.ApplicationProtocol ?? "none";
        if (tls.ApplicationProtocol is not (null or "http/1.1"))
        {
            context.Log.Note($"HTTPS proxy: the TLS handshake agreed ALPN {applicationProtocol}, which the proxy does not serve; the connection closes.");

            return false;
        }

        context.Log.Note($"HTTPS proxy: curl's connection to the proxy is TLS ({tls.Protocol}, ALPN {applicationProtocol}); requests are read inside it.");

        return true;
    }

    // Whether curl's connection ends after this request whatever the answer: HTTP/1.0, or a
    // Connection or Proxy-Connection field saying close (RFC 9112 section 9.3).
    private static bool RequestEndsConnection(HttpRequestHead head) =>
        head.Version.Minor == 0
        || ProxyFieldRules.ListsToken(head.Fields, "Connection", "close")
        || ProxyFieldRules.ListsToken(head.Fields, "Proxy-Connection", "close");

    internal static byte[] FixedText(HttpStatus status) =>
        Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{status.Code} {status.ReasonPhrase}\n"));

    private Task<bool> AnswerHeadNotReadAsync(HttpRequestHeadReadOutcome outcome)
    {
        if (outcome is HttpRequestHeadReadOutcome.ConnectionClosed
            or HttpRequestHeadReadOutcome.ConnectionClosedBeforeHeadEnded
            or HttpRequestHeadReadOutcome.HeadTimedOutBeforeAnyByte)
        {
            context.Log.Note($"No request head was read: {outcome}; the connection closes.");

            return Task.FromResult(false);
        }

        var status = StatusesForHeadsNotRead.GetValueOrDefault(outcome, HttpStatus.BadRequest);

        return AnswerAsync(status, $"no request head was read ({outcome})", closes: true);
    }

    private async Task<bool> AnswerRequestAsync(HttpRequestHead head)
    {
        if (head.GetFieldValues("Host").Count > 1)
        {
            return await AnswerAsync(HttpStatus.BadRequest, "the request carries more than one Host field", closes: true);
        }

        var isConnect = string.Equals(head.Method, "CONNECT", StringComparison.Ordinal);
        var (refusal, accountName) = await RefuseProxyLoginAsync(head, isConnect);
        if (refusal is { } keepsConnectionOpen)
        {
            return keepsConnectionOpen;
        }

        return isConnect
            ? await AnswerConnectAsync(head, accountName)
            : await AnswerForwardableAsync(head, accountName);
    }

    /// <summary>
    /// Writes an answer the proxy makes itself: the status, <c>Date</c>, <c>Server: surl</c>,
    /// one <c>Proxy-Authenticate</c> per challenge, a fixed-text body naming the status
    /// (ADR-0006 section 3), and <c>Connection: close</c> when the connection closes after it;
    /// notes it in the log. A limit's answer, unless a fault rule chose it, has
    /// <see cref="LimitAnswerWriteDeadline"/>: given up on, it ends the connection.
    /// </summary>
    private async Task<bool> AnswerAsync(HttpStatus status, string why, bool closes, IReadOnlyList<string>? challenges = null, bool isFaultChosen = false)
    {
        var body = FixedText(status);
        var head = NewHead(status);
        foreach (var challenge in challenges ?? [])
        {
            head.AddField("Proxy-Authenticate", challenge);
        }

        head.AddField("Content-Type", "text/plain; charset=us-ascii")
            .AddField("Content-Length", body.Length.ToString(CultureInfo.InvariantCulture))
            .AddField("Connection", closes ? "close" : null);

        var note = $"Answered {status.Code}: {why}.";

        return !isFaultChosen && LimitAnswerWriteDeadline.Covers(status)
            ? await WriteLimitAnswerAsync(status, head, body, note, closes)
            : await WriteAnswerAsync(head, body, note, closes);
    }

    private HttpResponseHead NewHead(HttpStatus status) =>
        new HttpResponseHead(status)
            .AddField("Date", context.TimeProvider.GetUtcNow().ToString("R", CultureInfo.InvariantCulture))
            .AddField("Server", HttpResponseHead.ServerName);

    private async Task<bool> WriteAnswerAsync(HttpResponseHead head, byte[] body, string note, bool closes)
    {
        context.Log.Note(note);
        await SendAnswerAsync(head, body, closes, Cancellation);

        return !closes;
    }

    // False, ending the connection without an abort, when the answer misses its deadline.
    private async Task<bool> WriteLimitAnswerAsync(HttpStatus status, HttpResponseHead head, byte[] body, string note, bool closes)
    {
        context.Log.Note(note);
        if (await LimitAnswerWriteDeadline.TryWriteAsync(token => SendAnswerAsync(head, body, closes, token), context))
        {
            return !closes;
        }

        context.Log.Note(LimitAnswerWriteDeadline.MissedNote($"The {status.Code}"));

        return false;
    }

    // The head, the body and, when the connection closes after them, the completion of writes.
    private async Task SendAnswerAsync(HttpResponseHead head, byte[] body, bool closes, CancellationToken cancellationToken)
    {
        await client.WriteAsync(head.ToBytes(), cancellationToken);
        await client.WriteAsync(body, cancellationToken);
        if (closes)
        {
            await client.CompleteWritesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Asks the fault plan about a request the proxy let in (ADR-0160 decision 1) and acts on it: a
    /// drop aborts curl's connection with nothing sent, a chosen error is answered in place of the
    /// request's own answer, a chosen <c>407</c> with one <c>Proxy-Authenticate</c> per challenge the
    /// connection's login session offers (ADR-0160 Amendment 2). <see langword="null"/> when the
    /// request goes on.
    /// </summary>
    private async Task<bool?> AnswerCommandFaultAsync(HttpRequestHead head, ProxyTarget target, string? accountName, bool closes)
    {
        var fault = await ProxyCommandFault.FindAndApplyAsync(context, head.Method, target.FaultPath, accountName);
        if (fault.Drops)
        {
            client.Abort();

            return false;
        }

        return fault.ChosenStatus is { } status
            ? await AnswerAsync(status, $"{head.Method} {head.RequestTarget}: a fault rule chose the error", closes, fault.CreateChosenStatusChallenges(context, authenticationSession), isFaultChosen: true)
            : null;
    }

    private async Task<OriginLink> ConnectAsync(ProxyTarget target)
    {
        var connection = await originConnector.ConnectAsync(target.Host, target.Port, context.Limits.HeadTimeout, Cancellation);

        return new OriginLink(target.Host, target.Port, connection);
    }

    private async Task DropOriginAsync()
    {
        if (origin is { } link)
        {
            origin = null;
            await link.DisposeAsync();
        }
    }
}
