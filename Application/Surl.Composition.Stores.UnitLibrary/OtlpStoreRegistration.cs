using System.Globalization;
using Surl.Otlp;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the telemetry the OTLP receiver accepted to whole-instance reset, snapshot and restore and describes how a test reads it as
/// data (ADR-0212 decisions 5 to 7): the <c>otlp</c> store, held only by an instance that has a receiver. <c>read_spans</c>,
/// <c>read_metrics</c> and <c>read_logs</c> read records after a sequence with filters ANDed, <c>list_exports</c> lists one summary
/// per export, <c>add_export</c> seeds an export through the receiver's own decoders and <c>clear</c> empties the store. Every host
/// reaches them through the generic store operations. A read reports <c>dropped</c>, how many records the bound of
/// <see cref="OtlpTelemetryStore.MaxRecordsPerSignal"/> has dropped since the last reset, and <c>has_more</c>. The store publishes
/// <c>written</c> per accepted export (named <c>traces/12/3</c>), <c>seeded</c>, <c>reset</c> and <c>restored</c>; no change carries
/// an attribute value or a log body.
/// </summary>
public static class OtlpStoreRegistration
{
    private const int DefaultLimit = 100;
    private const int MaxLimit = 1000;

    private static readonly string[] SpanKinds = ["unspecified", "internal", "server", "client", "producer", "consumer"];
    private static readonly string[] StatusCodes = ["unset", "ok", "error"];
    private static readonly string[] MetricTypes = ["gauge", "sum", "histogram", "exponential_histogram", "summary", "none"];
    private static readonly string[] Signals = ["traces", "metrics", "logs"];

    /// <summary>The store's name, <c>otlp</c>.</summary>
    public static StoreName Name { get; } = new("otlp");

