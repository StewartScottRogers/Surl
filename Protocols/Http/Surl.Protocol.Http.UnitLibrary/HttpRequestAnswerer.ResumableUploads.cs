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

    private const string TusExtensions = "creation,expiration,termination";

    private const string OffsetContentType = "application/offset+octet-stream";

    private const string UploadUrlAllow = "HEAD, PATCH, DELETE, OPTIONS";

    private const string ServedPathAllow = "GET, HEAD, OPTIONS, PUT, POST";

    private static readonly HttpStatus UnsupportedMediaType = new(415, "Unsupported Media Type");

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
            ? await CreateTusUploadAsync(request, path, caller, challenges)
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
        List<KeyValuePair<string, string>> extra = [new("Tus-Version", TusVersion), new("Tus-Extension", TusExtensions), new("Allow", allow), new("Upload-Limit", UploadLimitValue(Now() + resumableUploads!.Lifetime))];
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
            new("Upload-Length", Digits(upload.Length)),
            new("Cache-Control", "no-store"),
            new("Upload-Expires", FormatHttpDate(upload.ExpiresAt)),
            new("Content-Length", "0"),
        ];
        if (upload.Metadata is not null)
        {
            extra.Add(new("Upload-Metadata", upload.Metadata));
        }

        return TusAnswer(request, HttpStatus.Ok, challenges, $"upload {id} is at {upload.Offset} of {upload.Length}", [.. extra]);
    }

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
    private async Task<HttpAnswer> CreateTusUploadAsync(HttpRequest request, string path, ContentCaller caller, IReadOnlyList<string> challenges)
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

        if (await DestinationRefusalAsync(request, creation.Destination, caller, challenges) is { } refusal)
        {
            return refusal;
        }

        return await StartUploadAsync(request, creation, caller, challenges);
    }

    // What a creation asks for, or the 400 or 413 that says why it cannot be had.
    private (TusCreation? Creation, HttpAnswer? Refusal) ReadTusCreation(HttpRequest request, string path, IReadOnlyList<string> challenges)
    {
        var length = long.TryParse(FieldValue(request, "Upload-Length"), NumberStyles.None, CultureInfo.InvariantCulture, out var declared) ? declared : -1;
        var maxBytes = context.Limits.MaxUploadBytes;
        var hasMetadata = TusUploadMetadata.TryRead(FieldValue(request, "Upload-Metadata"), out var metadata);
        if (request.Body.IsAnnounced || length < 0 || !hasMetadata)
        {
            return (null, TusAnswer(request, HttpStatus.BadRequest, challenges, "a creation needs Upload-Length, a valid Upload-Metadata and no body"));
        }

        if (maxBytes != 0 && length > maxBytes)
        {
            return (null, TusAnswer(request, HttpStatus.ContentTooLarge, challenges, $"the {length}-byte upload is past the limit of {maxBytes} bytes", TusField("Tus-Max-Size", Digits(maxBytes))));
        }

        var destination = path.EndsWith('/') ? TusUploadMetadata.PlainFileNameOf(metadata) is { } name ? path + Uri.EscapeDataString(name) : null : path;

        return destination is null
            ? (null, TusAnswer(request, HttpStatus.BadRequest, challenges, "a creation at a folder needs a plain filename in Upload-Metadata"))
            : (new TusCreation(destination, length, FieldValue(request, "Upload-Metadata")), null);
    }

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

    private async Task<HttpAnswer> StartUploadAsync(HttpRequest request, TusCreation creation, ContentCaller caller, IReadOnlyList<string> challenges)
    {
        var now = Now();
        var id = NewUploadId();
        var state = creation.Length == 0
            ? new ResumableUploadState(id, creation.Destination, 0, 0, creation.Metadata, now + resumableUploads!.Lifetime)
            : resumableUploads!.Create(id, creation.Destination, creation.Length, creation.Metadata, now);
        if (state is null)
        {
            return TusAnswer(request, InsufficientStorage, challenges, $"{ResumableUploads.MaxUploads} uploads are in progress");
        }

        PublishUploadChange("created", state.Url, 0);
        if (creation.Length == 0 && await CompleteUploadAsync(request, state, [], caller, challenges) is { } failure)
        {
            return failure;
        }

        return TusAnswer(request, Created, challenges, $"upload {id} created for {creation.Destination}", TusField("Location", state.Url), TusField("Upload-Expires", FormatHttpDate(state.ExpiresAt)), TusField("Content-Length", "0"));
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

        if (!string.Equals(FieldValue(request, "Content-Type")?.Split(';')[0].Trim(), OffsetContentType, StringComparison.OrdinalIgnoreCase))
        {
            return TusAnswer(request, UnsupportedMediaType, challenges, $"a PATCH is {OffsetContentType}");
        }

        if (!long.TryParse(FieldValue(request, "Upload-Offset"), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) || !request.Body.IsReadable)
        {
            return TusAnswer(request, HttpStatus.BadRequest, challenges, "a PATCH needs a numeric Upload-Offset and a readable body");
        }

        await using var capture = new CappedCaptureStream((int)(resumableUploads.RoomFor(id) + 1));
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(capture, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome == HttpRequestBodyDiscardOutcome.TooLarge)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var appended = resumableUploads.Append(id, offset, capture.Content(), Now());
        var answer = await AnswerAppendAsync(request, id, appended, (int)capture.Length, caller, challenges);

        return bodyOutcome == HttpRequestBodyDiscardOutcome.Discarded ? answer : RefuseBody(request, bodyOutcome, challenges);
    }

    private async Task<HttpAnswer> AnswerAppendAsync(HttpRequest request, string id, ResumableAppendResult appended, int appendedByteCount, ContentCaller caller, IReadOnlyList<string> challenges)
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
        if (appended.Outcome == ResumableAppendOutcome.Completed && await CompleteUploadAsync(request, state, appended.CompletedBytes!, caller, challenges) is { } failure)
        {
            return failure;
        }

        return TusAnswer(request, NoContent, challenges, $"upload {id} is at {state.Offset} of {state.Length}", TusField("Upload-Offset", Digits(state.Offset)), TusField("Upload-Expires", FormatHttpDate(state.ExpiresAt)));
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
    private sealed record TusCreation(string Destination, long Length, string? Metadata);
}
