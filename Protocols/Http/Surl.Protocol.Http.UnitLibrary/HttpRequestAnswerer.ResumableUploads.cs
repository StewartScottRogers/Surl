using System.Globalization;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer serves tus 1.0.0 resumable uploads: Core Protocol, Creation, Expiration and Termination (ADR-0221
/// decisions 3 to 7 and 10). Only with a <see cref="ResumableUploads"/> book and <c>--allow-uploads</c>; otherwise every
/// answer is as before.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private const string TusVersion = "1.0.0";

    private const string TusExtensions = "creation,creation-with-upload,creation-defer-length,expiration,termination,checksum,concatenation";

    private const long InvalidTusLength = -2;

    private const string OffsetContentType = "application/offset+octet-stream";

    private const string UploadUrlAllow = "HEAD, PATCH, DELETE, OPTIONS";

    private const string ServedPathAllow = "GET, HEAD, OPTIONS, PUT, POST";

    private static readonly HttpStatus UnsupportedMediaType = new(415, "Unsupported Media Type");

    private static readonly HttpStatus ChecksumMismatch = new(460, "Checksum Mismatch");

    private static readonly StoreName UploadsStore = new("uploads");

    private bool ServesResumableUploads => resumableUploads is not null && contentStore.ExposureOptions.AllowUploads;

    // Null when the request is no resumable-upload request, so the answer is as it always was.
    private async Task<HttpAnswer?> AnswerResumableUploadAsync(HttpRequest request, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (!ServesResumableUploads)
        {
            return null;
        }

        foreach (var expiredId in resumableUploads!.RemoveExpired(Now()))
        {
            PublishUploadChange("expired", ResumableUploadState.UrlPrefix + expiredId, null);
        }

        var path = RequestPath(request.Target);
        var isUploadUrl = path.StartsWith(ResumableUploadState.UrlPrefix, StringComparison.Ordinal);
        if (request.Method == "OPTIONS")
        {
            return await AnswerTusOptionsAsync(request, isUploadUrl, challenges, cancellationToken);
        }

        if (isUploadUrl)
        {
            return await AnswerUploadUrlAsync(request, path[ResumableUploadState.UrlPrefix.Length..], caller, challenges, cancellationToken);
        }

        if (request.Method is "PUT" or "POST" && FieldValue(request, "Upload-Complete") is not null)
        {
            return await AnswerDraftCreationAsync(request, path, caller, challenges, cancellationToken);
        }

        return request.Method == "POST" && FieldValue(request, "Tus-Resumable") is not null
            ? await CreateTusUploadAsync(request, path, caller, challenges, cancellationToken)
            : null;
    }

    private async Task<HttpAnswer> AnswerTusOptionsAsync(HttpRequest request, bool isUploadUrl, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var bodyOutcome = request.Body.IsReadable
            ? await request.Body.DiscardAsync(null, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var allow = isUploadUrl ? UploadUrlAllow : webDav is null ? ServedPathAllow : WebDavAllow + ", POST";
        List<KeyValuePair<string, string>> extra = [new("Tus-Version", TusVersion), new("Tus-Extension", TusExtensions), new("Tus-Checksum-Algorithm", TusChecksum.SupportedAlgorithms), new("Allow", allow), new("Upload-Limit", UploadLimitValue(Now() + resumableUploads!.Lifetime))];
        if (context.Limits.MaxUploadBytes != 0)
        {
            extra.Add(new("Tus-Max-Size", context.Limits.MaxUploadBytes.ToString(CultureInfo.InvariantCulture)));
        }

        if (webDav is not null)
        {
            extra.Add(new("DAV", DavComplianceClasses));
        }

        return TusAnswer(request, NoContent, challenges, "the tus capabilities", [.. extra]);
    }

    // HEAD, PATCH and DELETE of an upload url; a GET is no upload method and falls through to the 404 it always was.
    private async Task<HttpAnswer?> AnswerUploadUrlAsync(HttpRequest request, string id, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (request.Method == "GET")
        {
            return null;
        }

        if (request.Method is not ("HEAD" or "PATCH" or "DELETE"))
        {
            return Refuse(request, HttpStatus.MethodNotAllowed, UploadUrlAllow, challenges, $"{request.Method} {request.Target}: an upload url is read with HEAD, appended with PATCH and ended with DELETE");
        }

        var upload = resumableUploads!.Find(id);
        if (upload is null ? FieldValue(request, "Tus-Resumable") is null : upload.Protocol == ResumableUploadState.DraftProtocol)
        {
            return await AnswerDraftUploadUrlAsync(request, id, upload, caller, challenges, cancellationToken);
        }

        if (FieldValue(request, "Tus-Resumable") != TusVersion)
        {
            return TusAnswer(request, PreconditionFailed, challenges, "Tus-Resumable is missing or not 1.0.0", TusField("Tus-Version", TusVersion));
        }

        return request.Method switch
        {
            "HEAD" => AnswerUploadHead(request, id, challenges),
            "DELETE" => AnswerUploadDelete(request, id, challenges),
            _ => await AppendToUploadAsync(request, id, caller, challenges, cancellationToken),
        };
    }

    private HttpAnswer AnswerUploadHead(HttpRequest request, string id, IReadOnlyList<string> challenges)
    {
        if (resumableUploads!.Find(id) is not { } upload)
        {
            return NoSuchUpload(request, challenges);
        }

        List<KeyValuePair<string, string>> extra =
        [
            new("Upload-Offset", Digits(upload.Offset)),
            LengthField(upload),
            new("Cache-Control", "no-store"),
            new("Upload-Expires", FormatHttpDate(upload.ExpiresAt)),
            new("Content-Length", "0"),
        ];
        if (upload.Metadata is not null)
        {
            extra.Add(new("Upload-Metadata", upload.Metadata));
        }

        if (upload.IsPartial)
        {
            extra.Add(new("Upload-Concat", "partial"));
        }

        return TusAnswer(request, HttpStatus.Ok, challenges, $"upload {id} is at {upload.Offset} of {upload.Length}", [.. extra]);
    }

    // creation-defer-length: until the length is set a HEAD says Upload-Defer-Length: 1 in place of Upload-Length.
    private static KeyValuePair<string, string> LengthField(ResumableUploadState upload) =>
        upload.Length == ResumableUploadState.UnknownLength ? new("Upload-Defer-Length", "1") : new("Upload-Length", Digits(upload.Length));

    private HttpAnswer AnswerUploadDelete(HttpRequest request, string id, IReadOnlyList<string> challenges)
    {
        if (!resumableUploads!.Remove(id))
        {
            return NoSuchUpload(request, challenges);
        }

        PublishUploadChange("cancelled", ResumableUploadState.UrlPrefix + id, null);

        return TusAnswer(request, NoContent, challenges, $"upload {id} ended by the client");
    }

    private HttpAnswer NoSuchUpload(HttpRequest request, IReadOnlyList<string> challenges) =>
        TusAnswer(request, HttpStatus.NotFound, challenges, "no such upload");

    // POST: the upload is made, its destination proved writable once, and a zero-length one is stored at once.
    private async Task<HttpAnswer> CreateTusUploadAsync(HttpRequest request, string path, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (FieldValue(request, "Tus-Resumable") != TusVersion)
        {
            return TusAnswer(request, PreconditionFailed, challenges, "Tus-Resumable is not 1.0.0", TusField("Tus-Version", TusVersion));
        }

        var (creation, invalid) = ReadTusCreation(request, path, challenges);
        if (creation is null)
        {
            return invalid!;
        }

        // A partial upload is never stored under its own path, so only a final or ordinary upload proves its destination.
        if (!creation.IsPartial && await DestinationRefusalAsync(request, creation.Destination, caller, challenges) is { } refusal)
        {
            return refusal;
        }

        return creation.PartialIds is null
            ? await StartUploadAsync(request, creation, caller, challenges, cancellationToken)
            : await ConcatenateUploadsAsync(request, creation, caller, challenges);
    }

    // What a creation asks for, or the 400, 413 or 415 that says why it cannot be had.
    private (TusCreation? Creation, HttpAnswer? Refusal) ReadTusCreation(HttpRequest request, string path, IReadOnlyList<string> challenges)
    {
        var concat = ReadTusConcat(FieldValue(request, "Upload-Concat"));
        var length = ReadTusCreationLength(request, concat);
        var hasMetadata = TusUploadMetadata.TryRead(FieldValue(request, "Upload-Metadata"), out var metadata);
        if (RefuseTusCreation(request, concat, length, hasMetadata, challenges) is { } refusal)
        {
            return (null, refusal);
        }

        var destination = path.EndsWith('/') && !concat!.IsPartial ? TusUploadMetadata.PlainFileNameOf(metadata) is { } name ? path + Uri.EscapeDataString(name) : null : path;

        return destination is null
            ? (null, TusAnswer(request, HttpStatus.BadRequest, challenges, "a creation at a folder needs a plain filename in Upload-Metadata"))
            : (new TusCreation(destination, length, FieldValue(request, "Upload-Metadata"), concat!.IsPartial, concat.PartialIds), null);
    }

    private HttpAnswer? RefuseTusCreation(HttpRequest request, TusConcat? concat, long length, bool hasMetadata, IReadOnlyList<string> challenges)
    {
        var maxBytes = context.Limits.MaxUploadBytes;
        if (concat is null || length == InvalidTusLength || !hasMetadata)
        {
            return TusAnswer(request, HttpStatus.BadRequest, challenges, "a creation needs Upload-Length or Upload-Defer-Length: 1 (neither for a final upload), a valid Upload-Metadata and a valid Upload-Concat");
        }

        return RefuseTusCreationBody(request, concat, length, challenges)
            ?? (maxBytes != 0 && length > maxBytes
                ? TusAnswer(request, HttpStatus.ContentTooLarge, challenges, $"the {length}-byte upload is past the limit of {maxBytes} bytes", TusField("Tus-Max-Size", Digits(maxBytes)))
                : null);
    }

    // creation-with-upload: a body is the first bytes, as application/offset+octet-stream; a final or zero-length upload has none.
    private HttpAnswer? RefuseTusCreationBody(HttpRequest request, TusConcat concat, long length, IReadOnlyList<string> challenges)
    {
        if (!request.Body.IsAnnounced)
        {
            return null;
        }

        if (concat.PartialIds is not null || length == 0)
        {
            return TusAnswer(request, HttpStatus.BadRequest, challenges, "a zero-length or final upload carries no body");
        }

        return HasOffsetContentType(request) ? null : TusAnswer(request, UnsupportedMediaType, challenges, $"a creation with a body is {OffsetContentType}");
    }

    // Upload-Length, or ResumableUploadState.UnknownLength for a deferred (or final) one, or InvalidTusLength for a header the text forbids.
    private static long ReadTusCreationLength(HttpRequest request, TusConcat? concat)
    {
        var declared = FieldValue(request, "Upload-Length");
        var deferred = FieldValue(request, "Upload-Defer-Length");
        if (concat?.PartialIds is not null)
        {
            return declared is null && deferred is null ? ResumableUploadState.UnknownLength : InvalidTusLength;
        }

        if (deferred is not null)
        {
            return deferred == "1" && declared is null ? ResumableUploadState.UnknownLength : InvalidTusLength;
        }

        return long.TryParse(declared, NumberStyles.None, CultureInfo.InvariantCulture, out var length) ? length : InvalidTusLength;
    }

    // Upload-Concat: absent, "partial" or "final;" and the upload urls; null when it is none of them.
    private static TusConcat? ReadTusConcat(string? value)
    {
        const string finalPrefix = "final;";
        if (value is null)
        {
            return TusConcat.Ordinary;
        }

        if (value == "partial")
        {
            return TusConcat.Partial;
        }

        if (!value.StartsWith(finalPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var ids = value[finalPrefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(UploadIdOf).ToList();

        return ids.Count == 0 || ids.Contains(null) ? null : new TusConcat(false, [.. ids.Select(id => id!)]);
    }

    // The id in an upload url as a client sends it back: the path alone or an absolute url; null when it is no upload url.
    private static string? UploadIdOf(string url)
    {
        var path = url.StartsWith('/') ? url : Uri.TryCreate(url, UriKind.Absolute, out var absolute) ? absolute.AbsolutePath : "";

        return path.Length > ResumableUploadState.UrlPrefix.Length && path.StartsWith(ResumableUploadState.UrlPrefix, StringComparison.Ordinal)
            ? path[ResumableUploadState.UrlPrefix.Length..]
            : null;
    }

    // Upload-Concat: final: the named partial uploads become one file, the partial uploads are dropped, and the answer is the creation's.
    private async Task<HttpAnswer> ConcatenateUploadsAsync(HttpRequest request, TusCreation creation, ContentCaller caller, IReadOnlyList<string> challenges)
    {
        var joined = resumableUploads!.Concatenate(creation.PartialIds!);
        if (joined.Outcome != ResumableConcatenationOutcome.Joined)
        {
            return TusAnswer(request, HttpStatus.BadRequest, challenges, $"Upload-Concat names an upload that cannot be joined ({joined.Outcome})");
        }

        var maxBytes = context.Limits.MaxUploadBytes;
        if (maxBytes != 0 && joined.Bytes!.Length >= maxBytes)
        {
            return TusAnswer(request, HttpStatus.ContentTooLarge, challenges, $"the {joined.Bytes.Length}-byte file is past the limit of {maxBytes} bytes", TusField("Tus-Max-Size", Digits(maxBytes)));
        }

        var state = new ResumableUploadState(NewUploadId(), creation.Destination, joined.Bytes!.Length, joined.Bytes.Length, creation.Metadata, Now() + resumableUploads.Lifetime);
        PublishUploadChange("created", state.Url, 0);
        if (await CompleteUploadAsync(request, state, joined.Bytes, caller, challenges) is { } failure)
        {
            return failure;
        }

        foreach (var id in creation.PartialIds!.Distinct(StringComparer.Ordinal).Where(resumableUploads.Remove))
        {
            PublishUploadChange("concatenated", ResumableUploadState.UrlPrefix + id, null);
        }

        return CreatedAnswer(request, state, challenges, $"upload {state.Id} joined {creation.PartialIds!.Count} partial uploads into {creation.Destination}");
    }

    private HttpAnswer CreatedAnswer(HttpRequest request, ResumableUploadState state, IReadOnlyList<string> challenges, string note, params KeyValuePair<string, string>[] extra) =>
        TusAnswer(request, Created, challenges, note, [TusField("Location", state.Url), TusField("Upload-Expires", FormatHttpDate(state.ExpiresAt)), TusField("Content-Length", "0"), .. extra]);

    private static bool HasOffsetContentType(HttpRequest request) =>
        string.Equals(FieldValue(request, "Content-Type")?.Split(';')[0].Trim(), OffsetContentType, StringComparison.OrdinalIgnoreCase);

    // Opens the destination as a PUT would and disposes it uncommitted, so a destination that could never be written is refused now.
    private async Task<HttpAnswer?> DestinationRefusalAsync(HttpRequest request, string destination, ContentCaller caller, IReadOnlyList<string> challenges)
    {
        var opening = await OpenDestinationAsync(destination, caller);
        await using (opening.Session)
        {
            return opening.Session is null ? WithTusResumable(UploadNotOpened(request, opening.Result, challenges, leavesBodyUnread: false)) : null;
        }
    }

    private async Task<ContentUploadOpeningOutcome> OpenDestinationAsync(string destination, ContentCaller caller)
    {
        var mapping = contentStore.MapRequestPathForCaller(destination, caller);

        return mapping.IsMapped
            ? await contentStore.OpenUploadAsync(mapping, ReplacingUpload, context.CancellationToken)
            : new ContentUploadOpeningOutcome(ContentUploadOpeningResult.NotPermitted, null);
    }

    private async Task<HttpAnswer> StartUploadAsync(HttpRequest request, TusCreation creation, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var now = Now();
        var id = NewUploadId();
        var storesAtOnce = creation.Length == 0 && !creation.IsPartial;
        var state = storesAtOnce
            ? new ResumableUploadState(id, creation.Destination, 0, 0, creation.Metadata, now + resumableUploads!.Lifetime)
            : resumableUploads!.Create(id, creation.Destination, creation.Length, creation.Metadata, now, isPartial: creation.IsPartial);
        if (state is null)
        {
            return TusAnswer(request, InsufficientStorage, challenges, $"{ResumableUploads.MaxUploads} uploads are in progress");
        }

        PublishUploadChange("created", state.Url, 0);
        if (storesAtOnce && await CompleteUploadAsync(request, state, [], caller, challenges) is { } failure)
        {
            return failure;
        }

        return request.Body.IsAnnounced
            ? await CreateWithBodyAsync(request, state, caller, challenges, cancellationToken)
            : CreatedAnswer(request, state, challenges, $"upload {id} created for {creation.Destination}");
    }

    // creation-with-upload: the creation's body is the upload's first bytes. An upload whose first bytes were refused is not left behind.
    private async Task<HttpAnswer> CreateWithBodyAsync(HttpRequest request, ResumableUploadState state, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var answer = await AppendBodyAsync(request, state.Id, 0, null, true, caller, challenges, cancellationToken);
        if (answer.Status != Created && resumableUploads!.Remove(state.Id))
        {
            PublishUploadChange("cancelled", state.Url, null);
        }

        return answer;
    }

    private string NewUploadId()
    {
        var bytes = new byte[16];
        context.Identifiers.NextBytes(bytes);

        return Convert.ToHexStringLower(bytes);
    }

    // PATCH: the bytes that arrive are kept even when the body is cut short, so a HEAD tells the client where to go on from.
    private async Task<HttpAnswer> AppendToUploadAsync(HttpRequest request, string id, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (resumableUploads!.Find(id) is null)
        {
            return NoSuchUpload(request, challenges);
        }

        if (!HasOffsetContentType(request))
        {
            return TusAnswer(request, UnsupportedMediaType, challenges, $"a PATCH is {OffsetContentType}");
        }

        if (!long.TryParse(FieldValue(request, "Upload-Offset"), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) || !request.Body.IsReadable || !TusChecksum.TryRead(FieldValue(request, "Upload-Checksum"), out var checksum))
        {
            return TusAnswer(request, HttpStatus.BadRequest, challenges, "a PATCH needs a numeric Upload-Offset, a readable body and, when it has one, an Upload-Checksum of sha1 and the base64 digest");
        }

        return SetDeferredLength(request, id, challenges) is { } refusal
            ? refusal
            : await AppendBodyAsync(request, id, offset, checksum, false, caller, challenges, cancellationToken);
    }

    // creation-defer-length: a PATCH may carry the Upload-Length an upload created without one is still waiting for.
    private HttpAnswer? SetDeferredLength(HttpRequest request, string id, IReadOnlyList<string> challenges)
    {
        var field = FieldValue(request, "Upload-Length");
        if (field is null)
        {
            return null;
        }

        var maxBytes = context.Limits.MaxUploadBytes;
        if (!long.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var length))
        {
            return TusAnswer(request, HttpStatus.BadRequest, challenges, "Upload-Length is a number");
        }

        if (maxBytes != 0 && length > maxBytes)
        {
            return TusAnswer(request, HttpStatus.ContentTooLarge, challenges, $"the {length}-byte upload is past the limit of {maxBytes} bytes", TusField("Tus-Max-Size", Digits(maxBytes)));
        }

        return resumableUploads!.SetLength(id, length) == ResumableLengthOutcome.Set
            ? null
            : TusAnswer(request, HttpStatus.BadRequest, challenges, $"the length of upload {id} cannot be set to {length}: it is gone, already another length, or below the offset");
    }

    // Reads the body (kept even when cut short, so a HEAD tells the client where to go on from), checks its checksum and appends it.
    private async Task<HttpAnswer> AppendBodyAsync(HttpRequest request, string id, long offset, byte[]? checksum, bool isCreation, ContentCaller caller, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        await using var capture = new CappedCaptureStream((int)(resumableUploads!.RoomFor(id) + 1));
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(capture, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome == HttpRequestBodyDiscardOutcome.TooLarge)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var content = capture.Content();
        var answer = checksum is not null && !TusChecksum.Matches(checksum, content)
            ? TusAnswer(request, ChecksumMismatch, challenges, "the body's sha1 is not the Upload-Checksum, so it is discarded")
            : await AnswerAppendAsync(request, id, resumableUploads.Append(id, offset, content, Now()), content.Length, isCreation, caller, challenges);

        return bodyOutcome == HttpRequestBodyDiscardOutcome.Discarded ? answer : RefuseBody(request, bodyOutcome, challenges);
    }

    private async Task<HttpAnswer> AnswerAppendAsync(HttpRequest request, string id, ResumableAppendResult appended, int appendedByteCount, bool isCreation, ContentCaller caller, IReadOnlyList<string> challenges)
    {
        var state = appended.State;
        switch (appended.Outcome)
        {
            case ResumableAppendOutcome.Missing:
                return NoSuchUpload(request, challenges);
            case ResumableAppendOutcome.OffsetMismatch:
                return TusAnswer(request, Conflict, challenges, $"upload {id} is at {state!.Offset}, not the offset sent");
            case ResumableAppendOutcome.PastLength:
                return TusAnswer(request, HttpStatus.ContentTooLarge, challenges, $"the body goes past the {state!.Length}-byte length of upload {id}");
            case ResumableAppendOutcome.NoRoom:
                return TusAnswer(request, InsufficientStorage, challenges, $"the staging limit of {resumableUploads!.StagedByteLimit} bytes is full");
        }

        PublishUploadChange("appended", state!.Url, appendedByteCount);
        // A partial upload that is whole waits to be joined; only a whole upload that is no partial one is stored.
        if (appended.Outcome == ResumableAppendOutcome.Completed && !state.IsPartial && await CompleteUploadAsync(request, state, appended.CompletedBytes!, caller, challenges) is { } failure)
        {
            return failure;
        }

        return isCreation
            ? CreatedAnswer(request, state, challenges, $"upload {id} created with its first {appendedByteCount} bytes", TusField("Upload-Offset", Digits(state.Offset)))
            : TusAnswer(request, NoContent, challenges, $"upload {id} is at {state.Offset} of {state.Length}", TusField("Upload-Offset", Digits(state.Offset)), TusField("Upload-Expires", FormatHttpDate(state.ExpiresAt)));
    }

    // The finished file goes to the content store as a PUT of those bytes would; null when stored, otherwise the store's refusal, and the upload is gone.
    private async Task<HttpAnswer?> CompleteUploadAsync(HttpRequest request, ResumableUploadState state, byte[] bytes, ContentCaller caller, IReadOnlyList<string> challenges)
    {
        var opening = await OpenDestinationAsync(state.DestinationPath, caller);
        await using (opening.Session)
        {
            if (opening.Session is not { } session)
            {
                PublishUploadChange("cancelled", state.Url, null);

                return WithTusResumable(UploadNotOpened(request, opening.Result, challenges, leavesBodyUnread: false));
            }

            var written = await session.WriteAtAsync(0, bytes, context.CancellationToken);
            var committed = written == ContentUploadResult.Written ? await session.CommitAsync(context.CancellationToken) : written;
            var refusal = committed switch
            {
                ContentUploadResult.Written => null,
                ContentUploadResult.TooLarge => session.WasRefusedAsOutOfSpace ? InsufficientStorage : HttpStatus.ContentTooLarge,
                _ => HttpStatus.Forbidden,
            };
            PublishUploadChange(refusal is null ? "completed" : "cancelled", state.Url, refusal is null ? state.Length : null);

            return refusal is null ? null : TusAnswer(request, refusal, challenges, $"upload {state.Id} could not be stored at {state.DestinationPath}");
        }
    }

    // Every tus answer names its version; a 4xx or 5xx carries ADR-0186's text and leaves an announced body unread.
    private HttpAnswer TusAnswer(HttpRequest request, HttpStatus status, IReadOnlyList<string> challenges, string note, params KeyValuePair<string, string>[] extra)
    {
        context.Log.Note($"{request.Method} {request.Target}: {status.Code}, {note}");
        var isError = HttpErrorText.Carries(status);
        var fields = isError
            ? ErrorTextAnswerFields(status, null, challenges)
            : AddChallenges([new("Date", FormatHttpDate(Now())), new("Server", HttpResponseHead.ServerName)], challenges);
        fields.Add(new("Tus-Resumable", TusVersion));
        fields.AddRange(extra);

        return new HttpAnswer(status, fields, isError ? ErrorTextBody(request, status) : HttpAnswerBody.None, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    private static HttpAnswer WithTusResumable(HttpAnswer answer) =>
        answer with { Fields = [.. answer.Fields, new("Tus-Resumable", TusVersion)] };

    private static KeyValuePair<string, string> TusField(string name, string value) => new(name, value);

    private static string Digits(long number) => number.ToString(CultureInfo.InvariantCulture);

    private void PublishUploadChange(string change, string url, long? byteCount) =>
        context.Events.Publish(new StoreChangedEvent(UploadsStore, new StoreChangeName(change), url, byteCount, context.ExchangeId));

    // What a creation asks for: where the file goes, how long it will be and the metadata as sent.
    private sealed record TusCreation(string Destination, long Length, string? Metadata, bool IsPartial, IReadOnlyList<string>? PartialIds);

    // Upload-Concat: an ordinary upload, a partial one, or a final one that joins the partial uploads whose ids it names.
    private sealed record TusConcat(bool IsPartial, IReadOnlyList<string>? PartialIds)
    {
        public static readonly TusConcat Ordinary = new(false, null);

        public static readonly TusConcat Partial = new(true, null);
    }
}
