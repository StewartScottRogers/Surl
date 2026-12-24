using System.Globalization;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Otlp;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer hands an OTLP export to <c>Surl.Otlp</c> when the instance has a receiver (ADR-0212 decision 3): after the
/// login, the fault rules and the routes, and before the content store.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private static readonly HttpStatus UnsupportedMediaTypeStatus = new(415, "Unsupported Media Type");

    // Null when there is no receiver or the path is not one of its three, so every answer is as it was.
    private async Task<HttpAnswer?> AnswerOtlpAsync(HttpRequest request, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var path = RequestPath(request.Target);
        if (otlpReceiver is null || !otlpReceiver.Claims(path))
        {
            return null;
        }

        if (request.Method != "POST")
        {
            return Refuse(request, HttpStatus.MethodNotAllowed, "POST", challenges, $"{request.Method} {request.Target}: the OTLP receiver answers POST only");
        }

        if (!request.Body.IsReadable)
        {
            return Refuse(request, HttpStatus.BadRequest, null, challenges, $"{request.Method} {request.Target}: the body's framing is not one the server reads");
        }

        using var captured = new CappedCaptureStream(OtlpReceiver.MaxBodyBytes);
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(captured, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var reply = otlpReceiver.Receive(path, FieldValue(request, "Content-Type"), FieldValue(request, "Content-Encoding"), captured.Content(), captured.IsTruncated, context.ExchangeId);
        context.Log.Note($"{request.Method} {request.Target}: {reply.StatusCode}, answered by the OTLP receiver");

        return OtlpAnswer(request, reply, challenges);
    }

    // A 415 has no encoding to answer in and keeps ADR-0186's text; the others carry the reply's body and media type.
    private HttpAnswer OtlpAnswer(HttpRequest request, OtlpReply reply, IReadOnlyList<string> challenges)
    {
        if (reply.ContentType is null)
        {
            return new HttpAnswer(UnsupportedMediaTypeStatus, ErrorTextAnswerFields(UnsupportedMediaTypeStatus, null, challenges), ErrorTextBody(request, UnsupportedMediaTypeStatus), IsRefusal: false, LeavesRequestBodyUnread: false);
        }

        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Type", reply.ContentType),
            new("Content-Length", reply.Body.Length.ToString(CultureInfo.InvariantCulture)),
        ];
        HttpAnswerBody body = reply.Body.Length == 0 ? HttpAnswerBody.None : new HttpAnswerBody.Bytes(reply.Body);

        return new HttpAnswer(OtlpStatusOf(reply.StatusCode), AddChallenges(fields, challenges), body, IsRefusal: false, LeavesRequestBodyUnread: false);
    }

    private static HttpStatus OtlpStatusOf(int statusCode) => statusCode switch
    {
        200 => HttpStatus.Ok,
        400 => HttpStatus.BadRequest,
        _ => HttpStatus.ContentTooLarge,
    };
}
