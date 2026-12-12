using System.Globalization;
using System.Text;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.ObliviousHttp;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer serves an Oblivious HTTP relay (ADR-0215 decision 4; RFC 9458 section 6.2): a <c>POST</c> of <c>message/ohttp-req</c> is forwarded
/// to the gateway through the connector with only the fields the ADR lets pass, and the gateway's answer comes back with its status, media type and body.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private const string BadGatewayText = "bad gateway";

    private const string GatewayTimeoutText = "gateway timeout";

    private const string RelayAllow = "POST";

    // Room for the gateway's reply head beyond the body's own 1 MiB limit.
    private const int MaxGatewayHeadBytes = 64 * 1024;

    private const int GatewayReadBufferBytes = 8192;

    private static readonly HttpStatus BadGatewayStatus = new(502, "Bad Gateway");

    private static readonly HttpStatus GatewayTimeoutStatus = new(504, "Gateway Timeout");

    // The relay resource's own exchange: nothing the client sent but the sealed body reaches the gateway.
    internal async Task<HttpAnswer> AnswerObliviousRelayAsync(HttpRequest request, ObliviousRelayEndpoint relay, CancellationToken cancellationToken)
    {
        if (request.Method != "POST")
        {
            return Refuse(request, HttpStatus.MethodNotAllowed, RelayAllow, [], $"{request.Method} {request.Target}: the Oblivious HTTP relay answers POST only");
        }

        var refusal = RefuseUnreadableRelayedRequest(request);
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

        return captured.IsTruncated
            ? ReadBodyErrorAnswer(request, HttpStatus.ContentTooLarge, [])
            : await ForwardToGatewayAsync(request, relay, captured.Content(), cancellationToken);
    }

    // The framing, the media type and the declared size, judged before any body byte is read; null when the request may be read.
    private HttpAnswer? RefuseUnreadableRelayedRequest(HttpRequest request)
    {
        if (!request.Body.IsReadable)
        {
            return Refuse(request, HttpStatus.BadRequest, null, [], $"{request.Method} {request.Target}: the body's framing is not one the server reads");
        }

        if (!IsMediaType(FieldValue(request, "Content-Type"), ObliviousGatewayEndpoint.RequestMediaType))
        {
            return Refuse(request, UnsupportedMediaTypeStatus, null, [], $"{request.Method} {request.Target}: the Oblivious HTTP relay takes {ObliviousGatewayEndpoint.RequestMediaType}");
        }

        return request.Body.AnnouncedLength > ObliviousGatewayEndpoint.MaxEncapsulatedBytes
            ? RefuseTooLarge(request, [], $"the {request.Body.AnnouncedLength}-byte body is past the Oblivious HTTP request limit of {ObliviousGatewayEndpoint.MaxEncapsulatedBytes} bytes")
            : null;
    }

    private async Task<HttpAnswer> ForwardToGatewayAsync(HttpRequest request, ObliviousRelayEndpoint relay, byte[] sealedRequest, CancellationToken cancellationToken)
    {
        var (failedWith, why, response) = await RelayToGatewayAsync(relay, sealedRequest, cancellationToken);
        if (response is null)
        {
            context.Log.Note($"{request.Method} {request.Target}: {failedWith.Code}, the gateway {why}");

            return RelayErrorAnswer(failedWith, failedWith == GatewayTimeoutStatus ? GatewayTimeoutText : BadGatewayText);
        }

        context.Log.Note($"{request.Method} {request.Target}: {response.Status}, the gateway's answer was returned as it came");

        return GatewayAnswer(response);
    }

    // The gateway's answer with its status, its Content-Type and its body and nothing else it sent (ADR-0215 decision 4).
    private HttpAnswer GatewayAnswer(NghttpxGatewayResponse response)
    {
        var contentType = response.Fields.FirstOrDefault(field => field.Key == "content-type").Value;
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
        ];
        if (contentType is not null)
        {
            fields.Add(new("Content-Type", contentType));
        }

        fields.Add(new("Content-Length", response.Body.Length.ToString(CultureInfo.InvariantCulture)));
        var status = response.Status == HttpStatus.Ok.Code ? HttpStatus.Ok : new HttpStatus(response.Status, string.Empty);

        return new HttpAnswer(status, fields, new HttpAnswerBody.Bytes(response.Body), IsRefusal: false, LeavesRequestBodyUnread: false);
    }

    // A 502 or 504 with a fixed text: never the address or the failure.
    private HttpAnswer RelayErrorAnswer(HttpStatus status, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Type", HttpErrorText.ContentType),
            new("Content-Length", bytes.Length.ToString(CultureInfo.InvariantCulture)),
            new("Cache-Control", "no-store"),
        ];

        return new HttpAnswer(status, fields, new HttpAnswerBody.Bytes(bytes), IsRefusal: false, LeavesRequestBodyUnread: false);
    }

    // The gateway's answer, or null with the status to answer and why.
    private async Task<(HttpStatus FailedWith, string Why, NghttpxGatewayResponse? Response)> RelayToGatewayAsync(ObliviousRelayEndpoint relay, byte[] sealedRequest, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(relay.GatewayTimeout, context.TimeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            return await ConnectAndExchangeAsync(relay, sealedRequest, linked.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return (GatewayTimeoutStatus, "did not answer in time", null);
        }
    }

    private static async Task<(HttpStatus FailedWith, string Why, NghttpxGatewayResponse? Response)> ConnectAndExchangeAsync(ObliviousRelayEndpoint relay, byte[] sealedRequest, CancellationToken cancellationToken)
    {
        IConnection connection;
        try
        {
            connection = await relay.Connector.ConnectAsync(relay.GatewayHost, relay.GatewayPort, relay.GatewayTimeout, cancellationToken);
        }
        catch (OriginConnectionException connectionFailure)
        {
            return (connectionFailure.Failure == OriginConnectionFailure.TimedOut ? GatewayTimeoutStatus : BadGatewayStatus, "could not be reached", null);
        }

        await using var gateway = connection;

        return await ExchangeWithGatewayAsync(gateway, relay, sealedRequest, cancellationToken);
    }

    private static async Task<(HttpStatus FailedWith, string Why, NghttpxGatewayResponse? Response)> ExchangeWithGatewayAsync(IConnection gateway, ObliviousRelayEndpoint relay, byte[] sealedRequest, CancellationToken cancellationToken)
    {
        await gateway.WriteAsync(ForwardedRequestBytes(relay, sealedRequest), cancellationToken);
        var reply = await ReadGatewayReplyAsync(gateway, cancellationToken);
        var response = reply is null ? null : NghttpxGatewayResponseTranslator.Translate(NghttpxGatewayVersion.Http2, reply);

        return (BadGatewayStatus, "sent no answer the relay could read", response);
    }

    // RFC 9458 section 6.2: exactly these fields, in this order (ADR-0215 decision 4); the client's address and fields are not among them.
    private static byte[] ForwardedRequestBytes(ObliviousRelayEndpoint relay, byte[] sealedRequest)
    {
        var head = $"POST {relay.GatewayPath} HTTP/1.1\r\nHost: {relay.GatewayHostField}\r\nContent-Type: {ObliviousGatewayEndpoint.RequestMediaType}\r\nContent-Length: {sealedRequest.Length.ToString(CultureInfo.InvariantCulture)}\r\nConnection: close\r\nAccept: {ObliviousGatewayEndpoint.ResponseMediaType}\r\n\r\n";

        return [.. Encoding.ASCII.GetBytes(head), .. sealedRequest];
    }

    // Reads until the reply is whole by its own framing or the gateway closes after a head that asked for it; null when the reply is not whole or runs past the limit.
    private static async Task<byte[]?> ReadGatewayReplyAsync(IConnection gateway, CancellationToken cancellationToken)
    {
        using var reply = new MemoryStream();
        var buffer = new byte[GatewayReadBufferBytes];
        var framing = NghttpxGatewayReplyFraming.NoHead;
        while (framing is not NghttpxGatewayReplyFraming.Whole && reply.Length <= ObliviousGatewayEndpoint.MaxEncapsulatedBytes + MaxGatewayHeadBytes)
        {
            var read = await gateway.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                return framing is NghttpxGatewayReplyFraming.ReadToClose ? reply.ToArray() : null;
            }

            reply.Write(buffer, 0, read);
            framing = NghttpxGatewayReplyFramingReader.Read(reply.ToArray(), requestWasHead: false);
        }

        return framing is NghttpxGatewayReplyFraming.Whole ? reply.ToArray() : null;
    }
}
