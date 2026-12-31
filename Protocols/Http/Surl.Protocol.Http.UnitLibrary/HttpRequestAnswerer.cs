using System.Globalization;
using System.Security.Cryptography;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Otlp;
using Surl.Protocol.Abstractions;
using Surl.WebDav;

namespace Surl.Protocol.Http;

/// <summary>
/// Decides the answer to each request on one connection, as <see cref="HttpProtocolServer"/>
/// describes, and writes nothing: the status, the fields, the body and whether the request
/// is refused (ADR-0081, decision 8). It never asks which HTTP version carried the request;
/// a version's writer, such as <see cref="Http1ConnectionServer"/>'s, turns the answer into bytes.
/// A <c>GET</c>'s <c>Range</c> is answered <c>206</c> or <c>416</c>, and under
/// <c>--allow-uploads</c> a <c>PUT</c> stores its body (ADR-0133).
/// </summary>
internal sealed partial class HttpRequestAnswerer : IHttpRequestHandler
{
    private const string AllowedMethods = "GET, HEAD";

    private const string AllowedMethodsWithUploads = "GET, HEAD, PUT";

    private static readonly HttpStatus PartialContent = new(206, "Partial Content");

    private static readonly HttpStatus RangeNotSatisfiable = new(416, "Range Not Satisfiable");

    // RFC 4918 section 11.5: the answer to an upload an out-of-space fault rule refused.
    private static readonly HttpStatus InsufficientStorage = new(507, "Insufficient Storage");

    private const string AbsoluteFormPrefix = "http://";

    private static readonly string[] MethodsRefusedWithAllow = ["POST", "PUT", "DELETE", "CONNECT", "OPTIONS", "TRACE", "PATCH"];

    private readonly ExchangeContext context;
    private readonly ContentStore contentStore;
    private readonly IHttpAuthenticationSession authenticationSession;
    private readonly IConnection? holdConnection;
    private readonly ScriptedHttpResponses? scriptedResponses;
    private readonly PropfindAnswerer? webDav;
    private readonly WebDavState? webDavState;
    private readonly ServerSentEventStreams? eventStreams;
    private readonly ResumableUploads? resumableUploads;
    private readonly OtlpReceiver? otlpReceiver;
    private readonly PrivacyPassIssuerEndpoint? privacyPassIssuer;
    private readonly ClientHintVariantRules? clientHintVariants;

    /// <summary>
    /// Creates an answerer for one connection.
    /// </summary>
    /// <param name="context">The exchange: its clock, limits, log and cancellation.</param>
    /// <param name="contentStore">Where request paths are looked up.</param>
    /// <param name="authenticationSession">The connection's authentication session, which judges every request.</param>
    /// <param name="scriptedResponses">The scripted answers (ADR-0201), asked once a request is let in; null for none.</param>
    /// <param name="webDav">The WebDAV answerer (ADR-0213), asked after the routes and before the content store; null when <c>--webdav</c> is off.</param>
    /// <param name="eventStreams">The event streams (ADR-0220), asked after the routes and before WebDAV and the content store; null for none.</param>
    /// <param name="resumableUploads">The resumable uploads in progress (ADR-0221), served only under <c>--allow-uploads</c>; null when they are off.</param>
    /// <param name="otlpReceiver">The OTLP/HTTP receiver (ADR-0212), asked after the routes and before the event streams, WebDAV and the content store; null when <c>--otlp-receiver</c> is off.</param>
    /// <param name="privacyPassIssuer">The Privacy Pass issuer (ADR-0224), whose request path is asked after the routes; its directory is answered by <see cref="PrivacyPassDirectoryHandler"/> before the login; null when the instance is no issuer.</param>
    /// <param name="webDavState">The WebDAV locks (ADR-0213 decision 7); with <paramref name="webDav"/> set, a <c>PUT</c> to a locked resource is refused unless its <c>If</c> field submits the lock token (RFC 4918 sections 7.4, 7.5 and 10.4); null for none.</param>
    /// <param name="clientHintVariants">The <c>--vary</c> rules (ADR-0226), which choose the content-store file a <c>GET</c> or <c>HEAD</c> is served from; null for none.</param>
    /// <param name="holdConnection">The connection a command-stage delay watches for the client leaving (ADR-0141 amendment 2): the HTTP/1.x connection one request owns at a time; <see langword="null"/> for HTTP/2 and HTTP/3 streams, which share theirs.</param>
    public HttpRequestAnswerer(ExchangeContext context, ContentStore contentStore, IHttpAuthenticationSession authenticationSession, IConnection? holdConnection = null, ScriptedHttpResponses? scriptedResponses = null, PropfindAnswerer? webDav = null, ServerSentEventStreams? eventStreams = null, ResumableUploads? resumableUploads = null, OtlpReceiver? otlpReceiver = null, PrivacyPassIssuerEndpoint? privacyPassIssuer = null, WebDavState? webDavState = null, ClientHintVariantRules? clientHintVariants = null)
    {
        this.clientHintVariants = clientHintVariants;
        this.otlpReceiver = otlpReceiver;
        this.privacyPassIssuer = privacyPassIssuer;
        this.resumableUploads = resumableUploads;
        this.eventStreams = eventStreams;
        this.scriptedResponses = scriptedResponses;
        this.webDav = webDav;
        this.webDavState = webDavState;
        this.holdConnection = holdConnection;
        this.context = context;
        this.contentStore = contentStore;
        this.authenticationSession = authenticationSession;
    }

