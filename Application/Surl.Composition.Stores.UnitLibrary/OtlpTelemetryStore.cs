using Surl.Otlp;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The spans, metrics and log records the OTLP receiver accepted, kept in memory for a test to read (ADR-0212 decisions 5 to 7).
/// It is the receiver's <see cref="IOtlpExportSink"/>: each accepted export gets the next sequence number (from 1, shared by the
/// three signals), is kept with the instant the injected clock gave, and publishes one <c>Written</c> change named
/// <c>&lt;signal&gt;/&lt;sequence&gt;/&lt;record count&gt;</c> with the body size and the exchange of the request that sent it. Each signal holds at most
/// <see cref="MaxRecordsPerSignal"/> records and as many export summaries; past it the oldest are dropped and counted, and a read
/// reports the count. Nothing is written to disk, and no change carries an attribute value or a log body.
/// </summary>
public sealed class OtlpTelemetryStore : IOtlpExportSink
{
    /// <summary>The most records of one signal the store holds, 10,000; the most export summaries per signal too.</summary>
    public const int MaxRecordsPerSignal = 10_000;

    private readonly Lock gate = new();
    private readonly TimeProvider clock;
    private readonly ISurlEventPublisher events;
    private readonly int capacity;
    private readonly OtlpBook<OtlpStoredRecord<OtlpSpan>> spans = new();
    private readonly OtlpBook<OtlpStoredRecord<OtlpMetric>> metrics = new();
    private readonly OtlpBook<OtlpStoredRecord<OtlpLogRecord>> logs = new();
    private readonly OtlpBook<OtlpStoredExport>[] exports = [new(), new(), new()];
    private long nextSequence = 1;

