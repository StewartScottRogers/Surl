using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.WebDav;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer hands the WebDAV methods to <c>Surl.WebDav</c> when <c>--webdav</c> is on (ADR-0213 decision 2):
/// after the login, the fault rules and the routes, and before the content store.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    // RFC 4918 section 10.1: class 1 is claimed, because no lock is built yet (ADR-0213 decision 2).
    private const string DavComplianceClasses = "1";

    // The most a PROPFIND body may hold is 1 MiB; one more byte is kept so the library can tell an oversize body (413).
    private const int PropfindBodyBytesKept = (1024 * 1024) + 1;

    // The methods built so far, in ADR-0213 decision 2's order.
    private const string WebDavAllowedMethods = "OPTIONS, GET, HEAD, PROPFIND";

    private const string WebDavAllowedMethodsWithUploads = "OPTIONS, GET, HEAD, PUT, PROPFIND";

    private static readonly HttpStatus MultiStatus = new(207, "Multi-Status");

    // RFC 4918's methods that are not built yet: each is 501 until its task builds it and removes it here.
    private static readonly string[] WebDavMethodsNotBuiltYet = ["PROPPATCH", "MKCOL", "DELETE", "COPY", "MOVE", "LOCK", "UNLOCK"];

    // The Allow field of an OPTIONS answer and of every 405 while WebDAV is on.
    private string WebDavAllow => contentStore.ExposureOptions.AllowUploads ? WebDavAllowedMethodsWithUploads : WebDavAllowedMethods;

    // Null when WebDAV is off or the method is not one it owns, so the content store answers as it always did.
    private async Task<HttpAnswer?> AnswerWebDavAsync(HttpRequest request, string? accountName, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (webDav is null)
        {
            return null;
        }

        if (request.Method == "OPTIONS")
        {
            return await AnswerOptionsAsync(request, challenges, cancellationToken);
        }

        if (request.Method == "PROPFIND")
        {
            return await AnswerPropfindAsync(request, ContentCallerOf(accountName), challenges, cancellationToken);
        }

        return WebDavMethodsNotBuiltYet.Contains(request.Method, StringComparer.Ordinal)
            ? Refuse(request, HttpStatus.NotImplemented, null, challenges, $"{request.Method} {request.Target}: the WebDAV method is not built yet")
            : null;
    }

    private async Task<HttpAnswer> AnswerOptionsAsync(HttpRequest request, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var bodyOutcome = request.Body.IsReadable
            ? await request.Body.DiscardAsync(null, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Allow", WebDavAllow),
            new("DAV", DavComplianceClasses),
            new("Content-Length", "0"),
        ];
        context.Log.Note($"{request.Method} {request.Target}: 200, the WebDAV methods served");

        return new HttpAnswer(HttpStatus.Ok, AddChallenges(fields, challenges), HttpAnswerBody.None, IsRefusal: false, LeavesRequestBodyUnread: false);
    }

    private async Task<HttpAnswer> AnswerPropfindAsync(HttpRequest request, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (!request.Body.IsReadable)
        {
            return Refuse(request, HttpStatus.BadRequest, null, challenges, $"{request.Method} {request.Target}: the body's framing is not one the server reads");
        }

        await using var capture = new CappedCaptureStream(PropfindBodyBytesKept);
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(capture, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var answer = webDav!.Answer(new WebDavRequest(RequestPath(request.Target), FieldValue(request, "Depth"), capture.Content(), caller), cancellationToken);
        context.Log.Note($"{request.Method} {request.Target}: {answer.StatusCode}");

        return WebDavAnswerOf(request, answer, challenges);
    }

    // A plain error (no body) gets ADR-0186's text as any other error does; an answer with a body keeps its own fields.
    private HttpAnswer WebDavAnswerOf(HttpRequest request, WebDavAnswer answer, IReadOnlyList<string> challenges)
    {
        var status = WebDavStatusOf(answer.StatusCode);
        if (answer.Body.Length == 0)
        {
            return NonRefusalErrorAnswer(request, status, challenges);
        }

        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            .. answer.Fields,
        ];

        return new HttpAnswer(status, AddChallenges(fields, challenges), new HttpAnswerBody.Bytes(answer.Body), IsRefusal: false, LeavesRequestBodyUnread: false);
    }

    private static HttpStatus WebDavStatusOf(int statusCode) => statusCode switch
    {
        207 => MultiStatus,
        507 => InsufficientStorage,
        _ => new HttpStatus(statusCode, ErrorReasonPhrases.GetValueOrDefault(statusCode, string.Empty)),
    };
}
