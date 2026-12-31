using System.Globalization;
using System.Text;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.ObliviousHttp;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer serves an Oblivious HTTP gateway (ADR-0215 decisions 2, 3 and 5; RFC 9458 section 5): the key configuration on a <c>GET</c>,
/// and on a <c>POST</c> of <c>message/ohttp-req</c> the sealed request answered through the instance's own handler chain and sealed back.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private const string GatewayAllow = "GET, HEAD, POST";

    private const string ProblemMediaType = "application/problem+json";

    private static readonly Dictionary<OhttpOpenOutcome, string> KeyProblemTitles = new()
    {
        [OhttpOpenOutcome.UnknownKeyId] = "key identifier unknown",
        [OhttpOpenOutcome.UnsupportedSuite] = "key configuration not supported",
        [OhttpOpenOutcome.TruncatedMessage] = "encapsulated request truncated",
    };

    private const string KeyProblemType = "https://iana.org/assignments/http-problem-types#ohttp-key";

    // The gateway resource's own exchange; the request sealed in a POST is answered by chain, the whole handler chain.
    internal async Task<HttpAnswer> AnswerObliviousGatewayAsync(HttpRequest request, ObliviousGatewayEndpoint endpoint, IHttpRequestHandler chain, CancellationToken cancellationToken) =>
        request.Method switch
        {
            "GET" or "HEAD" => AnswerObliviousKeys(request, endpoint),
            "POST" => await AnswerEncapsulatedRequestAsync(request, endpoint, chain, cancellationToken),
            _ => Refuse(request, HttpStatus.MethodNotAllowed, GatewayAllow, [], $"{request.Method} {request.Target}: the Oblivious HTTP gateway answers GET, HEAD and POST only"),
        };

    // 200 with the key configuration (RFC 9458 section 3.2); a HEAD has the head only.
    private HttpAnswer AnswerObliviousKeys(HttpRequest request, ObliviousGatewayEndpoint endpoint)
    {
        context.Log.Note($"{request.Method} {request.Target}: 200, the Oblivious HTTP key configuration");
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Type", ObliviousGatewayEndpoint.KeysMediaType),
            new("Content-Length", endpoint.KeyCollectionBytes.Length.ToString(CultureInfo.InvariantCulture)),
        ];
        HttpAnswerBody body = request.Method == "HEAD" ? HttpAnswerBody.None : new HttpAnswerBody.Bytes(endpoint.KeyCollectionBytes);

        return new HttpAnswer(HttpStatus.Ok, fields, body, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    private async Task<HttpAnswer> AnswerEncapsulatedRequestAsync(HttpRequest request, ObliviousGatewayEndpoint endpoint, IHttpRequestHandler chain, CancellationToken cancellationToken)
    {
        var refusal = RefuseUnreadableEncapsulatedRequest(request);
        if (refusal is not null)
        {
            return refusal;
        }

        using var captured = new CappedCaptureStream(ObliviousGatewayEndpoint.MaxEncapsulatedBytes);
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(captured, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, []);
        }

        if (captured.IsTruncated)
        {
            return ReadBodyErrorAnswer(request, HttpStatus.ContentTooLarge, []);
        }

        var opened = endpoint.Key.OpenRequest(captured.Content());

        return opened.Outcome == OhttpOpenOutcome.Opened
            ? await AnswerOpenedRequestAsync(request, endpoint, opened, chain, cancellationToken)
            : opened.ResponseSealer is null
                ? AnswerUnopenedRequest(request, opened.Outcome)
                : AnswerUndecodableRequest(request, endpoint, opened);
    }

    // The encapsulation is removed, so the error is sent in an Encapsulated Response (RFC 9458 section 5.2: "Errors detected by the
    // Oblivious Gateway Resource after successfully removing encapsulation ... MUST be sent in an Encapsulated Response"); no request event.
    private HttpAnswer AnswerUndecodableRequest(HttpRequest request, ObliviousGatewayEndpoint endpoint, OhttpOpenedRequest opened)
    {
        var response = opened.Outcome == OhttpOpenOutcome.TooLarge ? ObliviousInnerExchange.RequestTooLarge : ObliviousInnerExchange.MalformedRequest;
        context.Log.Note($"{request.Method} {request.Target}: 200, the sealed request was not decodable Binary HTTP ({opened.Outcome}), answered {response.Status}");

        return SealedAnswer(opened.ResponseSealer!.Seal(response, BinaryHttpLengthKind.Known, endpoint.Random));
    }

    // The media type and the declared size, judged before any body byte is read; null when the request may be read.
    private HttpAnswer? RefuseUnreadableEncapsulatedRequest(HttpRequest request)
    {
        if (!request.Body.IsReadable)
        {
            return Refuse(request, HttpStatus.BadRequest, null, [], $"{request.Method} {request.Target}: the body's framing is not one the server reads");
        }

        if (!IsMediaType(FieldValue(request, "Content-Type"), ObliviousGatewayEndpoint.RequestMediaType))
        {
            return Refuse(request, UnsupportedMediaTypeStatus, null, [], $"{request.Method} {request.Target}: the Oblivious HTTP gateway takes {ObliviousGatewayEndpoint.RequestMediaType}");
        }

        return request.Body.AnnouncedLength > ObliviousGatewayEndpoint.MaxEncapsulatedBytes
            ? RefuseTooLarge(request, [], $"the {request.Body.AnnouncedLength}-byte body is past the Oblivious HTTP request limit of {ObliviousGatewayEndpoint.MaxEncapsulatedBytes} bytes")
            : null;
    }

    // Before protection is removed the answer is plain (RFC 9458 section 5.2); the text never repeats the message, a key or the failure's cause.
    private HttpAnswer AnswerUnopenedRequest(HttpRequest request, OhttpOpenOutcome outcome)
    {
        context.Log.Note($"{request.Method} {request.Target}: the encapsulated request was not opened ({outcome})");

        // A body past the key's byte limit never gets here: the capped capture above holds the same 1 MiB and answers 413 first.
        return KeyProblemAnswer(request, KeyProblemTitles.GetValueOrDefault(outcome, "encapsulated request could not be opened"));
    }

    // RFC 9458 section 5.3's problem type, on RFC 9458 section 6.4's 422; the title is one of a few fixed texts.
    private HttpAnswer KeyProblemAnswer(HttpRequest request, string title)
    {
        var problem = Encoding.ASCII.GetBytes($"{{\"type\":\"{KeyProblemType}\",\"title\":\"{title}\"}}");
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Type", ProblemMediaType),
            new("Content-Length", problem.Length.ToString(CultureInfo.InvariantCulture)),
        ];

        return new HttpAnswer(UnprocessableContent, fields, new HttpAnswerBody.Bytes(problem), IsRefusal: false, LeavesRequestBodyUnread: false);
    }

    private async Task<HttpAnswer> AnswerOpenedRequestAsync(HttpRequest request, ObliviousGatewayEndpoint endpoint, OhttpOpenedRequest opened, IHttpRequestHandler chain, CancellationToken cancellationToken)
    {
        var inner = opened.Request!;
        var response = ObliviousInnerExchange.ExpectsContinue(inner) ? ObliviousInnerExchange.ExpectationFailed : null;
        if (response is null)
        {
            var innerAnswer = await chain.AnswerAsync(ObliviousInnerExchange.RequestOf(inner, Http3StreamHold.StreamOf(request.Body)), cancellationToken);
            if (innerAnswer.DropsExchange)
            {
                return innerAnswer;
            }

            response = await ObliviousInnerExchange.ResponseOfAsync(innerAnswer, ObliviousGatewayEndpoint.MaxEncapsulatedBytes, cancellationToken) ?? ObliviousInnerExchange.BadGateway;
        }

        var sealedBytes = TrySeal(opened.ResponseSealer!, response, endpoint);
        if (sealedBytes is null)
        {
            response = ObliviousInnerExchange.BadGateway;
            sealedBytes = TrySeal(opened.ResponseSealer!, response, endpoint)!;
        }

        context.Log.Note($"{request.Method} {request.Target}: 200, the sealed {inner.Method} {RequestPath(inner.Path)} was answered {response.Status}");
        context.Events.Publish(new ObliviousRequestEvent(context.ExchangeId, context.Scheme, inner.Scheme, inner.Method, inner.Authority, RequestPath(inner.Path), response.Status));

        return SealedAnswer(sealedBytes);
    }

    // Null when the answer holds what Binary HTTP cannot carry (a character above U+00FF, a field value RFC 9292 calls invalid).
    private static byte[]? TrySeal(OhttpResponseSealer sealer, BinaryHttpResponse response, ObliviousGatewayEndpoint endpoint)
    {
        try
        {
            return sealer.Seal(response, BinaryHttpLengthKind.Known, endpoint.Random);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private HttpAnswer SealedAnswer(byte[] sealedBytes)
    {
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Type", ObliviousGatewayEndpoint.ResponseMediaType),
            new("Content-Length", sealedBytes.Length.ToString(CultureInfo.InvariantCulture)),
        ];

        return new HttpAnswer(HttpStatus.Ok, fields, new HttpAnswerBody.Bytes(sealedBytes), IsRefusal: false, LeavesRequestBodyUnread: false);
    }
}
