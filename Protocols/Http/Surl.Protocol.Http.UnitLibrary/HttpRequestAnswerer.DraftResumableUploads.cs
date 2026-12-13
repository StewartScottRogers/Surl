using System.Globalization;
using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer serves the IETF resumable-upload draft at interop version 6, which is
/// draft-ietf-httpbis-resumable-upload-05 (ADR-0221 decisions 3 and 6, as BL-2725 amends them): creation by <c>PUT</c> or
/// <c>POST</c> with <c>Upload-Complete: ?0</c> (section 4), offset retrieval by <c>HEAD</c> (section 5), append by
/// <c>PATCH</c> of <c>application/partial-upload</c> (section 6) and cancellation by <c>DELETE</c> (section 7). The upload
/// book, the staging limits, the expiry and the way a finished file reaches the content store are the tus code's.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private const string PartialUploadContentType = "application/partial-upload";

    private const string DraftInteropVersion = "6";

    private const string MismatchingOffsetProblemType = "https://iana.org/assignments/http-problem-types#mismatching-upload-offset";

    private static readonly HttpStatus UploadResumptionSupported = new(104, "Upload Resumption Supported");

    // PUT or POST carrying Upload-Complete: null (so the request is answered as it always was) for a complete upload,
    // otherwise the new upload's answer.
    private async Task<HttpAnswer?> AnswerDraftCreationAsync(HttpRequest request, string path, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var complete = FieldValue(request, "Upload-Complete");
        if (FieldValue(request, "Tus-Resumable") is not null)
        {
            return TusAnswer(request, HttpStatus.BadRequest, challenges, "Tus-Resumable and Upload-Complete select different protocols");
        }

        if (complete == "?1")
        {
            return request.Method == "PUT" ? await AnswerOptimisticPutAsync(request, path, caller, challenges, cancellationToken) : null;
        }

        return complete == "?0"
            ? await CreateDraftUploadAsync(request, path, caller, challenges, cancellationToken)
            : DraftAnswer(request, HttpStatus.BadRequest, challenges, "Upload-Complete is a boolean, ?0 or ?1");
    }

    // Section 17.1, optimistic upload creation: a PUT that says Upload-Complete: ?1 is stored as a PUT is and answered as one, but
    // its body is recorded as it arrives. Read to its end, the body leaves nothing behind; cut part way (a dropped connection, a
    // malformed body, an after-received-bytes fault), the bytes that arrived stay as an incomplete upload that a HEAD reports and
    // a PATCH resumes (section 4: the server SHOULD append as much of the content as it can).
    private async Task<HttpAnswer> AnswerOptimisticPutAsync(HttpRequest request, string path, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var recording = new UploadRecordingBody(request.Body, (int)Math.Min(resumableUploads!.StagedByteLimit, int.MaxValue - 1) + 1);
        var answer = await AnswerPutAsync(request with { Body = recording }, caller, null, challenges, cancellationToken);
        if (recording.Outcome is HttpRequestBodyDiscardOutcome.Incomplete && !recording.IsTruncated)
        {
            RecordCutUpload(request, path, recording.Received);
        }

        return answer;
    }

    private void RecordCutUpload(HttpRequest request, string path, byte[] received)
    {
        var lengthField = FieldValue(request, "Upload-Length");
        var length = long.TryParse(lengthField, NumberStyles.None, CultureInfo.InvariantCulture, out var declared) ? declared : ResumableUploadState.UnknownLength;
        var now = Now();
        var state = resumableUploads!.Create(NewUploadId(), path, length, null, now, ResumableUploadState.DraftProtocol);
        if (state is null)
        {
            return;
        }

        PublishUploadChange("created", state.Url, 0);
        if (received.Length == 0)
        {
            return;
        }

        if (resumableUploads.Append(state.Id, 0, received, now, ResumableCompletion.Incomplete).Outcome != ResumableAppendOutcome.Appended)
        {
            resumableUploads.Remove(state.Id);
            PublishUploadChange("cancelled", state.Url, null);

            return;
        }

        context.Log.Note($"{request.Method} {request.Target}: the body was cut after {received.Length} bytes, kept as upload {state.Id}");
        PublishUploadChange("appended", state.Url, received.Length);
    }

    private async Task<HttpAnswer> CreateDraftUploadAsync(HttpRequest request, string path, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var lengthField = FieldValue(request, "Upload-Length");
        var length = lengthField is null ? ResumableUploadState.UnknownLength : long.TryParse(lengthField, NumberStyles.None, CultureInfo.InvariantCulture, out var declared) ? declared : -2;
        var maxBytes = context.Limits.MaxUploadBytes;
        if (length == -2 || path.EndsWith('/'))
        {
            return DraftAnswer(request, HttpStatus.BadRequest, challenges, "a creation needs a numeric Upload-Length, when it has one, and a path that names a file");
        }

        if (maxBytes != 0 && length > maxBytes)
        {
            return DraftAnswer(request, HttpStatus.ContentTooLarge, challenges, $"the {length}-byte upload is past the limit of {maxBytes} bytes");
        }

        if (await DestinationRefusalAsync(request, path, caller, challenges) is { } refusal)
        {
            return DraftOf(refusal);
        }

        return await StartDraftUploadAsync(request, path, length, caller, challenges, cancellationToken);
    }

    // The creation body, if any, is the upload's first bytes; they are staged before the answer says where the upload is.
    private async Task<HttpAnswer> StartDraftUploadAsync(HttpRequest request, string path, long length, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        await using var capture = new CappedCaptureStream((int)Math.Min(resumableUploads!.StagedByteLimit, int.MaxValue - 1) + 1);
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(capture, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var maxBytes = context.Limits.MaxUploadBytes;
        if (maxBytes != 0 && capture.Length > maxBytes)
        {
            return DraftAnswer(request, HttpStatus.ContentTooLarge, challenges, $"the body is past the limit of {maxBytes} bytes");
        }

        var now = Now();
        var state = resumableUploads.Create(NewUploadId(), path, length, null, now, ResumableUploadState.DraftProtocol);
        if (state is null)
        {
            return DraftAnswer(request, InsufficientStorage, challenges, $"{ResumableUploads.MaxUploads} uploads are in progress");
        }

        PublishUploadChange("created", state.Url, 0);

        return StageCreationBody(request, state, capture.Content(), challenges);
    }

    private HttpAnswer StageCreationBody(HttpRequest request, ResumableUploadState state, byte[] body, IReadOnlyList<string> challenges)
    {
        if (body.Length == 0)
        {
            return DraftCreatedAnswer(request, state, challenges);
        }

        var appended = resumableUploads!.Append(state.Id, 0, body, Now(), ResumableCompletion.Incomplete);
        if (appended.Outcome != ResumableAppendOutcome.Appended)
        {
            resumableUploads.Remove(state.Id);
            PublishUploadChange("cancelled", state.Url, null);

            return DraftAppendRefusal(request, appended, challenges);
        }

        PublishUploadChange("appended", state.Url, body.Length);

        return DraftCreatedAnswer(request, appended.State!, challenges);
    }

    // 201 with where the upload is and how far it has got (section 4); the 104 goes first when the client named interop version 6.
    private HttpAnswer DraftCreatedAnswer(HttpRequest request, ResumableUploadState state, IReadOnlyList<string> challenges)
    {
        List<KeyValuePair<string, string>> extra =
        [
            new("Location", state.Url),
            new("Upload-Offset", Digits(state.Offset)),
            new("Upload-Complete", "?0"),
            new("Upload-Limit", UploadLimitValue(state.ExpiresAt)),
            new("Content-Length", "0"),
        ];
        if (state.Length != ResumableUploadState.UnknownLength)
        {
            extra.Add(new("Upload-Length", Digits(state.Length)));
        }

        var answer = DraftAnswer(request, Created, challenges, $"upload {state.Id} created for {state.DestinationPath}", [.. extra]);

        return FieldValue(request, "Upload-Draft-Interop-Version") == DraftInteropVersion
            ? answer with { InterimResponses = [UploadResumptionSupportedFor(state)] }
            : answer;
    }

    // Section 4: the first 104 sets Location; section 4.2: it names the interop version.
    private HttpInterimResponse UploadResumptionSupportedFor(ResumableUploadState state) =>
        new(UploadResumptionSupported,
        [
            new("Location", state.Url),
            new("Upload-Draft-Interop-Version", DraftInteropVersion),
            new("Upload-Limit", UploadLimitValue(state.ExpiresAt)),
        ]);

    // Section 8.2: a Dictionary of what the server limits; expires is the seconds left.
    private string UploadLimitValue(DateTimeOffset expiresAt)
    {
        var seconds = (long)Math.Ceiling(Math.Max(0, (expiresAt - Now()).TotalSeconds));
        var maxBytes = context.Limits.MaxUploadBytes;

        return maxBytes == 0
            ? $"min-size=0, expires={Digits(seconds)}"
            : $"min-size=0, max-size={Digits(maxBytes)}, expires={Digits(seconds)}";
    }

    // HEAD, PATCH and DELETE of an upload url the draft owns, or of one that does not exist and names no tus version.
    private async Task<HttpAnswer> AnswerDraftUploadUrlAsync(HttpRequest request, string id, ResumableUploadState? upload, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (FieldValue(request, "Tus-Resumable") is not null)
        {
            return TusAnswer(request, HttpStatus.BadRequest, challenges, "an upload of the IETF draft is not read with Tus-Resumable");
        }

        return request.Method switch
        {
            "HEAD" => AnswerDraftHead(request, upload, challenges),
            "DELETE" => AnswerDraftDelete(request, id, challenges),
            _ => await AppendToDraftUploadAsync(request, id, upload, caller, challenges, cancellationToken),
        };
    }

    private HttpAnswer AnswerDraftHead(HttpRequest request, ResumableUploadState? upload, IReadOnlyList<string> challenges)
    {
        if (CarriesDraftUploadFields(request, includeLength: true))
        {
            return DraftAnswer(request, HttpStatus.BadRequest, challenges, "an offset retrieval carries no Upload-Offset, Upload-Complete or Upload-Length");
        }

        if (upload is null)
        {
            return DraftAnswer(request, HttpStatus.NotFound, challenges, "no such upload");
        }

        List<KeyValuePair<string, string>> extra =
        [
            new("Upload-Offset", Digits(upload.Offset)),
            new("Upload-Complete", "?0"),
            new("Upload-Limit", UploadLimitValue(upload.ExpiresAt)),
            new("Cache-Control", "no-store"),
        ];
        if (upload.Length != ResumableUploadState.UnknownLength)
        {
            extra.Add(new("Upload-Length", Digits(upload.Length)));
        }

        return DraftAnswer(request, NoContent, challenges, $"upload {upload.Id} is at {upload.Offset}", [.. extra]);
    }

    private HttpAnswer AnswerDraftDelete(HttpRequest request, string id, IReadOnlyList<string> challenges)
    {
        if (CarriesDraftUploadFields(request, includeLength: false))
        {
            return DraftAnswer(request, HttpStatus.BadRequest, challenges, "a cancellation carries no Upload-Offset or Upload-Complete");
        }

        if (!resumableUploads!.Remove(id))
        {
            return DraftAnswer(request, HttpStatus.NotFound, challenges, "no such upload");
        }

        PublishUploadChange("cancelled", ResumableUploadState.UrlPrefix + id, null);

        return DraftAnswer(request, NoContent, challenges, $"upload {id} cancelled by the client");
    }

    private static bool CarriesDraftUploadFields(HttpRequest request, bool includeLength) =>
        FieldValue(request, "Upload-Offset") is not null
        || FieldValue(request, "Upload-Complete") is not null
        || (includeLength && FieldValue(request, "Upload-Length") is not null);

    // PATCH (section 6): the bytes that arrive are kept even when the body is cut short, so a HEAD says where to go on from.
    private async Task<HttpAnswer> AppendToDraftUploadAsync(HttpRequest request, string id, ResumableUploadState? upload, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (upload is null)
        {
            return DraftAnswer(request, HttpStatus.NotFound, challenges, "no such upload");
        }

        if (!string.Equals(FieldValue(request, "Content-Type")?.Split(';')[0].Trim(), PartialUploadContentType, StringComparison.OrdinalIgnoreCase))
        {
            return DraftAnswer(request, UnsupportedMediaType, challenges, $"a PATCH is {PartialUploadContentType}");
        }

        var completeField = FieldValue(request, "Upload-Complete");
        if (!long.TryParse(FieldValue(request, "Upload-Offset"), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) || completeField is not ("?0" or "?1") || !request.Body.IsReadable)
        {
            return DraftAnswer(request, HttpStatus.BadRequest, challenges, "a PATCH needs a numeric Upload-Offset, Upload-Complete ?0 or ?1 and a readable body");
        }

        await using var capture = new CappedCaptureStream((int)(resumableUploads!.RoomFor(id) + 1));
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(capture, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome == HttpRequestBodyDiscardOutcome.TooLarge)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var answer = await AnswerDraftAppendAsync(request, id, offset, capture, completeField == "?1", caller, challenges);

        return bodyOutcome == HttpRequestBodyDiscardOutcome.Discarded ? answer : RefuseBody(request, bodyOutcome, challenges);
    }

    private async Task<HttpAnswer> AnswerDraftAppendAsync(HttpRequest request, string id, long offset, CappedCaptureStream capture, bool completes, ContentCaller caller, IReadOnlyList<string> challenges)
    {
        var maxBytes = context.Limits.MaxUploadBytes;
        if (maxBytes != 0 && offset + capture.Length > maxBytes)
        {
            return DraftAnswer(request, HttpStatus.ContentTooLarge, challenges, $"upload {id} would pass the limit of {maxBytes} bytes");
        }

        var appended = resumableUploads!.Append(id, offset, capture.Content(), Now(), completes ? ResumableCompletion.Complete : ResumableCompletion.Incomplete);
        if (appended.Outcome is not (ResumableAppendOutcome.Appended or ResumableAppendOutcome.Completed))
        {
            return DraftAppendRefusal(request, appended, challenges);
        }

        var state = appended.State!;
        PublishUploadChange("appended", state.Url, (int)capture.Length);
        if (appended.Outcome == ResumableAppendOutcome.Completed && await CompleteUploadAsync(request, state, appended.CompletedBytes!, caller, challenges) is { } failure)
        {
            return DraftOf(failure);
        }

        return DraftAnswer(request, Created, challenges, $"upload {id} is at {state.Offset}", new("Upload-Offset", Digits(state.Offset)), new("Upload-Complete", completes ? "?1" : "?0"), new("Upload-Limit", UploadLimitValue(state.ExpiresAt)), new("Content-Length", "0"));
    }

    // Section 6: 409 with the real offset and the mismatching-upload-offset problem; 400 for a body past the length or a wrong completion claim.
    private HttpAnswer DraftAppendRefusal(HttpRequest request, ResumableAppendResult appended, IReadOnlyList<string> challenges)
    {
        var state = appended.State;

        return appended.Outcome switch
        {
            ResumableAppendOutcome.Missing => DraftAnswer(request, HttpStatus.NotFound, challenges, "no such upload"),
            ResumableAppendOutcome.OffsetMismatch => MismatchingOffsetAnswer(request, state!, challenges),
            ResumableAppendOutcome.NoRoom => DraftAnswer(request, InsufficientStorage, challenges, $"the staging limit of {resumableUploads!.StagedByteLimit} bytes is full"),
            ResumableAppendOutcome.PastLength => DraftAnswer(request, HttpStatus.BadRequest, challenges, $"the body goes past the {state!.Length}-byte length of upload {state.Id}"),
            _ => DraftAnswer(request, HttpStatus.BadRequest, challenges, $"Upload-Complete disagrees with the {state!.Length}-byte length of upload {state.Id}"),
        };
    }

    // Section 10.1: expected-offset is where the upload is, provided-offset is what the request said; the request's offset is not kept.
    private HttpAnswer MismatchingOffsetAnswer(HttpRequest request, ResumableUploadState state, IReadOnlyList<string> challenges)
    {
        var provided = FieldValue(request, "Upload-Offset");
        var problem = Encoding.ASCII.GetBytes($"{{\"type\":\"{MismatchingOffsetProblemType}\",\"title\":\"offset from request does not match offset of resource\",\"expected-offset\":{Digits(state.Offset)},\"provided-offset\":{provided}}}");
        var answer = DraftAnswer(request, Conflict, challenges, $"upload {state.Id} is at {state.Offset}, not the offset sent", new("Upload-Offset", Digits(state.Offset)), new("Upload-Complete", "?0"));
        List<KeyValuePair<string, string>> fields =
        [
            .. answer.Fields.Where(field => !field.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) && !field.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)),
            new("Content-Type", ProblemMediaType),
            new("Content-Length", Digits(problem.Length)),
        ];

        return answer with { Fields = fields, Body = new HttpAnswerBody.Bytes(problem) };
    }

    // The tus answer builders name the tus version; a draft upload's answers do not.
    private HttpAnswer DraftAnswer(HttpRequest request, HttpStatus status, IReadOnlyList<string> challenges, string note, params KeyValuePair<string, string>[] extra) =>
        DraftOf(TusAnswer(request, status, challenges, note, extra));

    private static HttpAnswer DraftOf(HttpAnswer answer) =>
        answer with { Fields = [.. answer.Fields.Where(field => !field.Key.Equals("Tus-Resumable", StringComparison.OrdinalIgnoreCase))] };
}
