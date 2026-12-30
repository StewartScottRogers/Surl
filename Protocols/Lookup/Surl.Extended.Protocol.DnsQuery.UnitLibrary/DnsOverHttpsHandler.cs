using System.Globalization;
using Surl.Hpack;
using Surl.Http2;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// The DNS server over HTTPS (RFC 8484; ADR-0092 decision 5): one handler that decides every
/// request, over HTTP/1.1 through <see cref="Http1ConnectionServer"/> and over HTTP/2 through
/// <see cref="Http2ConnectionServer"/>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>The path is <see cref="Path"/>; any other is <c>404</c>.</item>
/// <item><c>GET</c> carries the query in its one <c>dns</c> parameter, base64url without padding;
/// none, two, or a padded or invalid value is <c>400</c>.</item>
/// <item><c>POST</c> carries it as a body of type <see cref="MediaType"/>; another type, or none,
/// is <c>415</c>; a body past <see cref="MaxQueryLength"/> bytes is <c>413</c> and one that cannot
/// be read whole is <c>400</c>, both closing an HTTP/1.1 connection.</item>
/// <item>Another method is <c>405</c> with <c>Allow: GET, POST</c>.</item>
/// <item>A query <see cref="DnsQueryAnswerer"/> drops - under 12 bytes, or a response - is
/// <c>400</c>, since HTTP must answer. Every other query is <c>200</c> with the DNS response,
/// whatever its RCODE, of type <see cref="MediaType"/>, with <c>Cache-Control: max-age</c> from
/// <see cref="DnsOverHttpsCacheLifetime"/>. The DNS ID is echoed as sent.</item>
/// <item>An HTTP/2 request whose <c>DATA</c> does not add up to its <c>content-length</c> is reset
/// with <c>PROTOCOL_ERROR</c> (RFC 9113 section 8.1.1).</item>
/// <item>Given an <see cref="ObliviousDohTarget"/>, it also serves <see cref="ObliviousConfigsPath"/> and answers a
/// <c>POST</c> of <see cref="ObliviousMediaType"/> as an Oblivious DoH target (ADR-0222 decision 3).</item>
/// <item>Given an <see cref="ObliviousDohProxy"/>, it also serves <see cref="ObliviousDohProxy.Path"/> as an Oblivious DoH proxy (ADR-0222 decision 4).</item>
/// </list>
/// </remarks>
public sealed partial class DnsOverHttpsHandler : IHttpRequestHandler, IHttp2StreamHandler
{
    /// <summary>The one path answered (RFC 8484 section 4.1.1's).</summary>
    public const string Path = "/dns-query";

    /// <summary>The media type of a query and an answer (RFC 8484 section 6).</summary>
    public const string MediaType = "application/dns-message";

    /// <summary>The longest query and answer: the most a DNS message over a stream can hold.</summary>
    public const int MaxQueryLength = DnsTcpResponseWriter.MaxMessageLength;

    private static readonly HttpStatus UnsupportedMediaType = new(415, "Unsupported Media Type");

    private readonly DnsQueryAnswerer answerer;
    private readonly TimeProvider timeProvider;
    private readonly ExchangeContext? exchange;
    private readonly IHttpAuthenticationSession? authentication;
    private readonly ObliviousDohTarget? obliviousTarget;
    private readonly ObliviousDohProxy? obliviousProxy;

