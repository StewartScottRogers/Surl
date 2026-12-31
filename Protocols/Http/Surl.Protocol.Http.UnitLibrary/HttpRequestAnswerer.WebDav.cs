using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using Surl.WebDav;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer hands the WebDAV methods to <c>Surl.WebDav</c> when <c>--webdav</c> is on (ADR-0213 decision 2):
/// after the login, the fault rules and the routes, and before the content store.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    // RFC 4918 section 18.2: class 2 means the server "supports the LOCK method". Class 1 is always claimed; class 2 only where LOCK is
    // served, that is under --allow-uploads with a WebDavState (ADR-0213 decision 2: claim what is built).
    private const string DavComplianceClassesWithLocks = "1, 2";

    private const string DavComplianceClassesWithoutLocks = "1";

    // The most a PROPFIND body may hold is 1 MiB; one more byte is kept so the library can tell an oversize body (413).
    private const int PropfindBodyBytesKept = (1024 * 1024) + 1;

    // The methods built so far, in ADR-0213 decision 2's order.
    private const string WebDavAllowedMethods = "OPTIONS, GET, HEAD, PROPFIND";

    private const string WebDavAllowedMethodsWithUploads = "OPTIONS, GET, HEAD, PUT, MKCOL, DELETE, COPY, MOVE, PROPFIND";

    // Appended, in ADR-0213 decision 2's order, when a WebDavState is given.
    private const string WebDavAllowedMethodsWithLocks = ", PROPPATCH, LOCK, UNLOCK";

    // RFC 4918 sections 9.2 and 9.10: a PROPPATCH or LOCK body is read up to 1 MiB, one more byte kept so the library can answer 413.
    private const int WebDavXmlBodyBytesKept = (1024 * 1024) + 1;

    // RFC 4918 section 9.3: a MKCOL body is never read for its meaning; one byte kept is enough to answer 415.
    private const int MkcolBodyBytesKept = 1;

    private static readonly HttpStatus MultiStatus = new(207, "Multi-Status");

    // The 200 of a LOCK and the 201 of a LOCK that made a file carry a body, so they are not ErrorReasonPhrases' business.
    private static readonly Dictionary<int, HttpStatus> WebDavSuccessStatuses = new() { [200] = HttpStatus.Ok, [201] = Created };

    // The Allow field of an OPTIONS answer and of every 405 while WebDAV is on.
    private string WebDavAllow => contentStore.ExposureOptions.AllowUploads
        ? WebDavAllowedMethodsWithUploads + (webDavState is null ? string.Empty : WebDavAllowedMethodsWithLocks)
        : WebDavAllowedMethods;

    private string DavComplianceClasses => contentStore.ExposureOptions.AllowUploads && webDavState is not null ? DavComplianceClassesWithLocks : DavComplianceClassesWithoutLocks;

    // PROPPATCH, LOCK and UNLOCK need the locks and properties of a WebDavState; without one they stay 501 and are not advertised.
    // COPY and MOVE (RFC 4918 sections 9.8 and 9.9) need no state: with one, the locks of section 7 are honoured as well.
    private bool IsServedWebDavWrite(string method) => method is "MKCOL" or "DELETE" or "COPY" or "MOVE" || (webDavState is not null && method is "PROPPATCH" or "LOCK" or "UNLOCK");

    // A DELETE, COPY or MOVE body means nothing here (section 9.8.2's propertybehavior is not read), so it is discarded and never handed over.
    private static bool IgnoresRequestBody(string method) => method is "DELETE" or "COPY" or "MOVE";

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

        if (IsServedWebDavWrite(request.Method))
        {
            return await AnswerWebDavWriteAsync(request, ContentCallerOf(accountName), challenges, cancellationToken);
        }

        return request.Method is "PROPPATCH" or "LOCK" or "UNLOCK"
            ? Refuse(request, HttpStatus.NotImplemented, null, challenges, $"{request.Method} {request.Target}: the method needs the WebDAV locks, which this server was not given")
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

    // RFC 4918 sections 9.3 and 9.6: MKCOL and DELETE are writes, served only under --allow-uploads (405 with the read-only Allow
    // otherwise, as for PUT without it). The lock rules of section 7 are applied inside Surl.WebDav when the locks are on.
    private async Task<HttpAnswer> AnswerWebDavWriteAsync(HttpRequest request, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (!contentStore.ExposureOptions.AllowUploads)
        {
            return Refuse(request, HttpStatus.MethodNotAllowed, WebDavAllow, challenges, $"{request.Method} {request.Target}: the method is not served without --allow-uploads");
        }

        if (!request.Body.IsReadable)
        {
            return Refuse(request, HttpStatus.BadRequest, null, challenges, $"{request.Method} {request.Target}: the body's framing is not one the server reads");
        }

        await using var capture = new CappedCaptureStream(request.Method is "PROPPATCH" or "LOCK" ? WebDavXmlBodyBytesKept : MkcolBodyBytesKept);
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(capture, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var webDavRequest = new WebDavRequest(
            RequestPath(request.Target),
            FieldValue(request, "Depth"),
            IgnoresRequestBody(request.Method) ? [] : capture.Content(),
            caller,
            IfField: FieldValue(request, "If"),
            LockTokenField: FieldValue(request, "Lock-Token"),
            TimeoutField: FieldValue(request, "Timeout"),
            DestinationField: FieldValue(request, "Destination"),
            OverwriteField: FieldValue(request, "Overwrite"),
            HostField: FieldValue(request, "Host") ?? request.Authority);
        var answer = await WebDavWriteAnswerOfAsync(request.Method, webDavRequest, cancellationToken);
        context.Log.Note($"{request.Method} {request.Target}: {answer.StatusCode}");

        return WebDavAnswerOf(request, answer, challenges);
    }

    // webDavState is never null for PROPPATCH, LOCK and UNLOCK: IsServedWebDavWrite lets them in only with one.
    private async Task<WebDavAnswer> WebDavWriteAnswerOfAsync(string method, WebDavRequest webDavRequest, CancellationToken cancellationToken) => method switch
    {
        "MKCOL" => new MkcolAnswerer(contentStore, webDavState).Answer(webDavRequest),
        "DELETE" => new DeleteAnswerer(contentStore, webDavState).Answer(webDavRequest, cancellationToken),
        "COPY" => await new CopyMoveAnswerer(contentStore, webDavState).AnswerCopyAsync(webDavRequest, cancellationToken),
        "MOVE" => await new CopyMoveAnswerer(contentStore, webDavState).AnswerMoveAsync(webDavRequest, cancellationToken),
        "PROPPATCH" => new ProppatchAnswerer(contentStore, webDavState!).Answer(webDavRequest),
        "LOCK" => await new LockAnswerer(contentStore, webDavState!).AnswerAsync(webDavRequest, cancellationToken),
        _ => new UnlockAnswerer(contentStore, webDavState!).Answer(webDavRequest),
    };

    // RFC 4918 sections 7.4, 7.5 and 10.4: a PUT over a locked file, or one that adds a member to a locked folder, goes through
    // the lock guard before any upload is opened. A refusal is 423 Locked with the lock-token-submitted body, 412 or 400, and
    // leaves the body unread (a login bound to it is abandoned). Null when WebDAV or its locks are off, the path maps nowhere
    // (the upload answers that), or the write may go on.
    private async Task<HttpAnswer?> RefuseLockedPutAsync(HttpRequest request, ContentCaller caller, ContentPathMapping mapping, bool replaces, IHttpRequestBodyCheck? bodyCheck, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (webDav is null || webDavState is null || !mapping.IsMapped)
        {
            return null;
        }

        var webDavRequest = new WebDavRequest(RequestPath(request.Target), null, [], caller, IfField: FieldValue(request, "If"));
        var refusal = new WebDavLockGuard(webDavState, contentStore).RefusalOf(webDavRequest, replaces ? WebDavWriteKind.ChangesResource : WebDavWriteKind.AddsMember, LookUpFileStatus(mapping).Status?.StrongETag());
        if (refusal is null)
        {
            return null;
        }

        if (bodyCheck is not null)
        {
            await bodyCheck.AbandonAsync(cancellationToken);
        }

        context.Log.Note($"{request.Method} {request.Target}: {refusal.StatusCode}, the resource is WebDAV-locked or the If field does not hold");

        return WebDavAnswerOf(request, refusal, challenges) with { LeavesRequestBodyUnread = request.Body.IsAnnounced };
    }

    // A plain error (no body) gets ADR-0186's text as any other error does; an answer with a body keeps its own fields.
    private HttpAnswer WebDavAnswerOf(HttpRequest request, WebDavAnswer answer, IReadOnlyList<string> challenges)
    {
        if (answer.Body.Length == 0 && answer.StatusCode < 400)
        {
            return BodylessSuccessAnswer(answer, challenges);
        }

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

    // RFC 9110 section 8.6: a 204 carries no Content-Length; the 201 of a MKCOL carries the library's "Content-Length: 0", as a PUT's 201 does.
    private HttpAnswer BodylessSuccessAnswer(WebDavAnswer answer, IReadOnlyList<string> challenges)
    {
        var status = answer.StatusCode == Created.Code ? Created : NoContent;
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            .. answer.Fields,
        ];

        return new HttpAnswer(status, AddChallenges(fields, challenges), HttpAnswerBody.None, IsRefusal: false, LeavesRequestBodyUnread: false);
    }

    private static HttpStatus WebDavStatusOf(int statusCode) => statusCode switch
    {
        207 => MultiStatus,
        507 => InsufficientStorage,
        423 => new HttpStatus(423, "Locked"),
        _ => WebDavSuccessStatuses.TryGetValue(statusCode, out var success) ? success : new HttpStatus(statusCode, ErrorReasonPhrases.GetValueOrDefault(statusCode, string.Empty)),
    };
}
