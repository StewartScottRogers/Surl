using System.Globalization;
using System.Text;
using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the event streams of the HTTP server to whole-instance reset, snapshot and restore and describes their operations as
/// data (ADR-0220 decisions 7 and 8): the <c>sse</c> store, held by an instance that serves <c>http</c> or <c>https</c>. A test
/// adds a stream, adds an event to a stream that is open, ends it on cue and reads who connected, all through the generic store
/// operations of every host (<c>--seed 'sse:add_stream;path=/events;open=true'</c>). The store publishes <c>seeded</c>,
/// <c>event_added</c>, <c>ended</c>, <c>reset</c> and <c>restored</c>; the HTTP server publishes <c>connected</c>,
/// <c>resumed</c>, <c>restarted</c> and <c>event_sent</c> as readers come and are sent events. No event carries an event's text.
/// </summary>
public static class ServerSentEventStoreRegistration
{
    /// <summary>The store's name, <c>sse</c>.</summary>
    public static StoreName Name { get; } = new("sse");

    private static StoreChangeName EventAdded { get; } = new("event_added");

    private static StoreChangeName Ended { get; } = new("ended");

    /// <summary>
    /// Describes the operations of <paramref name="streams"/>: <c>add_stream</c>, <c>add_event</c> and <c>end_stream</c> (seed),
    /// <c>list_streams</c> (list) and <c>read_connections</c> (read).
    /// </summary>
    /// <param name="streams">The streams the operations run against.</param>
    /// <param name="events">Where a change is published.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(ServerSentEventStreams streams, ISurlEventPublisher events) =>
    [
        new(
            "add_stream",
            StoreOperationKind.Seed,
            "Adds an event stream at a path, from event-stream text or with none; a finite stream sends its events and ends, an open one stays open for add_event until end_stream.",
            [
                new StoreArgument("path", StoreArgumentType.Text, true, "The request path the stream answers, beginning with a slash, with no *, ?, #, space or control character."),
                new StoreArgument("text", StoreArgumentType.Text, false, "The stream's events as text/event-stream text; each event, the last included, ends in a blank line; none when not given."),
                new StoreArgument("text_base64", StoreArgumentType.Text, false, "The same text as base64 (up to 1 MiB decoded); not with text."),
                new StoreArgument("open", StoreArgumentType.Flag, false, "Whether a response stays open after the events held and sends each event add_event appends."),
                new StoreArgument("retry_ms", StoreArgumentType.Integer, false, "The reconnection time written at the head of each response, 0 to 3600000; the file's retry when not given."),
                new StoreArgument("keepalive_ms", StoreArgumentType.Integer, false, "How long an open stream sits with nothing written before a keep-alive comment: 0 for none or 100 to 3600000."),
                new StoreArgument("pace_ms", StoreArgumentType.Integer, false, "How long a response waits on the clock between the events it replays, 0 to 60000; 0 for no wait."),
                new StoreArgument("keep_on_reset", StoreArgumentType.Flag, false, "Whether a reset keeps the stream, returned to the events it started with and not ended."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => AddStream(streams, events, values))),
        new(
            "add_event",
            StoreOperationKind.Seed,
            "Appends an event or a comment to a stream and hands it to every reader waiting; an event has no id unless one is given.",
            [
                new StoreArgument("path", StoreArgumentType.Text, true, "The path of the stream."),
                new StoreArgument("data", StoreArgumentType.Text, false, "The event's data; a line feed makes several data lines. Give data or comment."),
                new StoreArgument("id", StoreArgumentType.Text, false, "The event's id, which a client sends back as Last-Event-ID."),
                new StoreArgument("event", StoreArgumentType.Text, false, "The event's type; message when not given."),
                new StoreArgument("comment", StoreArgumentType.Text, false, "A comment line to send instead of an event; not with data, id or event."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => AddEvent(streams, events, values))),
        new(
            "end_stream",
            StoreOperationKind.Seed,
            "Ends a stream: the readers waiting are finished cleanly, and every later request for it is 204.",
            [new StoreArgument("path", StoreArgumentType.Text, true, "The path of the stream.")],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => EndStream(streams, events, values))),
        new(
            "list_streams",
            StoreOperationKind.List,
            "Lists the streams: path, event count, open and ended flags, retry, readers waiting and the ids of the events in order.",
            [],
            (_, writer, _) => WriteStreams(streams, writer)),
        new(
            "read_connections",
            StoreOperationKind.Read,
            "Reads each response the server began for a stream, oldest first, the newest 1000: path, Last-Event-ID, how it began, events and bytes sent and its state (open, finished, ended or dropped).",
            [],
            (_, writer, _) => WriteConnections(streams, writer)),
    ];

    /// <summary>Builds the store that resets, snapshots and restores <paramref name="streams"/> and publishes the changes made through it.</summary>
    /// <param name="streams">The instance's event streams, which the composed HTTP servers ask.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store, which also describes the operations.</returns>
    public static DelegateStoreAdapter For(ServerSentEventStreams streams, ISurlEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(events);

        return new DelegateStoreAdapter(
            Name,
            _ =>
            {
                streams.Reset();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, string.Empty, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var (restore, byteCount) = streams.TakeSnapshot();
                return Task.FromResult(new TakenSnapshot(
                    Name,
                    byteCount,
                    _ =>
                    {
                        restore();
                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, string.Empty, null, null));
                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(streams, events),
            Subject = streams,
        };
    }

    // What the streams cannot hold is the store's own refusal, in their text; it never carries an event's text.
    private static Task RefuseOrRun(CancellationToken cancellationToken, Action run)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            run();
            return Task.CompletedTask;
        }
        catch (Exception refusal) when (refusal is ArgumentException or FormatException or InvalidOperationException)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private static void AddStream(ServerSentEventStreams streams, ISurlEventPublisher events, StoreArgumentValues values)
    {
        var text = values.Text("text");
        var textBase64 = values.Text("text_base64");
        if (text is not null && textBase64 is not null)
        {
            throw new ArgumentException("Give text or text_base64, not both.");
        }

        var bytes = textBase64 is null ? Encoding.UTF8.GetBytes(text ?? string.Empty) : DecodeBase64(textBase64);
        var file = ServerSentEventFile.Parse(bytes);
        streams.Add(
            values.Text("path")!,
            file,
            values.Flag("open"),
            IntegerOf(values, "pace_ms") ?? 0,
            IntegerOf(values, "keepalive_ms") ?? 0,
            IntegerOf(values, "retry_ms"),
            values.Flag("keep_on_reset"));
        events.Publish(new StoreChangedEvent(Name, StoreChange.Seeded, values.Text("path")!, bytes.Length, null));
    }

    // A value past int is one the streams refuse as out of range, never a failed cast.
    private static int? IntegerOf(StoreArgumentValues values, string name) =>
        values.Integer(name) is { } given ? (int)Math.Clamp(given, int.MinValue, int.MaxValue) : null;

    private static byte[] DecodeBase64(string text)
    {
        try
        {
            return Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            throw new ArgumentException("text_base64 is not valid base64.");
        }
    }

    private static void AddEvent(ServerSentEventStreams streams, ISurlEventPublisher events, StoreArgumentValues values)
    {
        var stream = StreamOf(streams, values);
        var item = ItemOf(values);
        stream.Append(item);
        events.Publish(new StoreChangedEvent(Name, EventAdded, stream.Path, item.ToBytes().Length, null));
    }

    private static ServerSentEvent ItemOf(StoreArgumentValues values)
    {
        var data = values.Text("data");
        var comment = values.Text("comment");
        if (data is null && comment is null)
        {
            throw new ArgumentException("Give data or comment.");
        }

        if (comment is null)
        {
            return ServerSentEvent.CreateEvent(data!, values.Text("id"), values.Text("event"));
        }

        return data is not null || values.IsGiven("id") || values.IsGiven("event")
            ? throw new ArgumentException("A comment is not given with data, id or event.")
            : ServerSentEvent.CreateComment(comment);
    }

    private static void EndStream(ServerSentEventStreams streams, ISurlEventPublisher events, StoreArgumentValues values)
    {
        var stream = StreamOf(streams, values);
        stream.End();
        events.Publish(new StoreChangedEvent(Name, Ended, stream.Path, null, null));
    }

    private static ServerSentEventStream StreamOf(ServerSentEventStreams streams, StoreArgumentValues values) =>
        streams.TryGet(values.Text("path")!, out var stream) ? stream : throw new ArgumentException("No stream is held at that path.");

    private static Task WriteStreams(ServerSentEventStreams streams, IStoreResultWriter writer)
    {
        writer.BeginList("streams");
        foreach (var stream in streams.Streams)
        {
            var items = stream.Items;
            writer.BeginItem();
            writer.Text("path", stream.Path);
            writer.Number("event_count", items.Count);
            writer.Flag("open", stream.Open);
            writer.Flag("ended", stream.Ended);
            if (stream.RetryMilliseconds is { } retry)
            {
                writer.Number("retry_ms", retry);
            }

            writer.Number("readers", stream.ReaderCount);
            writer.Text("ids", string.Join('\n', items.Select(item => item.Id).OfType<string>()));
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private static Task WriteConnections(ServerSentEventStreams streams, IStoreResultWriter writer)
    {
        writer.BeginList("connections");
        foreach (var connection in streams.Connections)
        {
            writer.BeginItem();
            writer.Text("path", connection.Path);
            writer.Text("last_event_id", connection.LastEventId);
            writer.Text("resumed", connection.Resume switch
            {
                ServerSentEventResume.AfterEvent => "after-event",
                ServerSentEventResume.Restarted => "restarted",
                _ => "fresh",
            });
            writer.Number("first_event_index", connection.FirstEventIndex);
            writer.Number("events_sent", connection.EventsSent);
            writer.Number("bytes_sent", connection.BytesSent);
            writer.Text("state", connection.State.ToString().ToLower(CultureInfo.InvariantCulture));
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }
}