    /// <summary>
    /// Decides the answer to a request, which the authentication session judges first,
    /// reading or discarding its body as the answer needs.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">
    /// The exchange's cancellation, or a request stream's. A login is judged with the exchange's token instead,
    /// and a request whose stream was cancelled meanwhile goes no further.
    /// </param>
    /// <returns>The answer.</returns>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var verdict = await JudgeLoginAsync(request, cancellationToken);

        return await AnswerVerdictAsync(request, verdict, cancellationToken);
    }

    // Logins are judged with the exchange's token: resetting a stream must not cut a failed login's refusal delay
    // short, or passwords could be guessed faster. The reset request then ends unanswered.
    private async ValueTask<HttpAuthenticationVerdict> JudgeLoginAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var verdict = await authenticationSession.JudgeAsync(AuthenticationRequest(request), context.CancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return verdict;
    }

    // As JudgeLoginAsync, for a login bound to the request's body (ADR-0045).
    private async ValueTask<HttpAuthenticationVerdict> JudgeBodyLoginAsync(IHttpRequestBodyCheck bodyCheck, ReadOnlyMemory<byte> bodySha256, CancellationToken cancellationToken)
    {
        var verdict = await bodyCheck.JudgeBodyAsync(bodySha256, context.CancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return verdict;
    }

    private Task<HttpAnswer> AnswerVerdictAsync(HttpRequest request, HttpAuthenticationVerdict verdict, CancellationToken cancellationToken)
    {
        if (verdict.CheckedLogin is not null)
        {
            context.Log.Note(verdict.CheckedLogin.Note);
        }

        if (verdict.Outcome != HttpAuthenticationOutcome.Proceed)
        {
            var refusal = RefuseLogin(request, verdict.Outcome, verdict.WwwAuthenticateValues);

            // The session's own fields (DPoP-Nonce, ADR-0223) follow the WWW-Authenticate fields.
            return Task.FromResult(verdict.ResponseFields is null ? refusal : refusal with { Fields = [.. refusal.Fields, .. verdict.ResponseFields] });
        }

        return verdict.BodyCheck is null
            ? AnswerLetInRequestAsync(request, verdict.AccountName, verdict.WwwAuthenticateValues, cancellationToken)
            : AnswerBodyCheckedRequestAsync(request, verdict.BodyCheck, verdict.AccountName, verdict.WwwAuthenticateValues, cancellationToken);
    }

    // A login that binds the body (ADR-0045): the upload limit first, then the body read and
    // hashed, then the verdict the body check gives for its SHA-256, answered with the body
    // already read. A body that cannot be read cannot be checked, and is refused as malformed.
    // A PUT under --allow-uploads is read into its upload as it is hashed, and stored only once
    // the body check accepts it (ADR-0133, decision 2).
    private async Task<HttpAnswer> AnswerBodyCheckedRequestAsync(HttpRequest request, IHttpRequestBodyCheck bodyCheck, string? accountName, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var uploadRefusal = RefuseUploadPastLimit(request, challenges);
        if (uploadRefusal is not null)
        {
            await bodyCheck.AbandonAsync(cancellationToken);

            return uploadRefusal;
        }

        if (!request.Body.IsReadable)
        {
            await bodyCheck.AbandonAsync(cancellationToken);

            return Refuse(request, HttpStatus.BadRequest, null, challenges, $"{request.Method} {request.Target}: the login is bound to the body, and the body's framing is not one the server reads");
        }

        if (IsServedUpload(request))
        {
            return await AnswerPutAsync(request, ContentCallerOf(accountName), bodyCheck, challenges, cancellationToken);
        }

        using var bodyHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        // A PROPFIND's body means something to WebDAV, so the bytes the check hashes are kept (up to the PROPFIND cap) and handed on.
        await using var propfindCapture = new CappedCaptureStream(PropfindBodyBytesKept, new HttpUploadStream(null, bodyHash));
        var readsPropfindBody = webDav is not null && request.Method == "PROPFIND" && request.Body.IsAnnounced;
        var bodyOutcome = readsPropfindBody
            ? await request.Body.CopyToAsync(propfindCapture, cancellationToken)
            : await request.Body.DiscardAsync(bodyHash, cancellationToken);
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            await bodyCheck.AbandonAsync(cancellationToken);

            return RefuseBody(request, bodyOutcome, challenges);
        }

        var verdict = await JudgeBodyLoginAsync(bodyCheck, bodyHash.GetHashAndReset(), cancellationToken);

        return await AnswerVerdictAsync(readsPropfindBody ? request with { Body = new BufferedRequestBody(propfindCapture.Content(), Http3StreamHold.StreamOf(request.Body)) } : request, verdict, cancellationToken);
    }

    // A request the authentication session let in, as the account it logged in (null when
    // anonymous): a fault rule's chosen error, the upload limit, then method dispatch.
    private async Task<HttpAnswer> AnswerLetInRequestAsync(HttpRequest request, string? accountName, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        return await AnswerPastChosenErrorAsync(await FindChosenErrorAsync(request, accountName, challenges, readsRequestBody: true, cancellationToken), accountName, challenges, cancellationToken);
    }

    // What follows the chosen-error step: its answer if it gave one, then the upload limit and the rest of method dispatch.
    private async Task<HttpAnswer> AnswerPastChosenErrorAsync(ChosenError chosen, string? accountName, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var refusal = chosen.Answer ?? RefuseUploadPastLimit(chosen.Request, challenges);
        if (refusal is not null)
        {
            return refusal;
        }

        return CutShort(chosen, await AnswerRoutedAsync(chosen, accountName, challenges, cancellationToken));
    }

    // The routes, then method dispatch.
    private async Task<HttpAnswer> AnswerRoutedAsync(ChosenError chosen, string? accountName, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var request = chosen.Request;
        if (await AnswerScriptedAsync(request, challenges, cancellationToken) is { } scripted)
        {
            return scripted;
        }

        if (await AnswerClaimedPathAsync(request, challenges, cancellationToken) is { } claimed)
        {
            return claimed;
        }

        // An event stream makes the cut itself, as it writes (ADR-0220 amendment 1).
        if (await AnswerEventStreamAsync(request, chosen.Cut, challenges, cancellationToken) is { } eventStream)
        {
            return eventStream;
        }

        if (await AnswerResumableUploadAsync(request, ContentCallerOf(accountName), challenges, cancellationToken) is { } resumable)
        {
            return resumable;
        }

        if (await AnswerWebDavAsync(request, accountName, challenges, cancellationToken) is { } webDavAnswer)
        {
            return webDavAnswer;
        }

        if (request.Method is "GET" or "HEAD")
        {
            return await AnswerFromContentStoreAsync(request, ContentCallerOf(accountName), challenges, cancellationToken);
        }

        return IsServedUpload(request)
            ? await AnswerPutAsync(request, ContentCallerOf(accountName), null, challenges, cancellationToken)
            : RefuseMethod(request, challenges);
    }

    // Who the content store is told asks: the account the verdict names, or an anonymous caller,
    // on the scheme the server listens on (ADR-0102 decision 2.2). A share the caller may not
    // read is answered as absent, so a GET or HEAD in it is the 404 a missing path gets
    // (ADR-0102 decision 2.3); a PUT the store does not permit is the 403 ADR-0133 gives it.
    private ContentCaller ContentCallerOf(string? accountName) =>
        ContentCaller.ForExchange(context, string.IsNullOrEmpty(accountName) ? null : accountName);

    // A body the server cannot read is left unread, and the answer says so.
    private async Task<HttpAnswer> AnswerFromContentStoreAsync(HttpRequest request, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var bodyOutcome = request.Body.IsReadable
            ? await request.Body.DiscardAsync(null, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var servedPath = PathToServe(request);
        var mapping = contentStore.MapRequestPathForCaller(servedPath, caller);
        if (NamesAListedDirectory(request, servedPath, mapping))
        {
            return DirectoryAnswer(request, mapping, challenges, cancellationToken);
        }

        var (status, whyNotFound) = mapping.IsMapped ? LookUpFileStatus(mapping) : (null, WhyNotFound(mapping));
        if (status is null)
        {
            context.Log.Note($"{request.Method} {request.Target}: 404, {whyNotFound}");

            return NonRefusalErrorAnswer(request, HttpStatus.NotFound, challenges);
        }

        return FileAnswer(request, mapping, status, challenges);
    }

    // The content-store path a GET or HEAD is served from: the request path, or the file a --vary rule chose for it (ADR-0226
    // decision 7). A path some rule's pattern matches is judged once, and the rule that chose (or none) is published before the reply.
    private string PathToServe(HttpRequest request)
    {
        var path = RequestPath(request.Target);
        if (clientHintVariants is null || !clientHintVariants.AnyMatches(path))
        {
            return path;
        }

        var choice = clientHintVariants.Choose(path, request.Fields);
        context.Events.Publish(new ClientHintRuleAppliedEvent(context.ExchangeId, context.Scheme, path, choice.RuleNumber, choice.Field, choice.Value, choice.File));

        return choice.RuleNumber == 0 ? path : choice.File.StartsWith('/') ? choice.File : "/" + choice.File;
    }

    // The path of an origin-form target, or of an absolute-form one (RFC 9112, section 3.2.2),
    // without its query. An absolute-form target with no path is "/".
    internal static string RequestPath(string requestTarget)
    {
        var path = requestTarget;
        if (requestTarget.StartsWith(AbsoluteFormPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var pathStart = requestTarget.IndexOfAny(['/', '?'], AbsoluteFormPrefix.Length);
            path = pathStart >= 0 && requestTarget[pathStart] == '/' ? requestTarget[pathStart..] : "/";
        }

        var query = path.IndexOf('?', StringComparison.Ordinal);

        return query < 0 ? path : path[..query];
    }

    // A file whose status cannot be read is answered as one that does not exist (ADR-0023):
    // the exception's text goes to the log only, never to the client (ADR-0006, section 3).
    private (ContentFileStatus? Status, string WhyNotFound) LookUpFileStatus(ContentPathMapping mapping)
    {
        try
        {
            var status = contentStore.GetFileStatus(mapping);

            return (status, WhyNotFound(mapping));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            context.Log.Note($"{mapping.Location} could not be read ({failure.GetType().Name}: {failure.Message})");

            return (null, "its content-store file could not be read");
        }
    }

    private static string WhyNotFound(ContentPathMapping mapping) => mapping switch
    {
        { IsMapped: false } => $"the path was refused ({mapping.Refusal})",
        { EntryKind: ContentEntryKind.Directory } => $"{mapping.Location} is a directory",
        _ => $"nothing exists at {mapping.Location}",
    };

    // What the authentication session is shown of a request: never its body (ADR-0032, section 6).
    // Over HTTP/2 and HTTP/3 the host is the :authority, never a field, and upstream curl signs it
    // as `host` (ADR-0043 amendment, BL-1547), so the session is handed one when none was received.
    private HttpAuthenticationRequest AuthenticationRequest(HttpRequest request) => new(
        request.Method,
        request.Target,
        IsWrite(request.Method),
        FieldsWithHost(request));

    // Every method but GET and HEAD is a write to the login rule; with WebDAV on, OPTIONS and PROPFIND are reads (ADR-0213 decision 3).
    private bool IsWrite(string method) =>
        method is not ("GET" or "HEAD") && !(webDav is not null && method is "OPTIONS" or "PROPFIND");

    private static KeyValuePair<string, string>[] FieldsWithHost(HttpRequest request)
    {
        var fields = request.Fields.ToList();

        if (request.Authority is not null
            && !fields.Exists(field => string.Equals(field.Key, "host", StringComparison.OrdinalIgnoreCase)))
        {
            fields.Add(new KeyValuePair<string, string>("host", request.Authority));
        }

        return fields.ToArray();
    }

    // A 401 keeps the connection as a 404 does, because NTLM and Negotiate need the same
    // connection; one whose request announced a body, which is never read, and every 403
    // are refusals (ADR-0032, section 4). The note never repeats the Authorization field.
    private HttpAnswer RefuseLogin(HttpRequest request, HttpAuthenticationOutcome outcome, IReadOnlyList<string> challenges)
    {
        if (outcome == HttpAuthenticationOutcome.Forbidden)
        {
            return Refuse(request, HttpStatus.Forbidden, null, challenges, $"{request.Method} {request.Target}: the authentication policy forbade the request");
        }

        if (request.Body.IsAnnounced)
        {
            return Refuse(request, HttpStatus.Unauthorized, null, challenges, $"{request.Method} {request.Target}: a login is needed, and the body announced was not read");
        }

        context.Log.Note($"{request.Method} {request.Target}: 401, a login is needed");

        return NonRefusalErrorAnswer(request, HttpStatus.Unauthorized, challenges);
    }

    // A declared body past the upload limit is refused before method dispatch (ADR-0019) and
    // before any body byte is read, so Expect: 100-continue gets the 413 in place of
    // 100 Continue; null when it is within the limit.
    private HttpAnswer? RefuseUploadPastLimit(HttpRequest request, IReadOnlyList<string> challenges)
    {
        var maxUploadBytes = context.Limits.MaxUploadBytes;

        return request.Body.AnnouncedLength is { } length && maxUploadBytes != 0 && length > maxUploadBytes
            ? RefuseTooLarge(request, challenges, $"the {length}-byte body is past the upload limit of {maxUploadBytes} bytes")
            : null;
    }

    private HttpAnswer RefuseBody(HttpRequest request, HttpRequestBodyDiscardOutcome bodyOutcome, IReadOnlyList<string> challenges) =>
        request.Body is ReceivedBytesCutBody { WasCut: true } or UploadRecordingBody { WasCutByFault: true }
            ? DroppedAnswer
            : RefuseBodyOutcome(request, bodyOutcome, challenges);

    private HttpAnswer RefuseBodyOutcome(HttpRequest request, HttpRequestBodyDiscardOutcome bodyOutcome, IReadOnlyList<string> challenges) =>
        bodyOutcome == HttpRequestBodyDiscardOutcome.TooLarge
            ? RefuseTooLarge(request, challenges, $"the chunked body went past the upload limit of {context.Limits.MaxUploadBytes} bytes")
            : Refuse(request, HttpStatus.BadRequest, null, challenges, $"{request.Method} {request.Target}: the body was malformed or ended early");

    private HttpAnswer RefuseMethod(HttpRequest request, IReadOnlyList<string> challenges)
    {
        var isKnown = MethodsRefusedWithAllow.Contains(request.Method, StringComparer.Ordinal);
        var status = isKnown ? HttpStatus.MethodNotAllowed : HttpStatus.NotImplemented;

        var allow = webDav is not null ? WebDavAllow : contentStore.ExposureOptions.AllowUploads ? AllowedMethodsWithUploads : AllowedMethods;

        return Refuse(request, status, isKnown ? allow : null, challenges, $"{request.Method} {request.Target}: the method is not served");
    }

    // A size limit's refusal (ADR-0006, section 5): it asks for the write deadline, which HTTP/1.x
    // gives every refusal and HTTP/2 only an answer that asks (amendment 7). A fault rule's chosen
    // 413 is no limit's refusal and does not come through here.
    private HttpAnswer RefuseTooLarge(HttpRequest request, IReadOnlyList<string> challenges, string why) =>
        Refuse(request, HttpStatus.ContentTooLarge, null, challenges, $"{request.Method} {request.Target}: {why}") with { AsksForWriteDeadline = true };

    private HttpAnswer Refuse(HttpRequest request, HttpStatus status, string? allow, IReadOnlyList<string> challenges, string note)
    {
        context.Log.Note($"{note}; answered {status.Code} and closed.");

        return new HttpAnswer(status, ErrorTextAnswerFields(status, allow, challenges), ErrorTextBody(request, status), IsRefusal: true, LeavesRequestBodyUnread: false);
    }

    // A 4xx or 5xx with ADR-0186's text that is not marked a refusal; an announced body is left unread.
    private HttpAnswer NonRefusalErrorAnswer(HttpRequest request, HttpStatus status, IReadOnlyList<string> challenges) =>
        new(status, ErrorTextAnswerFields(status, null, challenges), ErrorTextBody(request, status), IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);

    // Date, Server, Allow when given, the text's Content-Type and Content-Length, then the challenges.
    private List<KeyValuePair<string, string>> ErrorTextAnswerFields(HttpStatus status, string? allow, IReadOnlyList<string> challenges)
    {
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
        ];
        if (allow is not null)
        {
            fields.Add(new("Allow", allow));
        }

        fields.AddRange(HttpErrorText.FieldsOf(status));

        return AddChallenges(fields, challenges);
    }

    // Every caller passes a 4xx or 5xx, which carries ADR-0186's fixed text (none after a HEAD's head).
    private static HttpAnswerBody ErrorTextBody(HttpRequest request, HttpStatus status) =>
        HttpErrorText.BodyOf(status, request.Method == "HEAD");

    // A file is answered 200 with its length; a GET carries its bytes, a HEAD none. A GET whose
    // Range selects bytes is answered 206 with them - several ranges as multipart/byteranges - or
    // 416 when they are all past the end (ADR-0133, decision 1 and Amendment 1).
    private HttpAnswer FileAnswer(HttpRequest request, ContentPathMapping mapping, ContentFileStatus status, IReadOnlyList<string> challenges)
    {
        var now = Now();
        var lastModified = FormatHttpDate(status.LastModifiedUtc < now ? status.LastModifiedUtc : now);
        var lastModifiedUtc = status.LastModifiedUtc < now ? status.LastModifiedUtc : now;
        var eTag = status.StrongETag();
        if (ConditionAnswer(request, lastModifiedUtc, eTag, challenges) is { } conditionAnswer)
        {
            return conditionAnswer;
        }

        var ranges = request.Method == "GET" ? SelectedRanges(request, lastModified, eTag, status.Length) : null;
        if (ranges is { Count: 0 })
        {
            context.Log.Note($"{request.Method} {request.Target}: 416, the range is past the end of the {status.Length}-byte {mapping.Location}");

            return RangeNotSatisfiableAnswer(request, status.Length, challenges);
        }

        return ServedFileAnswer(request, mapping, now, lastModified, eTag, ranges, status.Length, challenges);
    }

    // The 200 or 206 for a file: the ranges selected, or the whole file.
    private HttpAnswer ServedFileAnswer(HttpRequest request, ContentPathMapping mapping, DateTimeOffset now, string lastModified, string eTag, IReadOnlyList<ContentByteRange>? ranges, long fileLength, IReadOnlyList<string> challenges)
    {
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(now)),
            new("Server", HttpResponseHead.ServerName),
            new("ETag", eTag),
            new("Last-Modified", lastModified),
        ];
        var mediaType = ContentMediaTypes.Of(mapping.Location!);
        if (ranges is { Count: > 1 })
        {
            return ByteRangesAnswer(request, HttpByteRangesBody.Of(contentStore, mapping, mediaType, ranges), fields, challenges);
        }

        var range = ranges?[0];
        var servedRange = range ?? ContentByteRange.WholeFile(fileLength);
        fields.Add(new("Content-Type", mediaType));
        if (range is not null)
        {
            fields.Add(new("Content-Range", FormattableString.Invariant($"bytes {range.FirstByte}-{range.LastByte}/{range.FileLength}")));
        }

        fields.Add(new("Content-Length", servedRange.ByteCount.ToString(CultureInfo.InvariantCulture)));
        HttpAnswerBody body = request.Method == "GET"
            ? new HttpAnswerBody.ContentFile(contentStore, mapping, servedRange)
            : HttpAnswerBody.None;
        var answerStatus = range is null ? HttpStatus.Ok : PartialContent;
        context.Log.Note($"{request.Method} {request.Target}: {answerStatus.Code}, {servedRange.ByteCount} bytes of {mapping.Location}");

        var headSource = request.Method == "HEAD" ? new HttpAnswerBody.ContentFile(contentStore, mapping, servedRange) : null;

        return new HttpAnswer(answerStatus, AddChallenges(fields, challenges), body, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced, HeadSource: headSource);
    }

    // The range a GET's Range asks for, when its If-Range (if any) is sent once and is the
    // Last-Modified the answer carries, character for character, or the strong ETag it carries; a
    // weak or other tag, or an If-Range sent twice, gets the whole file (RFC 9110, section 13.1.5;
    // ADR-0184, decision 6; ADR-0133, Amendment 2).
    private static IReadOnlyList<ContentByteRange>? SelectedRanges(HttpRequest request, string lastModified, string eTag, long fileLength)
    {
        var isConditional = request.Fields.Any(field => string.Equals(field.Key, "If-Range", StringComparison.OrdinalIgnoreCase));
        if (isConditional && FieldValue(request, "If-Range")?.Trim(' ', '\t') is var validator && validator != lastModified && validator != eTag)
        {
            return null;
        }

        return HttpRangeSelection.Select(FieldValue(request, "Range"), fileLength);
    }

    // Several ranges: 206 with a multipart/byteranges body, the file's own media type moved into
    // each part (RFC 9110, section 14.6; ADR-0133, Amendment 1).
    private HttpAnswer ByteRangesAnswer(HttpRequest request, HttpAnswerBody.ContentFileParts body, List<KeyValuePair<string, string>> fields, IReadOnlyList<string> challenges)
    {
        fields.Add(new("Content-Type", HttpByteRangesBody.ContentType));
        fields.Add(new("Content-Length", body.Length.ToString(CultureInfo.InvariantCulture)));
        context.Log.Note($"{request.Method} {request.Target}: 206, {body.Parts.Count} ranges, {body.FileByteCount} bytes of {body.Mapping.Location}");

        return new HttpAnswer(PartialContent, AddChallenges(fields, challenges), body, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    // The value of a field sent once; a field sent more than once is not one the server reads.
    private static string? FieldValue(HttpRequest request, string name)
    {
        var values = request.Fields.Where(field => string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase)).Select(field => field.Value).ToList();

        return values.Count == 1 ? values[0] : null;
    }

    private HttpAnswer RangeNotSatisfiableAnswer(HttpRequest request, long fileLength, IReadOnlyList<string> challenges)
    {
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Range", FormattableString.Invariant($"bytes */{fileLength}")),
            .. HttpErrorText.FieldsOf(RangeNotSatisfiable),
        ];

        return new HttpAnswer(RangeNotSatisfiable, AddChallenges(fields, challenges), HttpErrorText.BodyOf(RangeNotSatisfiable, isHead: false), IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    // One WWW-Authenticate field per value the authentication session gave, after
    // Content-Length (ADR-0032, section 6).
    private static List<KeyValuePair<string, string>> AddChallenges(List<KeyValuePair<string, string>> fields, IReadOnlyList<string> challenges)
    {
        fields.AddRange(challenges.Select(challenge => new KeyValuePair<string, string>("WWW-Authenticate", challenge)));

        return fields;
    }

    private DateTimeOffset Now() => context.TimeProvider.GetUtcNow();

    // IMF-fixdate (RFC 9110, section 5.6.7): "r" is exactly that format, in UTC.
    private static string FormatHttpDate(DateTimeOffset time) => time.ToUniversalTime().ToString("r", CultureInfo.InvariantCulture);
}
