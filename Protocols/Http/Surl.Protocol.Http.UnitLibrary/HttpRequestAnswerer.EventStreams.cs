using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer answers a request for an event stream path (ADR-0220 decisions 3 to 6): after faults, the login, the upload
/// limit and the routes, and before WebDAV and the content store.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private static readonly StoreName EventStreamsStore = new("sse");

    private const string EventStreamAllowedMethods = "GET, HEAD";

    private const int LastEventIdMaxLength = 1024;

    // Null when the path is no stream's, so the content store answers it as before.
    private async Task<HttpAnswer?> AnswerEventStreamAsync(HttpRequest request, FaultRule? cut, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (eventStreams is null || !eventStreams.TryGet(RequestPath(request.Target), out var stream))
        {
            return null;
        }

        if (request.Method is not ("GET" or "HEAD"))
        {
            return Refuse(request, HttpStatus.MethodNotAllowed, EventStreamAllowedMethods, challenges, $"{request.Method} {request.Target}: an event stream is read with GET and HEAD");
        }

        var bodyOutcome = request.Body.IsReadable
            ? await request.Body.DiscardAsync(null, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        var lastEventId = LastEventIdOf(request);
        var (resumeIndex, resume) = stream.ResumeFrom(lastEventId);

        return stream.Ended || (!stream.Open && stream.ItemCount <= resumeIndex)
            ? EventStreamUsedUpAnswer(request, challenges)
            : EventStreamAnswer(request, stream, (resumeIndex, resume, lastEventId), cut, challenges);
    }

    // WHATWG HTML 9.2.3: a 204 stops the client reconnecting.
    private HttpAnswer EventStreamUsedUpAnswer(HttpRequest request, IReadOnlyList<string> challenges)
    {
        context.Log.Note($"{request.Method} {request.Target}: 204, the event stream has nothing more to send");
        List<KeyValuePair<string, string>> fields = [new("Date", FormatHttpDate(Now())), new("Server", HttpResponseHead.ServerName)];

        return new HttpAnswer(NoContent, AddChallenges(fields, challenges), HttpAnswerBody.None, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    private HttpAnswer EventStreamAnswer(HttpRequest request, ServerSentEventStream stream, (int Index, ServerSentEventResume Resume, string? LastEventId) start, FaultRule? cut, IReadOnlyList<string> challenges)
    {
        // A HEAD is the same head with no body and takes no reader's place.
        var place = request.Method == "GET" ? eventStreams!.TryEnterReader(context.CancellationToken) : null;
        if (request.Method == "GET" && place is null)
        {
            return TooManyEventStreamReadersAnswer(request, challenges);
        }

        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Type", "text/event-stream"),
            new("Cache-Control", "no-store"),
        ];
        context.Log.Note($"{request.Method} {request.Target}: 200, event stream from item {start.Index}");

        return new HttpAnswer(HttpStatus.Ok, AddChallenges(fields, challenges), EventStreamBody(request, stream, start, cut, place), IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    private HttpAnswerBody EventStreamBody(HttpRequest request, ServerSentEventStream stream, (int Index, ServerSentEventResume Resume, string? LastEventId) start, FaultRule? cut, IDisposable? place)
    {
        if (place is null)
        {
            return HttpAnswerBody.None;
        }

        void PublishCut() => HttpCommandFaults.PublishApplied(context, cut!, request.Method, RequestPath(request.Target), "a stream cut");

        var connection = eventStreams!.BeginConnection(stream, start.LastEventId, start.Resume, start.Index);
        PublishEventStreamChange(start.Resume switch
        {
            ServerSentEventResume.AfterEvent => "resumed",
            ServerSentEventResume.Restarted => "restarted",
            _ => "connected",
        }, stream.Path, null);

        return new HttpAnswerBody.Streamed(
            new ServerSentEventResponseBody(
                stream, start.Index, context.TimeProvider, place, cut?.AfterBytes, PublishCut, connection, bytes => PublishEventStreamChange("event_sent", stream.Path, bytes)).WriteAsync);
    }

    // The sse store's changes a reader causes (ADR-0220 decision 8), with the exchange that made them.
    private void PublishEventStreamChange(string change, string path, long? byteCount) =>
        context.Events.Publish(new StoreChangedEvent(EventStreamsStore, new StoreChangeName(change), path, byteCount, context.ExchangeId));

    private HttpAnswer TooManyEventStreamReadersAnswer(HttpRequest request, IReadOnlyList<string> challenges)
    {
        context.Log.Note($"{request.Method} {request.Target}: 503, {ServerSentEventStreams.MaxReaders} event stream readers are waiting");
        var answer = NonRefusalErrorAnswer(request, HttpStatus.ServiceUnavailable, challenges);

        return answer with { Fields = [.. answer.Fields, new("Retry-After", "1")] };
    }

    // The request's one Last-Event-ID, or none when it is sent twice or holds what a client never sends (ADR-0220 decision 5).
    private static string? LastEventIdOf(HttpRequest request) =>
        FieldValue(request, "Last-Event-ID") is { Length: <= LastEventIdMaxLength } value && value.AsSpan().IndexOfAny('\0', '\r', '\n') < 0
            ? value
            : null;

    // A drop rule with after-bytes that meets a GET of a stream cuts the stream, where any other drop ends the exchange.
    private bool IsCutOfEventStream(HttpRequest request, FaultRule rule) =>
        rule.AfterBytes is > 0 && request.Method == "GET" && eventStreams is not null && eventStreams.TryGet(RequestPath(request.Target), out _);
}
