using System.Collections.Frozen;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer answers a request with a fault rule's chosen error (ADR-0124 decision 4,
/// ADR-0134 decision 1 and Amendment 1).
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    // RFC 9110 section 15's reason phrases for the client and server errors, with RFC 6585's,
    // sent when a chosen error's reply names a status and no reason phrase. Any other status
    // goes with an empty reason phrase, which RFC 9112 section 4 allows.
    private static readonly FrozenDictionary<int, string> ErrorReasonPhrases = new Dictionary<int, string>
    {
        [400] = "Bad Request",
        [401] = "Unauthorized",
        [402] = "Payment Required",
        [403] = "Forbidden",
        [404] = "Not Found",
        [405] = "Method Not Allowed",
        [406] = "Not Acceptable",
        [407] = "Proxy Authentication Required",
        [408] = "Request Timeout",
        [409] = "Conflict",
        [410] = "Gone",
        [411] = "Length Required",
        [412] = "Precondition Failed",
        [413] = "Content Too Large",
        [414] = "URI Too Long",
        [415] = "Unsupported Media Type",
        [416] = "Range Not Satisfiable",
        [417] = "Expectation Failed",
        [421] = "Misdirected Request",
        [422] = "Unprocessable Content",
        [426] = "Upgrade Required",
        [428] = "Precondition Required",
        [429] = "Too Many Requests",
        [431] = "Request Header Fields Too Large",
        [500] = "Internal Server Error",
        [501] = "Not Implemented",
        [502] = "Bad Gateway",
        [503] = "Service Unavailable",
        [504] = "Gateway Timeout",
        [505] = "HTTP Version Not Supported",
        [511] = "Network Authentication Required",
    }.ToFrozenDictionary();

    // What a drop rule answers with: nothing is written, and each HTTP version ends the exchange its own way.
    private static readonly HttpAnswer DroppedAnswer = new(
        new HttpStatus(500, string.Empty), [], HttpAnswerBody.None, IsRefusal: true, LeavesRequestBodyUnread: false, DropsExchange: true);

    // A request let in is answered with a matching chosen-error rule's status before the content
    // store is touched: an answer with that status's ADR-0186 text (the rule's body= text when it has
    // one) that keeps the connection as a 404 does, or, when the
    // request announced a body that is never read, a refusal that closes it. A drop rule, or a
    // client that left during a delay, gives the dropped answer instead. Null when no rule
    // applies, or when the rule's reply does not fit the HTTP error shape. A drop rule that cuts
    // the response gives no answer either: it is kept, to cut the answer made next. The WWW-Authenticate
    // fields are those WwwAuthenticateValuesForChosenError gives for the chosen status. A delay's hold
    // ends when the token given here is cancelled, so a reset HTTP/2 stream ends it, and when the client abandons an HTTP/3
    // request's stream (Http3StreamHold).
    internal Task<ChosenError> AnswerChosenErrorAsync(HttpRequest request, string? accountName, IReadOnlyList<string> verdictValues, CancellationToken cancellationToken) =>
        FindChosenErrorAsync(request, accountName, verdictValues, readsRequestBody: false, cancellationToken);

    // AnswerChosenErrorAsync for a request whose body is still to be read: a drop rule with after-received-bytes (ADR-0221
    // decision 9) answers nothing yet and hands back the request with its body wrapped so the read is cut at that count.
    private async Task<ChosenError> FindChosenErrorAsync(HttpRequest request, string? accountName, IReadOnlyList<string> verdictValues, bool readsRequestBody, CancellationToken cancellationToken)
    {
        var path = RequestPath(request.Target);
        var found = await Http3StreamHold.UntilClientAbandonsAsync(
            request.Body,
            token => HttpCommandFaults.FindAndApplyWithClientOutcomeAsync(context with { CancellationToken = token }, request.Method, path, accountName, holdConnection, readsRequestBody, cutsResponseBody: true).AsTask(),
            cancellationToken);
        if (found.ClientLeft is PeerWatchOutcome.PeerClosed or PeerWatchOutcome.PeerReset)
        {
            return new ChosenError(DroppedAnswer, request);
        }

        var rule = found.Rule;
        if (rule is null)
        {
            return new ChosenError(null, request);
        }

        if (rule.Kind == FaultKind.Drop)
        {
            return DropOrCut(request, rule, path);
        }

        if (!HttpCommandFaults.TryReadChosenStatus(rule.Reply, out var code, out var reasonPhrase))
        {
            context.Log.Note($"{request.Method} {request.Target}: fault rule {rule.Id}'s reply does not fit the HTTP error shape; answered as without it.");

            return new ChosenError(null, request);
        }

        var status = new HttpStatus(code, reasonPhrase ?? ErrorReasonPhrases.GetValueOrDefault(code, string.Empty));
        HttpCommandFaults.PublishApplied(context, rule, request.Method, path, $"{status.Code} {status.ReasonPhrase}");

        var sentValues = WwwAuthenticateValuesForChosenError(rule.Id, status.Code, verdictValues);

        var answer = request.Body.IsAnnounced
            ? Refuse(request, status, null, sentValues, $"{request.Method} {request.Target}: fault rule {rule.Id} chose the error, and the body announced was not read")
            : NonRefusalErrorAnswer(request, status, sentValues);

        return new ChosenError(rule.Body is null ? answer : WithChosenBody(request, answer, rule.Body), request);
    }

    // A drop rule: with after-received-bytes it cuts the request body read; with after-bytes on a GET of an event stream it is
    // handed back as the cut to make in the answer; any other drop ends the exchange.
    private ChosenError DropOrCut(HttpRequest request, FaultRule rule, string path)
    {
        if (rule.AfterReceivedBytes is { } received)
        {
            return new ChosenError(null, request with { Body = new ReceivedBytesCutBody(request.Body, received, () => PublishBodyCut(rule, request.Method, path, received)) });
        }

        return rule.CutsResponseBody ? new ChosenError(null, request, rule) : new ChosenError(DroppedAnswer, request);
    }

    // The body read reached the rule's count: one note and one FaultAppliedEvent; the answerer then ends the exchange unanswered.
    private void PublishBodyCut(FaultRule rule, string method, string path, long received)
    {
        context.Log.Note($"{method} {path}: the request body was cut after {received} bytes received and the connection dropped, unanswered, by fault rule {rule.Id}.");
        context.Events.Publish(new FaultAppliedEvent(rule.Id, rule.Kind, FaultStage.Command, context.ExchangeId, path));
    }

    // The answer with the rule's cut of its body, if one is to be made. A refusal is sent whole: it closes the connection anyway.
    internal HttpAnswer CutShort(ChosenError chosen, HttpAnswer answer) =>
        chosen.Cut is not { } rule || answer.IsRefusal
            ? answer
            : answer with { BodyCut = new HttpAnswerBodyCut(rule.AfterBytes!.Value, () => PublishResponseCut(chosen.Request, rule)) };

    // One note and one FaultAppliedEvent, made when the response reaches the rule's count.
    private void PublishResponseCut(HttpRequest request, FaultRule rule) =>
        HttpCommandFaults.PublishApplied(context, rule, request.Method, RequestPath(request.Target), $"a response cut after {rule.AfterBytes} body bytes");

    // What the chosen-error step decided: the answer to give, or none, the request to go on with, and the cut of the answer to make.
    internal sealed record ChosenError(HttpAnswer? Answer, HttpRequest Request, FaultRule? Cut = null);

    // The WWW-Authenticate values a chosen error goes with. A let-in verdict's values are only login
    // success tokens (Negotiate's final token), never challenges, so a chosen 401 always replaces them
    // with those the session's own 401 would offer on this connection (RFC 9110 section 11.6.1). A
    // session offering none leaves the 401 without one, and this notes that in the exchange log. Every
    // other status keeps the verdict's values unchanged.
    private IReadOnlyList<string> WwwAuthenticateValuesForChosenError(string faultRuleId, int statusCode, IReadOnlyList<string> verdictValues)
    {
        if (statusCode != HttpStatus.Unauthorized.Code)
        {
            return verdictValues;
        }

        var offered = authenticationSession.CreateChallenges();
        if (offered.Count == 0)
        {
            context.Log.Note($"fault rule {faultRuleId} chose 401, and the server offers no challenge on this connection");
        }

        return offered;
    }

    // The rule's body= text replaces the status's fixed text: the same Content-Type, the text's UTF-8 length, and no
    // body after a HEAD's head (ADR-0186 decisions 3 and 5). A chosen status is always a 4xx or 5xx, so it always carries one.
    private static HttpAnswer WithChosenBody(HttpRequest request, HttpAnswer answer, string text)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        var fields = answer.Fields
            .Where(field => !field.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) && !field.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
            .Append(new("Content-Type", HttpErrorText.ContentType))
            .Append(new("Content-Length", bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .ToList();

        return answer with { Fields = fields, Body = request.Method == "HEAD" ? HttpAnswerBody.None : new HttpAnswerBody.Bytes(bytes) };
    }
}
