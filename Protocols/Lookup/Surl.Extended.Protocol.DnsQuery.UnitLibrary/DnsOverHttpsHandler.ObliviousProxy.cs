using System.Globalization;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.DnsQuery;

// The handler as an Oblivious DoH proxy (ADR-0222 decision 4; RFC 9230 sections 4.1 and 4.3).
public sealed partial class DnsOverHttpsHandler
{
    private const string ProxyRequestError = "surl; error=http_request_error";

    // Judges the request as RFC 9230 4.1 says (method, media type, target, body), then relays it. Every answer past the
    // method and media type checks publishes one proxy event: the target when it was named, never a name.
    private async Task<HttpAnswer> AnswerProxyAsync(HttpRequest request, string query, CancellationToken cancellationToken)
    {
        if (request.Method != "POST")
        {
            return Empty(request, HttpStatus.MethodNotAllowed, [new("Allow", "POST")]);
        }

        if (!IsMediaType(Field(request, "Content-Type"), ObliviousMediaType))
        {
            return Empty(request, UnsupportedMediaType);
        }

        var isNamed = ObliviousDohProxyTarget.TryRead(query, out var target);
        var answer = isNamed
            ? await ReadAndRelayAsync(request, target!, cancellationToken)
            : ProxyRequestFailure(request, HttpStatus.BadRequest);
        exchange!.Events.Publish(new ObliviousDnsEvent(
            exchange.ExchangeId, ObliviousDnsEvent.Proxy, null, null, null, target?.HostField, target?.Path, answer.Status.Code));

        return answer;
    }

    private async Task<HttpAnswer> ReadAndRelayAsync(HttpRequest request, ObliviousDohProxyTarget target, CancellationToken cancellationToken)
    {
        if (request.Body.AnnouncedLength > MaxObliviousMessageLength)
        {
            return ProxyRequestFailure(request, HttpStatus.ContentTooLarge);
        }

        var answer = request.Body.IsReadable
            ? await ReadAndAnswerAsync(request, MaxObliviousMessageLength, (answered, body) => RelayAsync(answered, target, body, cancellationToken), cancellationToken)
            : Refusal(HttpStatus.BadRequest);

        return answer.IsRefusal ? answer with { Fields = [.. answer.Fields, new("Proxy-Status", ProxyRequestError)] } : answer;
    }

    private async Task<HttpAnswer> RelayAsync(HttpRequest request, ObliviousDohProxyTarget target, byte[] body, CancellationToken cancellationToken)
    {
        if (body.Length == 0)
        {
            return ProxyRequestFailure(request, HttpStatus.BadRequest);
        }

        var relayed = await obliviousProxy!.RelayAsync(target, body, cancellationToken);

        return new HttpAnswer(
            relayed.Status,
            [
                .. CommonFields(),
                .. relayed.ContentType is null ? [] : (KeyValuePair<string, string>[])[new("Content-Type", relayed.ContentType)],
                new("Content-Length", relayed.Body.Length.ToString(CultureInfo.InvariantCulture)),
                new("Proxy-Status", relayed.ProxyStatus),
            ],
            relayed.Body.Length == 0 ? HttpAnswerBody.None : new HttpAnswerBody.Bytes(relayed.Body),
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    // A request the proxy refuses before relaying (RFC 9230 section 4.1): its status and the RFC 9209 error type.
    private HttpAnswer ProxyRequestFailure(HttpRequest request, HttpStatus status) =>
        Empty(request, status, [new("Proxy-Status", ProxyRequestError)]);
}