    /// <summary>Describes the store's operations over <paramref name="telemetry"/>.</summary>
    /// <param name="telemetry">The telemetry the operations run against.</param>
    /// <param name="events">Where a change is published.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(OtlpTelemetryStore telemetry, ISurlEventPublisher events) =>
    [
        new(
            "read_spans",
            StoreOperationKind.Read,
            "Reads the spans received, oldest first, after a sequence; filters are ANDed. Reports dropped (spans lost to the 10,000 bound since the last reset) and has_more.",
            [.. Paging(), .. SpanFilters()],
            (values, writer, cancellationToken) => RefuseOrRun(cancellationToken, () => ReadSpans(telemetry, values, writer))),
        new(
            "read_metrics",
            StoreOperationKind.Read,
            "Reads the metrics received, oldest first, after a sequence; filters are ANDed. Reports dropped (metrics lost to the 10,000 bound since the last reset) and has_more.",
            [.. Paging(), .. MetricFilters()],
            (values, writer, cancellationToken) => RefuseOrRun(cancellationToken, () => ReadMetrics(telemetry, values, writer))),
        new(
            "read_logs",
            StoreOperationKind.Read,
            "Reads the log records received, oldest first, after a sequence; filters are ANDed. Reports dropped (records lost to the 10,000 bound since the last reset) and has_more.",
            [.. Paging(), .. LogFilters()],
            (values, writer, cancellationToken) => RefuseOrRun(cancellationToken, () => ReadLogs(telemetry, values, writer))),
        new(
            "list_exports",
            StoreOperationKind.List,
            "Lists one summary per export received: sequence, signal, encoding, path, time, the first resource's attributes and the record and byte counts.",
            [.. Paging(), new StoreArgument("signal", StoreArgumentType.Text, false, "Only this signal's exports: traces, metrics or logs.")],
            (values, writer, cancellationToken) => RefuseOrRun(cancellationToken, () => ListExports(telemetry, values, writer))),
        new(
            "add_export",
            StoreOperationKind.Seed,
            "Adds an export as if it had been posted: decoded by the receiver's own code and refused, with its reason, when malformed.",
            [
                new StoreArgument("signal", StoreArgumentType.Text, true, "traces, metrics or logs."),
                new StoreArgument("content_type", StoreArgumentType.Text, false, "application/json (the default) or application/x-protobuf."),
                new StoreArgument("body", StoreArgumentType.Bytes, false, "The export body; as text on the command line."),
                new StoreArgument("body_base64", StoreArgumentType.Text, false, "The export body as base64, for protobuf; not with body."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => AddExport(telemetry, values))),
        new(
            "clear",
            StoreOperationKind.Seed,
            "Empties the store: every record, export summary and drop count, and the sequence starts again at 1. Publishes reset.",
            [],
            (_, _, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                telemetry.Empty();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, Name.Text, null, null));
                return Task.CompletedTask;
            }),
    ];

    /// <summary>Builds the store that resets, snapshots and restores <paramref name="telemetry"/> and describes its operations.</summary>
    /// <param name="telemetry">The instance's telemetry, which the receiver's sink is.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store.</returns>
    public static DelegateStoreAdapter For(OtlpTelemetryStore telemetry, ISurlEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(events);

        return new DelegateStoreAdapter(
            Name,
            _ =>
            {
                telemetry.Empty();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, Name.Text, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var (restore, byteCount) = telemetry.TakeSnapshot();
                return Task.FromResult(new TakenSnapshot(
                    Name,
                    byteCount,
                    _ =>
                    {
                        restore();
                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, Name.Text, null, null));
                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(telemetry, events),
            Subject = telemetry,
        };
    }

    private static StoreArgument[] Paging() =>
    [
        new("after", StoreArgumentType.Integer, false, "Only records of exports numbered above this sequence; 0 by default."),
        new("limit", StoreArgumentType.Integer, false, "The most records to return, 1 to 1000; 100 by default."),
    ];

    private static StoreArgument[] SpanFilters() =>
    [
        Text("trace_id", "Only spans of this trace id (hex)."),
        Text("span_id", "Only the span with this span id (hex)."),
        Text("name", "Only spans with exactly this name."),
        Text("name_contains", "Only spans whose name contains this text."),
        Text("service_name", "Only spans whose resource has this service.name."),
        Text("kind", $"Only spans of this kind: unspecified, internal, server, client, producer or consumer."),
        Text("status", "Only spans with this status code: unset, ok or error."),
        Text("attribute", "Only spans with an attribute key=value; a scalar's text, or the JSON of an array or kvlist."),
    ];

    private static StoreArgument[] MetricFilters() =>
    [
        Text("name", "Only metrics with exactly this name."),
        Text("name_contains", "Only metrics whose name contains this text."),
        Text("type", "Only metrics of this type: gauge, sum, histogram, exponential_histogram, summary or none."),
        Text("service_name", "Only metrics whose resource has this service.name."),
    ];

    private static StoreArgument[] LogFilters() =>
    [
        new("severity_min", StoreArgumentType.Integer, false, "Only records of this severity number (0 to 24) or higher."),
        Text("body_contains", "Only records whose body contains this text."),
        Text("trace_id", "Only records of this trace id (hex)."),
        Text("service_name", "Only records whose resource has this service.name."),
        Text("attribute", "Only records with an attribute key=value."),
    ];

    private static StoreArgument Text(string name, string description) => new(name, StoreArgumentType.Text, false, description);

    // What the store cannot hold or decode is its own refusal, in the receiver's fixed words; it never carries the body.
    private static Task RefuseOrRun(CancellationToken cancellationToken, Action run)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            run();
            return Task.CompletedTask;
        }
        catch (ArgumentException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private static void AddExport(OtlpTelemetryStore telemetry, StoreArgumentValues values)
    {
        var signal = Choice(values, "signal", Signals)!;
        var text = values.Text("body_base64");
        if (values.IsGiven("body") == (text is not null))
        {
            throw new ArgumentException("Give body or body_base64, not both and not neither.");
        }

        ReadOnlyMemory<byte> body = text is null ? values.Bytes("body") : DecodeBase64(text);
        telemetry.AddExport((OtlpSignal)Array.IndexOf(Signals, signal), values.Text("content_type") ?? "application/json", body);
    }

    private static byte[] DecodeBase64(string text)
    {
        try
        {
            return Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            throw new ArgumentException("body_base64 is not valid base64.");
        }
    }

    // A text argument that must be one of a few words; the refusal names the argument and the words, never more.
    private static string? Choice(StoreArgumentValues values, string name, string[]? allowed)
    {
        var given = values.Text(name);

        return given is null || allowed is null || Array.IndexOf(allowed, given) >= 0
            ? given
            : throw new ArgumentException($"{name} must be one of {string.Join(", ", allowed)}.");
    }

    private static (long After, int Limit) PagingOf(StoreArgumentValues values)
    {
        var after = values.Integer("after") ?? 0;
        var limit = values.Integer("limit") ?? DefaultLimit;
        if (after < 0)
        {
            throw new ArgumentException("after must not be negative.");
        }

        return limit is >= 1 and <= MaxLimit ? (after, (int)limit) : throw new ArgumentException($"limit must be 1 to {MaxLimit}.");
    }

    private static void AddTest<T>(
        List<Func<OtlpStoredRecord<T>, bool>> tests,
        StoreArgumentValues values,
        string name,
        Func<string, Func<OtlpStoredRecord<T>, bool>> make,
        string[]? allowed = null)
    {
        if (Choice(values, name, allowed) is { } given)
        {
            tests.Add(make(given));
        }
    }

    private static Func<OtlpStoredRecord<T>, bool> AllOf<T>(List<Func<OtlpStoredRecord<T>, bool>> tests) =>
        held => tests.TrueForAll(test => test(held));

    private static bool IdEquals(string held, string wanted) => string.Equals(held, wanted, StringComparison.OrdinalIgnoreCase);

    private static bool ServiceNameIs(IReadOnlyList<OtlpAttribute> resource, string name) =>
        resource.Any(attribute => attribute.Key == "service.name" && attribute.Value.Text == name);

    // key=value, split at the first =; the value is a scalar's text or the JSON of an array or kvlist.
    private static Func<IReadOnlyList<OtlpAttribute>, bool> AttributeIs(string text)
    {
        var separator = text.IndexOf('=', StringComparison.Ordinal);
        if (separator < 0)
        {
            throw new ArgumentException("attribute must be key=value.");
        }

        var (key, wanted) = (text[..separator], text[(separator + 1)..]);

        return attributes => attributes.Any(attribute => attribute.Key == key && ValueText(attribute.Value) == wanted);
    }

    private static Func<OtlpStoredRecord<T>, bool> AttributeTest<T>(string text, Func<T, IReadOnlyList<OtlpAttribute>> attributesOf)
    {
        var matches = AttributeIs(text);

        return held => matches(attributesOf(held.Record));
    }

    private static string ValueText(OtlpValue value) =>
        value.Type is "array" or "kvlist" ? OtlpAttributeJson.OfValue(value) : value.Text;

    private static void ReadSpans(OtlpTelemetryStore telemetry, StoreArgumentValues values, IStoreResultWriter writer)
    {
        var (after, limit) = PagingOf(values);
        List<Func<OtlpStoredRecord<OtlpSpan>, bool>> tests = [];
        AddTest(tests, values, "trace_id", wanted => held => IdEquals(held.Record.TraceId, wanted));
        AddTest(tests, values, "span_id", wanted => held => IdEquals(held.Record.SpanId, wanted));
        AddTest(tests, values, "name", wanted => held => held.Record.Name == wanted);
        AddTest(tests, values, "name_contains", wanted => held => held.Record.Name.Contains(wanted, StringComparison.Ordinal));
        AddTest(tests, values, "service_name", wanted => held => ServiceNameIs(held.Record.ResourceAttributes, wanted));
        AddTest(tests, values, "kind", wanted => held => held.Record.Kind == wanted, SpanKinds);
        AddTest(tests, values, "status", wanted => held => held.Record.StatusCode == wanted, StatusCodes);
        AddTest(tests, values, "attribute", wanted => AttributeTest<OtlpSpan>(wanted, span => span.Attributes));
        var page = telemetry.ReadSpans(after, limit, AllOf(tests));
        WritePage(writer, "spans", page, span => WriteSpan(writer, span));
    }

    private static void ReadMetrics(OtlpTelemetryStore telemetry, StoreArgumentValues values, IStoreResultWriter writer)
    {
        var (after, limit) = PagingOf(values);
        List<Func<OtlpStoredRecord<OtlpMetric>, bool>> tests = [];
        AddTest(tests, values, "name", wanted => held => held.Record.Name == wanted);
        AddTest(tests, values, "name_contains", wanted => held => held.Record.Name.Contains(wanted, StringComparison.Ordinal));
        AddTest(tests, values, "type", wanted => held => held.Record.Type == wanted, MetricTypes);
        AddTest(tests, values, "service_name", wanted => held => ServiceNameIs(held.Record.ResourceAttributes, wanted));
        var page = telemetry.ReadMetrics(after, limit, AllOf(tests));
        WritePage(writer, "metrics", page, metric => WriteMetric(writer, metric));
    }

    private static void ReadLogs(OtlpTelemetryStore telemetry, StoreArgumentValues values, IStoreResultWriter writer)
    {
        var (after, limit) = PagingOf(values);
        var severityMin = values.Integer("severity_min");
        if (severityMin is < 0 or > 24)
        {
            throw new ArgumentException("severity_min must be 0 to 24.");
        }

        List<Func<OtlpStoredRecord<OtlpLogRecord>, bool>> tests = [held => held.Record.SeverityNumber >= (severityMin ?? 0)];
        AddTest(tests, values, "body_contains", wanted => held => held.Record.Body.Contains(wanted, StringComparison.Ordinal));
        AddTest(tests, values, "trace_id", wanted => held => IdEquals(held.Record.TraceId, wanted));
        AddTest(tests, values, "service_name", wanted => held => ServiceNameIs(held.Record.ResourceAttributes, wanted));
        AddTest(tests, values, "attribute", wanted => AttributeTest<OtlpLogRecord>(wanted, record => record.Attributes));
        var page = telemetry.ReadLogs(after, limit, AllOf(tests));
        WritePage(writer, "logs", page, record => WriteLog(writer, record));
    }

    private static void ListExports(OtlpTelemetryStore telemetry, StoreArgumentValues values, IStoreResultWriter writer)
    {
        var (after, limit) = PagingOf(values);
        var signal = Choice(values, "signal", Signals);
        var page = telemetry.ListExports(signal is null ? null : (OtlpSignal)Array.IndexOf(Signals, signal), after, limit);
        WritePage(
            writer,
            "exports",
            new OtlpPage<OtlpStoredRecord<OtlpStoredExport>>([.. page.Items.Select(export => new OtlpStoredRecord<OtlpStoredExport>(export, export))], page.HasMore, page.Dropped),
            export =>
            {
                writer.Number("record_count", export.RecordCount);
                writer.Number("byte_count", export.ByteCount);
                writer.Text("resource_attributes", OtlpAttributeJson.Of(export.ResourceAttributes));
            });
    }

    private static void WritePage<T>(IStoreResultWriter writer, string list, OtlpPage<OtlpStoredRecord<T>> page, Action<T> writeMembers)
    {
        writer.Number("dropped", page.Dropped);
        writer.Flag("has_more", page.HasMore);
        writer.BeginList(list);
        foreach (var held in page.Items)
        {
            writer.BeginItem();
            writer.Number("sequence", held.Export.Sequence);
            writer.Text("signal", SignalName(held.Export.Signal));
            writer.Text("received", held.Export.Received.ToString("O", CultureInfo.InvariantCulture));
            writer.Text("encoding", held.Export.Encoding == OtlpEncoding.Json ? "json" : "protobuf");
            writer.Text("path", held.Export.Path);
            writeMembers(held.Record);
            writer.EndItem();
        }

        writer.EndList();
    }

    private static string SignalName(OtlpSignal signal) => Signals[(int)signal];

    private static void WriteSpan(IStoreResultWriter writer, OtlpSpan span)
    {
        writer.Text("trace_id", span.TraceId);
        writer.Text("span_id", span.SpanId);
        writer.Text("parent_span_id", span.ParentSpanId);
        writer.Text("trace_state", span.TraceState);
        writer.Number("flags", span.Flags);
        writer.Text("name", span.Name);
        writer.Text("kind", span.Kind);
        writer.Text("start_time_unix_nano", span.StartTimeUnixNano);
        writer.Text("end_time_unix_nano", span.EndTimeUnixNano);
        writer.Text("attributes", OtlpAttributeJson.Of(span.Attributes));
        writer.Number("dropped_attributes_count", span.DroppedAttributesCount);
        writer.Text("status_code", span.StatusCode);
        writer.Text("status_message", span.StatusMessage);
        writer.Text("events", OtlpRecordJson.SpanEvents(span.Events));
        writer.Number("dropped_events_count", span.DroppedEventsCount);
        writer.Text("links", OtlpRecordJson.SpanLinks(span.Links));
        writer.Number("dropped_links_count", span.DroppedLinksCount);
        WriteScope(writer, span.ResourceAttributes, span.ScopeName, span.ScopeVersion, span.ScopeAttributes);
    }

    private static void WriteMetric(IStoreResultWriter writer, OtlpMetric metric)
    {
        writer.Text("name", metric.Name);
        writer.Text("description", metric.Description);
        writer.Text("unit", metric.Unit);
        writer.Text("type", metric.Type);
        writer.Text("aggregation_temporality", metric.AggregationTemporality);
        writer.Flag("is_monotonic", metric.IsMonotonic);
        writer.Text("data_points", OtlpRecordJson.DataPoints(metric.DataPoints));
        WriteScope(writer, metric.ResourceAttributes, metric.ScopeName, metric.ScopeVersion, metric.ScopeAttributes);
    }

    private static void WriteLog(IStoreResultWriter writer, OtlpLogRecord record)
    {
        writer.Text("time_unix_nano", record.TimeUnixNano);
        writer.Text("observed_time_unix_nano", record.ObservedTimeUnixNano);
        writer.Number("severity_number", record.SeverityNumber);
        writer.Text("severity_text", record.SeverityText);
        writer.Text("body_type", record.BodyType);
        writer.Text("body", record.Body);
        writer.Text("attributes", OtlpAttributeJson.Of(record.Attributes));
        writer.Number("dropped_attributes_count", record.DroppedAttributesCount);
        writer.Number("flags", record.Flags);
        writer.Text("trace_id", record.TraceId);
        writer.Text("span_id", record.SpanId);
        writer.Text("event_name", record.EventName);
        WriteScope(writer, record.ResourceAttributes, record.ScopeName, record.ScopeVersion, record.ScopeAttributes);
    }

    private static void WriteScope(
        IStoreResultWriter writer,
        IReadOnlyList<OtlpAttribute> resource,
        string scopeName,
        string scopeVersion,
        IReadOnlyList<OtlpAttribute> scopeAttributes)
    {
        writer.Text("resource_attributes", OtlpAttributeJson.Of(resource));
        writer.Text("scope_name", scopeName);
        writer.Text("scope_version", scopeVersion);
        writer.Text("scope_attributes", OtlpAttributeJson.Of(scopeAttributes));
    }
}