    /// <summary>
    /// Creates a DNS over HTTPS handler that answers from <paramref name="zones"/>, dating its
    /// answers by <paramref name="timeProvider"/>; zone transfer allowed or not, AXFR and IXFR are
    /// <c>REFUSED</c> or <c>NOTIMP</c> (<see cref="DnsQueryAnswerer.AnswerOverHttp"/>). It asks no
    /// fault plan.
    /// </summary>
    public DnsOverHttpsHandler(DnsZoneSet zones, TimeProvider timeProvider, bool allowZoneTransfer = false)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        answerer = new DnsQueryAnswerer(zones, allowZoneTransfer);
        this.timeProvider = timeProvider;
    }

    /// <summary>
    /// Creates a DNS over HTTPS handler for one exchange: it answers from <paramref name="zones"/>
    /// as the other constructor says, dates its answers by the exchange's clock, and offers each
    /// query to the exchange's fault plan first (<see cref="DnsQueryFaults"/>), whose chosen RCODE
    /// is answered <c>200</c> in place of the zones' answer. Given an <paramref name="authentication"/>
    /// session, it judges every request to <see cref="Path"/> by it before the method is looked at
    /// (<c>401</c> with the session's challenges, or <c>403</c>); <see langword="null"/> asks no login.
    /// Given an <paramref name="obliviousTarget"/> it is also an Oblivious DoH target (ADR-0222; see
    /// <see cref="ObliviousConfigsPath"/> and <see cref="ObliviousMediaType"/>); <see langword="null"/> serves none, and
    /// the configs path is <c>404</c>.
    /// </summary>
    public DnsOverHttpsHandler(DnsZoneSet zones, ExchangeContext exchange, bool allowZoneTransfer = false, IHttpAuthenticationSession? authentication = null, ObliviousDohTarget? obliviousTarget = null, ObliviousDohProxy? obliviousProxy = null)
        : this(zones, (exchange ?? throw new ArgumentNullException(nameof(exchange))).TimeProvider, allowZoneTransfer)
    {
        this.exchange = exchange;
        this.authentication = authentication;
        this.obliviousTarget = obliviousTarget;
        this.obliviousProxy = obliviousProxy;
    }

    /// <summary>Decides the answer to one DNS over HTTPS request, as the remarks say.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cuts reading a <c>POST</c>'s body off and ends a delay fault rule's hold. A login is judged with the exchange's token instead.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var target = request.Target.Split('?', 2);
        var query = target.Length == 2 ? target[1] : string.Empty;
        if (!IsServedPath(target[0]))
        {
            return Empty(request, HttpStatus.NotFound);
        }

        // A POST only asks a question, so no request is judged as a write. The dns policy's session therefore
        // challenges a request without credentials only when a login is required to read: once the scheme has had
        // an account, a removal of the last while the server runs included (ADR-0132, amendment 5), or when the
        // --user-ldap directory serves it.
        if (authentication is not null && await JudgeLoginAsync(authentication, request, cancellationToken) is { Outcome: not HttpAuthenticationOutcome.Proceed } verdict)
        {
            return Unauthenticated(request, verdict);
        }

        return await (target[0] switch
        {
            ObliviousConfigsPath => Task.FromResult(AnswerConfigs(request)),
            ObliviousDohProxy.Path => AnswerProxyAsync(request, query, cancellationToken),
            _ => AnswerDnsQueryAsync(request, query, cancellationToken),
        });
    }

    // Judged with the exchange's token: resetting the stream must not cut a failed login's delay short. A request
    // that was cancelled meanwhile then goes no further. Only the exchange constructor takes a session.
    private async ValueTask<HttpAuthenticationVerdict> JudgeLoginAsync(IHttpAuthenticationSession session, HttpRequest request, CancellationToken cancellationToken)
    {
        var verdict = await session.JudgeAsync(new HttpAuthenticationRequest(request.Method, request.Target, IsWrite: false, request.Fields), exchange!.CancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return verdict;
    }

    private bool IsServedPath(string path) =>
        path == Path
        || (obliviousTarget is not null && path == ObliviousConfigsPath)
        || (obliviousProxy is not null && path == ObliviousDohProxy.Path);

    private Task<HttpAnswer> AnswerDnsQueryAsync(HttpRequest request, string query, CancellationToken cancellationToken) =>
        request.Method switch
        {
            "GET" => AnswerGetAsync(request, query, cancellationToken),
            "POST" => AnswerPostAsync(request, cancellationToken),
            _ => Task.FromResult(Empty(request, HttpStatus.MethodNotAllowed, [new("Allow", "GET, POST")])),
        };

    /// <summary>
    /// Answers the request on one HTTP/2 stream as <see cref="AnswerAsync"/> decides it: one
    /// header block, then the DNS response as <c>DATA</c> ending the stream, or a reset when the
    /// request's <c>DATA</c> did not add up to its <c>content-length</c> (<c>PROTOCOL_ERROR</c>).
    /// A query a drop fault rule drops gets no header block: its stream is reset with
    /// <c>INTERNAL_ERROR</c> and the connection carries on (ADR-0141, amendment 1). The <c>413</c> has one
    /// second on the exchange's clock to be written
    /// (<see cref="Http2RequestStream.TryWriteLimitRefusalAsync"/>); given up on, it is noted in
    /// the exchange's log, when this handler serves an exchange, and the whole connection is
    /// closed, never aborted (ADR-0006, amendment 7). No other answer has a write deadline.
    /// </summary>
    /// <param name="stream">The request stream.</param>
    /// <param name="cancellationToken">Cancelled when the client resets the stream or the connection ends.</param>
    /// <returns>A task that completes when the stream is answered.</returns>
    public async Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var head = stream.Head;
        var answer = await AnswerAsync(new HttpRequest(head.Method, head.Target, head.Authority, head.Fields, new DnsHttp2RequestBody(stream)), cancellationToken);
        if (stream.HasContentLengthMismatch)
        {
            await stream.ResetAsync(Http2ErrorCode.ProtocolError, "its DATA did not add up to its content-length");
            return;
        }

        if (answer.DropsExchange)
        {
            await stream.ResetAsync(Http2ErrorCode.InternalError, "a fault rule dropped the exchange");
            return;
        }

        await (answer.AsksForWriteDeadline
            ? WriteLimitRefusalAsync(stream, answer)
            : WriteAsync(stream, answer));
    }

    private async Task WriteLimitRefusalAsync(Http2RequestStream stream, HttpAnswer answer)
    {
        if (!await stream.TryWriteLimitRefusalAsync(() => WriteAsync(stream, answer)))
        {
            exchange?.Log.Note($"Stream {stream.Id}: the {answer.Status.Code} was not written within its {Http2ConnectionServer.FarewellWriteDeadline.TotalSeconds}-second write deadline; the connection is closed without it.");
        }
    }

    private static async Task WriteAsync(Http2RequestStream stream, HttpAnswer answer)
    {
        var body = answer.Body is HttpAnswerBody.Bytes bytes ? bytes.Content : ReadOnlyMemory<byte>.Empty;
        await stream.WriteHeadersAsync(Http2Fields(answer), endStream: body.IsEmpty);
        if (!body.IsEmpty)
        {
            await stream.WriteDataAsync(body, endStream: true);
        }
    }

    // The session's refusal: 401 with its challenges, one WWW-Authenticate field each, or 403.
    private HttpAnswer Unauthenticated(HttpRequest request, HttpAuthenticationVerdict verdict) =>
        verdict.Outcome == HttpAuthenticationOutcome.Challenge
            ? Empty(request, HttpStatus.Unauthorized, [.. verdict.WwwAuthenticateValues.Select(value => new KeyValuePair<string, string>("WWW-Authenticate", value))])
            : Empty(request, HttpStatus.Forbidden);

    private async Task<HttpAnswer> AnswerGetAsync(HttpRequest request, string query, CancellationToken cancellationToken) =>
        DnsOverHttpsQueryParameter.Decode(query) is { } message ? await AnswerQueryAsync(request, message, cancellationToken) : Empty(request, HttpStatus.BadRequest);

    private async Task<HttpAnswer> AnswerPostAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var contentType = Field(request, "Content-Type");
        var isOblivious = obliviousTarget is not null && IsMediaType(contentType, ObliviousMediaType);
        if (!isOblivious && !IsMediaType(contentType, MediaType))
        {
            return Empty(request, UnsupportedMediaType);
        }

        var limit = isOblivious ? MaxObliviousMessageLength : MaxQueryLength;
        if (request.Body.AnnouncedLength > limit)
        {
            return QueryTooLong();
        }

        Func<HttpRequest, byte[], Task<HttpAnswer>> answerBody = isOblivious
            ? (answered, body) => AnswerObliviousAsync(answered, body, cancellationToken)
            : (answered, body) => AnswerQueryAsync(answered, body, cancellationToken);

        return request.Body.IsReadable
            ? await ReadAndAnswerAsync(request, limit, answerBody, cancellationToken)
            : Refusal(HttpStatus.BadRequest);
    }

    private async Task<HttpAnswer> ReadAndAnswerAsync(HttpRequest request, int limit, Func<HttpRequest, byte[], Task<HttpAnswer>> answerBody, CancellationToken cancellationToken)
    {
        using var buffer = new DnsOverHttpsQueryBuffer(limit);
        var outcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(buffer, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;

        if (buffer.IsPastLimit || outcome == HttpRequestBodyDiscardOutcome.TooLarge)
        {
            return QueryTooLong();
        }

        return outcome == HttpRequestBodyDiscardOutcome.Discarded
            ? await answerBody(request, buffer.ToArray())
            : Refusal(HttpStatus.BadRequest);
    }

    // A delay rule's hold ends with the request's token: on HTTP/2, the stream's.
    // The fault plan's chosen error, when this handler serves an exchange, else the answerer's;
    // the plan's drop is told apart by the first of the pair.
    private async Task<(bool IsDropped, DnsResponse? Response)> AnswerOverHttpAsync(byte[] query, CancellationToken cancellationToken)
    {
        var fault = exchange is null ? default : await DnsQueryFaults.FindAsync(exchange with { CancellationToken = cancellationToken }, query);

        return (fault.IsDropped, fault.ChosenError ?? (fault.IsDropped ? null : answerer.AnswerOverHttp(query)));
    }

    private async Task<HttpAnswer> AnswerQueryAsync(HttpRequest request, byte[] query, CancellationToken cancellationToken)
    {
        var (isDropped, answered) = await AnswerOverHttpAsync(query, cancellationToken);
        if (isDropped)
        {
            return DroppedExchange();
        }

        if (answered is not { } response)
        {
            return Empty(request, HttpStatus.BadRequest);
        }

        var message = DnsResponseWriter.WritePaddedWithin(response, MaxQueryLength);
        var maxAge = DnsOverHttpsCacheLifetime.MaxAgeOf(response.Message);

        return new HttpAnswer(
            HttpStatus.Ok,
            [
                .. CommonFields(),
                new("Content-Type", MediaType),
                new("Cache-Control", "max-age=" + maxAge.ToString(CultureInfo.InvariantCulture)),
                new("Content-Length", message.Length.ToString(CultureInfo.InvariantCulture)),
            ],
            new HttpAnswerBody.Bytes(message),
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    private static HttpAnswer DroppedExchange() =>
        new(new HttpStatus(500, string.Empty), [], HttpAnswerBody.None, IsRefusal: true, LeavesRequestBodyUnread: false, DropsExchange: true);

    private HttpAnswer Empty(HttpRequest request, HttpStatus status, IReadOnlyList<KeyValuePair<string, string>>? fields = null) =>
        new(status, [.. CommonFields(), .. fields ?? [], ContentLengthZero], HttpAnswerBody.None, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);

    // A body that is too large or cannot be read whole: HTTP/1.1 closes the connection after it.
    private HttpAnswer Refusal(HttpStatus status) =>
        new(status, [.. CommonFields(), ContentLengthZero], HttpAnswerBody.None, IsRefusal: true, LeavesRequestBodyUnread: true);

    // A query past MaxQueryLength is a limit's refusal, so its write has a deadline on HTTP/2 too.
    private HttpAnswer QueryTooLong() => Refusal(HttpStatus.ContentTooLarge) with { AsksForWriteDeadline = true };

    private KeyValuePair<string, string>[] CommonFields() =>
    [
        new("Date", timeProvider.GetUtcNow().ToString("r", CultureInfo.InvariantCulture)),
        new("Server", HttpResponseHead.ServerName),
    ];

    private static readonly KeyValuePair<string, string> ContentLengthZero = new("Content-Length", "0");

    // The media type before any parameter, compared without case (RFC 9110 section 8.3.1).
    private static bool IsMediaType(string? contentType, string mediaType) =>
        contentType is not null && string.Equals(contentType.Split(';')[0].Trim(), mediaType, StringComparison.OrdinalIgnoreCase);

    private static string? Field(HttpRequest request, string name) =>
        request.Fields.FirstOrDefault(field => string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    private static IEnumerable<HpackHeaderField> Http2Fields(HttpAnswer answer) =>
        answer.Fields
            .Select(field => new HpackHeaderField(field.Key.ToLowerInvariant(), field.Value))
            .Prepend(new HpackHeaderField(":status", answer.Status.Code.ToString(CultureInfo.InvariantCulture)));
}
