using System.Globalization;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.DnsQuery;

// The handler as an Oblivious DoH target (ADR-0222 decisions 2 and 3; RFC 9230).
public sealed partial class DnsOverHttpsHandler
{
    /// <summary>
    /// Where the target's <c>ObliviousDoHConfigs</c> are served. RFC 9230 defines no such path (sections 3 and 5 leave discovery out of scope):
    /// it is the convention deployed targets and the Curl port's client use, so no specification judges it.
    /// </summary>
    public const string ObliviousConfigsPath = "/.well-known/odohconfigs";

    /// <summary>The media type of an Oblivious DoH query and response (RFC 9230 section 4.1).</summary>
    public const string ObliviousMediaType = "application/oblivious-dns-message";

    /// <summary>
    /// The longest Oblivious DoH message accepted: the type, a 32-byte key id and the encrypted message, each with its length,
    /// the encrypted message at its 65 535-byte field limit (RFC 9230 section 6.1).
    /// </summary>
    public const int MaxObliviousMessageLength = 1 + 2 + 32 + 2 + ushort.MaxValue;

    // The largest DNS answer that still seals into one message field: 65535, less the AEAD tag, the plaintext's two lengths
    // and the 467 padding bytes the largest unpadded size can need.
    private const int MaxObliviousDnsLength = ushort.MaxValue - 16 - 4 - 467;

    // GET and HEAD serve the configuration with no cache field (it changes only with a restart or a new key); other methods are 405.
    private HttpAnswer AnswerConfigs(HttpRequest request)
    {
        if (request.Method is not ("GET" or "HEAD"))
        {
            return Empty(request, HttpStatus.MethodNotAllowed, [new("Allow", "GET, HEAD")]);
        }

        var configs = obliviousTarget!.Configs;

        return new HttpAnswer(
            HttpStatus.Ok,
            [
                .. CommonFields(),
                new("Content-Type", "application/octet-stream"),
                new("Content-Length", configs.Length.ToString(CultureInfo.InvariantCulture)),
            ],
            request.Method == "GET" ? new HttpAnswerBody.Bytes(configs) : HttpAnswerBody.None,
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    // Opens the query, answers it from the zones as any other DoH query, and seals the answer. Errors are fixed texts that
    // name no key, message or cause (ADR-0222 decision 3).
    private async Task<HttpAnswer> AnswerObliviousAsync(HttpRequest request, byte[] body, CancellationToken cancellationToken)
    {
        var target = obliviousTarget!;
        var opened = target.Open(body);
        if (opened.Result != ObliviousDohOpenResult.Opened)
        {
            var refused = opened.Result == ObliviousDohOpenResult.UnknownKeyId ? HttpStatus.Unauthorized : HttpStatus.BadRequest;
            PublishObliviousEvent(null, null, refused);

            return Text(request, refused);
        }

        var (isDropped, answered) = await AnswerOverHttpAsync(opened.DnsMessage, cancellationToken);
        var standard = DnsQueryAnswerer.StandardQueryOf(opened.DnsMessage);
        if (isDropped)
        {
            return DroppedExchange();
        }

        if (answered is not { } response)
        {
            PublishObliviousEvent(standard, null, HttpStatus.BadRequest);

            return Text(request, HttpStatus.BadRequest);
        }

        var sealedResponse = target.SealResponse(opened, DnsResponseWriter.WriteWithin(response, MaxObliviousDnsLength));
        PublishObliviousEvent(standard, response, HttpStatus.Ok);

        return new HttpAnswer(
            HttpStatus.Ok,
            [
                .. CommonFields(),
                new("Content-Type", ObliviousMediaType),
                new("Cache-Control", "no-store"),
                new("Content-Length", sealedResponse.Length.ToString(CultureInfo.InvariantCulture)),
            ],
            new HttpAnswerBody.Bytes(sealedResponse),
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    private HttpAnswer Text(HttpRequest request, HttpStatus status)
    {
        var text = status == HttpStatus.Unauthorized ? "unknown key"u8.ToArray() : "bad request"u8.ToArray();

        return new HttpAnswer(
            status,
            [
                .. CommonFields(),
                new("Content-Type", "text/plain"),
                new("Content-Length", text.Length.ToString(CultureInfo.InvariantCulture)),
            ],
            new HttpAnswerBody.Bytes(text),
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    // The event holds the question and the answered code when there are any; never a key, nonce or ciphertext.
    // Only the exchange constructor makes a target, so the exchange is there.
    private void PublishObliviousEvent(DnsStandardQuery? query, DnsResponse? response, HttpStatus status) =>
        exchange!.Events.Publish(new ObliviousDnsEvent(
            exchange.ExchangeId,
            ObliviousDnsEvent.Target,
            query is null ? null : DnsQueryFaults.PathOf(query.Question.Name),
            query is null ? null : DnsQueryFaults.CommandOf(query.Question.Type),
            response is null ? null : ResponseCodeName(response.Message.Header.ResponseCode),
            null,
            null,
            status.Code));

    internal static string ResponseCodeName(DnsResponseCode code) => code switch
    {
        DnsResponseCode.NoError => "NOERROR",
        DnsResponseCode.FormatError => "FORMERR",
        DnsResponseCode.ServerFailure => "SERVFAIL",
        DnsResponseCode.NonExistentDomain => "NXDOMAIN",
        DnsResponseCode.NotImplemented => "NOTIMP",
        DnsResponseCode.Refused => "REFUSED",
        DnsResponseCode.NotAuthoritative => "NOTAUTH",
        _ => "RCODE" + ((byte)code).ToString(CultureInfo.InvariantCulture),
    };
}
