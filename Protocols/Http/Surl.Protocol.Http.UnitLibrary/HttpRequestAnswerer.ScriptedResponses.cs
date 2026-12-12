using System.Globalization;
using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer gives a scripted answer (ADR-0201): after faults, the login and the upload limit, the first route
/// that matches the request answers it and the request is kept for the test to read back.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private static readonly string[] RedactedRequestFields = ["authorization", "proxy-authorization"];

    private async Task<HttpAnswer?> AnswerScriptedAsync(HttpRequest request, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var route = scriptedResponses?.Match(request.Method, RequestPath(request.Target));
        if (route is null)
        {
            return null;
        }

        if (request.Body.IsAnnounced && !request.Body.IsReadable)
        {
            return Refuse(request, HttpStatus.BadRequest, null, challenges, $"{request.Method} {request.Target}: the body's framing is not one the server reads");
        }

        using var captured = new CappedCaptureStream(ScriptedHttpResponses.MaxRequestBodyBytes);
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(captured, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        scriptedResponses!.Record(new ScriptedHttpRequest(
            route.Id, request.Method, request.Target, RecordedFields(request), captured.Content(), captured.IsTruncated));
        context.Log.Note($"{request.Method} {request.Target}: {route.Status}, scripted by route {route.Id}");

        return ScriptedAnswer(request, route);
    }

    private static List<KeyValuePair<string, string>> RecordedFields(HttpRequest request) =>
        [.. request.Fields.Select(field => RedactedRequestFields.Contains(field.Key, StringComparer.OrdinalIgnoreCase)
            ? new KeyValuePair<string, string>(field.Key, "redacted")
            : field)];

    private HttpAnswer ScriptedAnswer(HttpRequest request, ScriptedHttpRoute route)
    {
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            .. route.Headers,
        ];
        if (route.Body.Length > 0 || route.ContentType is not null)
        {
            fields.Add(new("Content-Type", route.ContentType ?? "text/plain; charset=utf-8"));
        }

        if (route.Status is not (204 or 205 or 304))
        {
            fields.Add(new("Content-Length", route.Body.Length.ToString(CultureInfo.InvariantCulture)));
        }

        HttpAnswerBody body = request.Method == "HEAD" || route.Body.Length == 0 ? HttpAnswerBody.None : new HttpAnswerBody.Bytes(route.Body);

        return new HttpAnswer(new HttpStatus(route.Status, ReasonPhraseOf(route.Status)), fields, body, IsRefusal: false, LeavesRequestBodyUnread: false)
        {
            InterimResponses = route.InterimResponses,
        };
    }

    private static readonly Dictionary<int, string> ReasonPhrases = new()
    {
        [200] = "OK",
        [201] = "Created",
        [202] = "Accepted",
        [204] = "No Content",
        [206] = "Partial Content",
        [301] = "Moved Permanently",
        [302] = "Found",
        [303] = "See Other",
        [304] = "Not Modified",
        [307] = "Temporary Redirect",
        [308] = "Permanent Redirect",
        [400] = "Bad Request",
        [401] = "Unauthorized",
        [403] = "Forbidden",
        [404] = "Not Found",
        [405] = "Method Not Allowed",
        [409] = "Conflict",
        [410] = "Gone",
        [418] = "I'm a Teapot",
        [422] = "Unprocessable Content",
        [429] = "Too Many Requests",
        [500] = "Internal Server Error",
        [501] = "Not Implemented",
        [502] = "Bad Gateway",
        [503] = "Service Unavailable",
        [504] = "Gateway Timeout",
    };

    private static string ReasonPhraseOf(int status) => ReasonPhrases.GetValueOrDefault(status, "Scripted");
}
