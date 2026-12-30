using System.Security.Cryptography;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer stores a <c>PUT</c> under <c>--allow-uploads</c> (ADR-0133, decision 2).
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private static readonly HttpStatus Created = new(201, "Created");

    private static readonly HttpStatus NoContent = new(204, "No Content");

    private static readonly HttpStatus Conflict = new(409, "Conflict");

    private static readonly ContentUploadOpening ReplacingUpload = new(StartsFromExistingBytes: false, CreatesMissingFile: true, RefusesExistingFile: false);

    private static readonly ContentUploadOpening PatchingUpload = new(StartsFromExistingBytes: true, CreatesMissingFile: true, RefusesExistingFile: false);

    // A PUT is an upload the server serves only under --allow-uploads; otherwise it is the 405
    // every unserved method is.
    private bool IsServedUpload(HttpRequest request) =>
        request.Method == "PUT" && contentStore.ExposureOptions.AllowUploads;

    // The body goes into an upload session beside the target, which is committed only once all
    // of it has arrived and any login bound to it accepts it; anything else disposes the session
    // uncommitted, so the file the PUT would replace stands. With no session and no body check
    // the body is never read. A Content-Range patches a copy of the file there, at its offset
    // (ADR-0133, amendment 3); one that cannot is refused, the file unchanged.
    private async Task<HttpAnswer> AnswerPutAsync(HttpRequest request, ContentCaller caller, IHttpRequestBodyCheck? bodyCheck, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (!request.Body.IsReadable)
        {
            return Refuse(request, HttpStatus.BadRequest, null, challenges, $"{request.Method} {request.Target}: the body's framing is not one the server reads");
        }

        var mapping = contentStore.MapRequestPathForCaller(RequestPath(request.Target), caller);
        var replaces = mapping.IsMapped && contentStore.GetEntryKind(mapping) == ContentEntryKind.File;
        if (await RefuseLockedPutAsync(request, caller, mapping, replaces, bodyCheck, challenges, cancellationToken) is { } lockRefusal)
        {
            return lockRefusal;
        }

        var target = await OpenPutTargetAsync(request, mapping, replaces, caller, cancellationToken);
        var opening = target.Opening;
        if (opening.Session is null && bodyCheck is null)
        {
            return UploadNotOpened(request, opening.Result, challenges, request.Body.IsAnnounced);
        }

        await using (opening.Session)
        {
            return target.IsRangeUnappliable && bodyCheck is null
                ? RefuseContentRange(request, challenges)
                : await ReceiveUploadAsync(request, target, bodyCheck, challenges, cancellationToken);
        }
    }

    // The upload opened for the PUT: an empty one, or, under a Content-Range, a copy of the
    // file there to patch.
    private async Task<PutTarget> OpenPutTargetAsync(HttpRequest request, ContentPathMapping mapping, bool replaces, ContentCaller caller, CancellationToken cancellationToken)
    {
        var range = HttpPutContentRange.Of(request);
        var opening = mapping.IsMapped
            ? await contentStore.OpenUploadAsync(mapping, range is null ? ReplacingUpload : PatchingUpload, cancellationToken)
            : new ContentUploadOpeningOutcome(ContentUploadOpeningResult.NotPermitted, null);
        var isRangeUnappliable = range is not null && opening.Session is { } session && !range.CanPatch(session.Length);

        return new PutTarget(mapping, opening, replaces, caller, range, isRangeUnappliable);
    }

    private async Task<HttpAnswer> ReceiveUploadAsync(HttpRequest request, PutTarget target, IHttpRequestBodyCheck? bodyCheck, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        using var bodyHash = bodyCheck is null ? null : IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var sink = new HttpUploadStream(target.IsRangeUnappliable ? null : target.Opening.Session, bodyHash, target.Range?.First ?? 0);
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(sink, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            if (bodyCheck is not null)
            {
                await bodyCheck.AbandonAsync(cancellationToken);
            }

            return RefuseBody(request, bodyOutcome, challenges);
        }

        if (bodyCheck is null)
        {
            return await StoreUploadAsync(request, target, sink, challenges, cancellationToken);
        }

        var verdict = await JudgeBodyLoginAsync(bodyCheck, bodyHash!.GetHashAndReset(), cancellationToken);

        var chosen = await RefuseUploadLoginAsync(request, verdict, cancellationToken);

        return chosen.Answer ?? CutShort(chosen, await StoreUploadAsync(request, target, sink, verdict.WwwAuthenticateValues, cancellationToken));
    }

    // The verdict on a login bound to the upload's body: refused or challenged, or, the login
    // proven only now, a fault rule's chosen error, which leaves the upload uncommitted
    // (ADR-0134 decision 1); no answer when the upload is to be stored.
    private async Task<ChosenError> RefuseUploadLoginAsync(HttpRequest request, HttpAuthenticationVerdict verdict, CancellationToken cancellationToken)
    {
        if (verdict.CheckedLogin is not null)
        {
            context.Log.Note(verdict.CheckedLogin.Note);
        }

        return verdict.Outcome != HttpAuthenticationOutcome.Proceed
            ? new ChosenError(RefuseLogin(request, verdict.Outcome, verdict.WwwAuthenticateValues), request)
            : await AnswerChosenErrorAsync(request, verdict.AccountName, verdict.WwwAuthenticateValues, cancellationToken);
    }

    private async Task<HttpAnswer> StoreUploadAsync(HttpRequest request, PutTarget target, HttpUploadStream sink, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (target.Opening.Session is not { } session)
        {
            return UploadNotOpened(request, target.Opening.Result, challenges, leavesBodyUnread: false);
        }

        var isTooLarge = sink.IsTooLarge;
        if (IsRangeUnfilled(target, sink))
        {
            return RefuseContentRange(request, challenges);
        }

        if (!isTooLarge && FailedPutPrecondition(request, target.Mapping, challenges) is { } preconditionAnswer)
        {
            return preconditionAnswer;
        }

        var committed = isTooLarge ? ContentUploadResult.TooLarge : await CommitUploadAsync(session, target.Range, cancellationToken);
        if (committed == ContentUploadResult.TooLarge && session.WasRefusedAsOutOfSpace)
        {
            return Refuse(request, InsufficientStorage, null, challenges, $"{request.Method} {request.Target}: the upload was refused by the fault rule {target.Caller.RefusedByFaultRuleId} (out-of-space)");
        }

        if (committed == ContentUploadResult.TooLarge)
        {
            return RefuseTooLarge(request, challenges, $"the body went past the upload limit of {contentStore.ExposureOptions.MaxUploadBytes} bytes");
        }

        if (committed != ContentUploadResult.Written)
        {
            return UploadNotOpened(request, ContentUploadOpeningResult.NotPermitted, challenges, leavesBodyUnread: false);
        }

        return CommittedUploadAnswer(request, target, session.Length, challenges);
    }

    // Whether the range could not be applied, or the body did not hold just the bytes it names.
    private static bool IsRangeUnfilled(PutTarget target, HttpUploadStream sink) =>
        !sink.IsTooLarge && target.Range is { } range && (target.IsRangeUnappliable || sink.ReceivedLength != range.ByteCount);

    // A range that ends the file leaves nothing stored after it.
    private static async Task<ContentUploadResult> CommitUploadAsync(ContentUploadSession session, HttpPutContentRange? range, CancellationToken cancellationToken)
    {
        if (range is { EndsTheFile: true })
        {
            await session.SetLengthAsync(range.Last + 1);
        }

        return await session.CommitAsync(cancellationToken);
    }

    private HttpAnswer RefuseContentRange(HttpRequest request, IReadOnlyList<string> challenges) =>
        Refuse(request, HttpStatus.BadRequest, null, challenges, $"{request.Method} {request.Target}: the Content-Range cannot be applied, and the file is unchanged");

    // The 201 or 204 for an upload that was written.
    private HttpAnswer CommittedUploadAnswer(HttpRequest request, PutTarget target, long storedLength, IReadOnlyList<string> challenges)
    {
        var status = target.Replaces ? NoContent : Created;
        context.Log.Note($"{request.Method} {request.Target}: {status.Code}, {storedLength} bytes stored at {target.Mapping.Location}");
        List<KeyValuePair<string, string>> fields = [new("Date", FormatHttpDate(Now())), new("Server", HttpResponseHead.ServerName)];
        if (LookUpFileStatus(target.Mapping).Status is { } storedStatus)
        {
            fields.Add(new("ETag", storedStatus.StrongETag()));
        }

        if (!target.Replaces)
        {
            fields.Add(new("Content-Length", "0"));
        }

        return new HttpAnswer(status, AddChallenges(fields, challenges), HttpAnswerBody.None, IsRefusal: false, LeavesRequestBodyUnread: false);
    }

    // The 412 of a PUT whose If-Match, If-Unmodified-Since or If-None-Match the file there does not
    // meet (ADR-0184, decision 7); null when the upload is to be stored. If-Match fails when no file
    // is there; If-None-Match fails on any listed tag the file has, weak ones included; a missing
    // file meets every other condition, and If-Modified-Since is ignored.
    private HttpAnswer? FailedPutPrecondition(HttpRequest request, ContentPathMapping mapping, IReadOnlyList<string> challenges)
    {
        var status = LookUpFileStatus(mapping).Status;
        var failed = status is null
            ? EntityTagsOf(request, "If-Match") is not null
            : IsPreconditionUnmet(request, ModificationSecond(status.LastModifiedUtc), status.StrongETag())
                || (EntityTagsOf(request, "If-None-Match") is { } ifNoneMatch && TagListMatches(ifNoneMatch, status.StrongETag(), isStrong: false));
        if (!failed)
        {
            return null;
        }

        context.Log.Note($"{request.Method} {request.Target}: 412, the file does not meet the request's If-Match, If-Unmodified-Since or If-None-Match");

        return NonRefusalErrorAnswer(request, PreconditionFailed, challenges);
    }

    // A location that is missing its directory, or is a directory, conflicts with the PUT
    // (409); any other the store does not permit - hidden, refused, a read-only file, a share the
    // caller may not write - is forbidden (403). Neither is a refusal: the connection stays as a
    // 404 keeps it.
    private HttpAnswer UploadNotOpened(HttpRequest request, ContentUploadOpeningResult result, IReadOnlyList<string> challenges, bool leavesBodyUnread)
    {
        var status = result is ContentUploadOpeningResult.NoSuchDirectory or ContentUploadOpeningResult.IsADirectory ? Conflict : HttpStatus.Forbidden;
        context.Log.Note($"{request.Method} {request.Target}: {status.Code}, the upload could not be opened ({result})");

        return new HttpAnswer(status, ErrorTextAnswerFields(status, null, challenges), ErrorTextBody(request, status), IsRefusal: false, LeavesRequestBodyUnread: leavesBodyUnread);
    }

    // Where a PUT's body goes: the mapped location, the upload opened there, and whether a file
    // was already there for it to replace, its Content-Range, and whether that cannot patch it.
    private sealed record PutTarget(ContentPathMapping Mapping, ContentUploadOpeningOutcome Opening, bool Replaces, ContentCaller Caller, HttpPutContentRange? Range, bool IsRangeUnappliable);
}