    /// <summary>Creates an empty store.</summary>
    /// <param name="clock">Tells the instant an export was received.</param>
    /// <param name="events">Where each change is published.</param>
    /// <param name="capacity">The most records and summaries of one signal to hold.</param>
    internal OtlpTelemetryStore(TimeProvider clock, ISurlEventPublisher events, int capacity)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(events);
        this.clock = clock;
        this.events = events;
        this.capacity = capacity;
    }

    /// <summary>Creates an empty store holding <see cref="MaxRecordsPerSignal"/> of each signal.</summary>
    /// <param name="clock">Tells the instant an export was received.</param>
    /// <param name="events">Where each change is published.</param>
    public OtlpTelemetryStore(TimeProvider clock, ISurlEventPublisher events)
        : this(clock, events, MaxRecordsPerSignal)
    {
    }

    /// <inheritdoc />
    public void AcceptSpans(OtlpExport export, IReadOnlyList<OtlpSpan> spans) =>
        PublishWritten(Keep(OtlpSignal.Traces, export, this.spans, spans, span => span.ResourceAttributes), export.ExchangeId);

    /// <inheritdoc />
    public void AcceptMetrics(OtlpExport export, IReadOnlyList<OtlpMetric> metrics) =>
        PublishWritten(Keep(OtlpSignal.Metrics, export, this.metrics, metrics, metric => metric.ResourceAttributes), export.ExchangeId);

    /// <inheritdoc />
    public void AcceptLogs(OtlpExport export, IReadOnlyList<OtlpLogRecord> logs) =>
        PublishWritten(Keep(OtlpSignal.Logs, export, this.logs, logs, log => log.ResourceAttributes), export.ExchangeId);

    /// <summary>Gets the spans after a sequence that a test passes, oldest first.</summary>
    /// <param name="after">Only exports numbered above this.</param>
    /// <param name="limit">The most spans to return.</param>
    /// <param name="matches">What a span must satisfy.</param>
    /// <returns>The page.</returns>
    internal OtlpPage<OtlpStoredRecord<OtlpSpan>> ReadSpans(long after, int limit, Func<OtlpStoredRecord<OtlpSpan>, bool> matches) => Read(spans, after, limit, matches);

    /// <summary>Gets the metrics after a sequence, oldest first.</summary>
    /// <param name="after">Only exports numbered above this.</param>
    /// <param name="limit">The most metrics to return.</param>
    /// <param name="matches">What a metric must satisfy.</param>
    /// <returns>The page.</returns>
    internal OtlpPage<OtlpStoredRecord<OtlpMetric>> ReadMetrics(long after, int limit, Func<OtlpStoredRecord<OtlpMetric>, bool> matches) => Read(metrics, after, limit, matches);

    /// <summary>Gets the log records after a sequence, oldest first.</summary>
    /// <param name="after">Only exports numbered above this.</param>
    /// <param name="limit">The most records to return.</param>
    /// <param name="matches">What a record must satisfy.</param>
    /// <returns>The page.</returns>
    internal OtlpPage<OtlpStoredRecord<OtlpLogRecord>> ReadLogs(long after, int limit, Func<OtlpStoredRecord<OtlpLogRecord>, bool> matches) => Read(logs, after, limit, matches);

    /// <summary>Gets the export summaries after a sequence, oldest first.</summary>
    /// <param name="signal">Only this signal's, or every signal's when <see langword="null"/>.</param>
    /// <param name="after">Only exports numbered above this.</param>
    /// <param name="limit">The most summaries to return.</param>
    /// <returns>The page.</returns>
    internal OtlpPage<OtlpStoredExport> ListExports(OtlpSignal? signal, long after, int limit)
    {
        lock (gate)
        {
            var books = signal is { } only ? [exports[(int)only]] : exports;
            var matching = books.SelectMany(book => book.Items).Where(export => export.Sequence > after).OrderBy(export => export.Sequence).ToList();

            return new OtlpPage<OtlpStoredExport>([.. matching.Take(limit)], matching.Count > limit, books.Sum(book => book.Dropped));
        }
    }

    /// <summary>Decodes an export as a posted one is decoded and keeps it, publishing <c>Seeded</c> instead of <c>Written</c>.</summary>
    /// <param name="signal">The signal the body carries.</param>
    /// <param name="contentType">The media type the body is in.</param>
    /// <param name="body">The body.</param>
    /// <returns>The sequence number the export was given.</returns>
    /// <exception cref="ArgumentException">The body is refused; the message is the receiver's fixed reason.</exception>
    internal long AddExport(OtlpSignal signal, string contentType, ReadOnlyMemory<byte> body)
    {
        var quiet = new QuietSink(this);
        var path = signal switch
        {
            OtlpSignal.Traces => "/v1/traces",
            OtlpSignal.Metrics => "/v1/metrics",
            _ => "/v1/logs",
        };
        var reply = new OtlpReceiver(quiet).Receive(path, contentType, null, body, false);
        if (reply.StatusCode != 200)
        {
            throw new ArgumentException(OtlpReplyReason.Of(reply));
        }

        events.Publish(new StoreChangedEvent(OtlpStoreRegistration.Name, StoreChange.Seeded, OtlpStoreRegistration.Name.Text, body.Length, null));

        return quiet.Sequence;
    }

    /// <summary>Empties the store, every record, summary and drop count, and starts the sequence again at 1. Publishes nothing.</summary>
    internal void Empty()
    {
        lock (gate)
        {
            spans.Clear();
            metrics.Clear();
            logs.Clear();
            Array.ForEach(exports, book => book.Clear());
            nextSequence = 1;
        }
    }

    /// <summary>Takes what the store holds.</summary>
    /// <returns>A function that puts it back, and the bytes of the bodies of the exports held.</returns>
    internal (Action Restore, long ByteCount) TakeSnapshot()
    {
        lock (gate)
        {
            var (heldSpans, heldMetrics, heldLogs) = (spans.Copy(), metrics.Copy(), logs.Copy());
            var heldExports = exports.Select(book => book.Copy()).ToArray();
            var heldSequence = nextSequence;
            var byteCount = heldExports.Sum(copy => copy.Items.Sum(export => (long)export.ByteCount));

            return (
                () =>
                {
                    lock (gate)
                    {
                        spans.Restore(heldSpans);
                        metrics.Restore(heldMetrics);
                        logs.Restore(heldLogs);
                        for (var index = 0; index < exports.Length; index++)
                        {
                            exports[index].Restore(heldExports[index]);
                        }

                        nextSequence = heldSequence;
                    }
                },
                byteCount);
        }
    }

    private OtlpPage<OtlpStoredRecord<T>> Read<T>(OtlpBook<OtlpStoredRecord<T>> book, long after, int limit, Func<OtlpStoredRecord<T>, bool> matches)
    {
        lock (gate)
        {
            var matching = book.Items.Where(held => held.Export.Sequence > after && matches(held)).Take(limit + 1).ToList();

            return new OtlpPage<OtlpStoredRecord<T>>([.. matching.Take(limit)], matching.Count > limit, book.Dropped);
        }
    }

    private OtlpStoredExport Keep<T>(
        OtlpSignal signal,
        OtlpExport export,
        OtlpBook<OtlpStoredRecord<T>> book,
        IReadOnlyList<T> records,
        Func<T, IReadOnlyList<OtlpAttribute>> resourceOf)
    {
        lock (gate)
        {
            var header = new OtlpStoredExport(
                nextSequence++,
                signal,
                clock.GetUtcNow(),
                export.Encoding,
                export.Path,
                records.Count,
                export.ByteCount,
                records.Count == 0 ? [] : resourceOf(records[0]));
            book.Add(records.Select(record => new OtlpStoredRecord<T>(header, record)), capacity);
            exports[(int)signal].Add([header], capacity);

            return header;
        }
    }

    private void PublishWritten(OtlpStoredExport export, long? exchangeId)
    {
        var signal = export.Signal switch
        {
            OtlpSignal.Traces => "traces",
            OtlpSignal.Metrics => "metrics",
            _ => "logs",
        };
        events.Publish(new StoreChangedEvent(OtlpStoreRegistration.Name, StoreChange.Written, $"{signal}/{export.Sequence}/{export.RecordCount}", export.ByteCount, exchangeId));
    }

    // Keeps what the receiver decoded without publishing, for add_export, which publishes Seeded itself.
    private sealed class QuietSink(OtlpTelemetryStore store) : IOtlpExportSink
    {
        public long Sequence { get; private set; }

        public void AcceptSpans(OtlpExport export, IReadOnlyList<OtlpSpan> spans) =>
            Sequence = store.Keep(OtlpSignal.Traces, export, store.spans, spans, span => span.ResourceAttributes).Sequence;

        public void AcceptMetrics(OtlpExport export, IReadOnlyList<OtlpMetric> metrics) =>
            Sequence = store.Keep(OtlpSignal.Metrics, export, store.metrics, metrics, metric => metric.ResourceAttributes).Sequence;

        public void AcceptLogs(OtlpExport export, IReadOnlyList<OtlpLogRecord> logs) =>
            Sequence = store.Keep(OtlpSignal.Logs, export, store.logs, logs, log => log.ResourceAttributes).Sequence;
    }
}

/// <summary>One page of what a read found.</summary>
/// <typeparam name="T">What the page holds.</typeparam>
/// <param name="Items">The items, oldest first.</param>
/// <param name="HasMore">Whether more matched than the limit let through.</param>
/// <param name="Dropped">How many the bound has dropped since the last reset.</param>
internal sealed record OtlpPage<T>(IReadOnlyList<T> Items, bool HasMore, long Dropped);
