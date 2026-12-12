using System.Text;
using Surl.Core;
using Surl.Otlp;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>otlp</c> store (ADR-0212 decisions 5 to 7) over telemetry fed directly, with no server started: exports are seeded or
/// handed through the receiver's sink, read back through the generic operations, and reset, snapshotted and restored with the
/// instance.
/// </summary>
[TestClass]
public sealed class OtlpStoreOperationsTests
{
    private const string TraceA = "0102030405060708090a0b0c0d0e0f10";
    private const string TraceB = "ffffffffffffffffffffffffffffffff";

    private static readonly StoreName Otlp = new("otlp");

    public TestContext TestContext { get; set; } = null!;

    private static string Spans(params (string TraceId, string Name, string Service)[] spans) =>
        "{\"resourceSpans\":[" + string.Join(',', spans.Select(span =>
            "{\"resource\":{\"attributes\":[{\"key\":\"host\",\"value\":{\"stringValue\":\"h\"}},{\"key\":\"service.name\",\"value\":{\"stringValue\":\"" + span.Service + "\"}}]},"
            + "\"scopeSpans\":[{\"scope\":{\"name\":\"lib\",\"version\":\"1.0\"},\"spans\":[{\"traceId\":\"" + span.TraceId + "\",\"spanId\":\"a1a2a3a4a5a6a7a8\","
            + "\"name\":\"" + span.Name + "\",\"kind\":2,\"startTimeUnixNano\":\"10\",\"endTimeUnixNano\":\"20\","
            + "\"attributes\":[{\"key\":\"http.method\",\"value\":{\"stringValue\":\"GET\"}},{\"key\":\"list\",\"value\":{\"arrayValue\":{\"values\":[{\"intValue\":\"1\"}]}}}],"
            + "\"status\":{\"code\":1,\"message\":\"fine\"},\"events\":[{\"name\":\"ev\",\"timeUnixNano\":\"15\"}],"
            + "\"links\":[{\"traceId\":\"" + TraceB + "\",\"spanId\":\"b1b2b3b4b5b6b7b8\"}]}]}]}")) + "]}";

    private const string MetricsJson =
        "{\"resourceMetrics\":[{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"api\"}}]},\"scopeMetrics\":[{\"metrics\":["
        + "{\"name\":\"requests\",\"unit\":\"1\",\"sum\":{\"aggregationTemporality\":2,\"isMonotonic\":true,\"dataPoints\":[{\"asInt\":\"3\",\"timeUnixNano\":\"5\"}]}},"
        + "{\"name\":\"latency\",\"histogram\":{\"aggregationTemporality\":1,\"dataPoints\":[{\"count\":\"2\",\"sum\":1.5,\"bucketCounts\":[\"1\",\"1\"],\"explicitBounds\":[0.5]}]}}]}]}]}";

    private const string LogsJson =
        "{\"resourceLogs\":[{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"web\"}}]},\"scopeLogs\":[{\"logRecords\":["
        + "{\"severityNumber\":9,\"severityText\":\"INFO\",\"body\":{\"stringValue\":\"hello world\"},\"traceId\":\"" + TraceA + "\","
        + "\"attributes\":[{\"key\":\"list\",\"value\":{\"arrayValue\":{\"values\":[{\"intValue\":\"1\"}]}}}]},"
        + "{\"severityNumber\":17,\"severityText\":\"ERROR\",\"body\":{\"stringValue\":\"boom\"},\"attributes\":[{\"key\":\"code\",\"value\":{\"intValue\":\"7\"}}]}]}]}]}";

    private sealed class Rig
    {
        public required TestStoreInstance Instance { get; init; }

        public required OtlpTelemetryStore Telemetry { get; init; }
    }

    private static Rig Create(TimeProvider? clock = null, int? capacity = null)
    {
        OtlpTelemetryStore? telemetry = null;
        var instance = TestStoreInstance.Create(
            timeProvider: clock,
            additionalStoresOverEvents:
            [
                events =>
                {
                    telemetry = capacity is { } limit
                        ? new OtlpTelemetryStore(clock ?? TimeProvider.System, events, limit)
                        : new OtlpTelemetryStore(clock ?? TimeProvider.System, events);
                    return OtlpStoreRegistration.For(telemetry, events);
                },
            ]);

        return new Rig { Instance = instance, Telemetry = telemetry! };
    }

    private async Task<List<string>> RunAsync(Rig rig, string operation, params (string Name, object Value)[] given)
    {
        var writer = new TestStoreResultWriter();
        await rig.Instance.Stores.RunOperationAsync(
            Otlp,
            operation,
            given.ToDictionary(
                pair => pair.Name,
                pair => pair.Value switch
                {
                    string text => StoreArgumentValue.Text(text),
                    long number => StoreArgumentValue.Integer(number),
                    byte[] bytes => StoreArgumentValue.Bytes(bytes),
                    _ => StoreArgumentValue.Flag((bool)pair.Value),
                },
                StringComparer.Ordinal),
            writer,
            TestContext.CancellationToken);

        return writer.Written;
    }

    private async Task<string> RefusalOfAsync(Rig rig, string operation, params (string Name, object Value)[] given) =>
        (await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(rig, operation, given))).Message;

    private async Task AddAsync(Rig rig, string signal, string json) =>
        await RunAsync(rig, "add_export", ("signal", signal), ("body", Encoding.UTF8.GetBytes(json)));

    private static string[] Values(List<string> lines, string name) =>
        [.. lines.Where(line => line.StartsWith(name + "=", StringComparison.Ordinal)).Select(line => line[(name.Length + 1)..])];

    [TestMethod]
    public async Task DescribeStores_TheOtlpStore_ListsTheSixOperationsWithTheirKinds()
    {
        await using var rig = new RigScope(Create());

        var otlp = rig.Rig.Instance.Stores.DescribeStores().Single(store => store.Store == Otlp);

        CollectionAssert.AreEqual(new[] { "read_spans", "read_metrics", "read_logs", "list_exports", "add_export", "clear" }, otlp.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Read, StoreOperationKind.Read, StoreOperationKind.Read, StoreOperationKind.List, StoreOperationKind.Seed, StoreOperationKind.Seed },
            otlp.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { "after", "limit", "trace_id", "span_id", "name", "name_contains", "service_name", "kind", "status", "attribute" },
            otlp.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
    }

    [TestMethod]
    public async Task AddExport_AJsonTraceExport_IsReadBackWithEveryFieldAndPublishesOnlySeeded()
    {
        var clock = new ManualTimeProvider();
        await using var rig = new RigScope(Create(clock));
        await using var subscription = rig.Rig.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());
        var body = Spans((TraceA, "GET /", "api"));

        var seeded = await RunAsync(rig.Rig, "add_export", ("signal", "traces"), ("body", Encoding.UTF8.GetBytes(body)));
        var read = await RunAsync(rig.Rig, "read_spans");

        Assert.IsEmpty(seeded);
        var changed = TestStoreChanges.Drain(subscription).Single();
        Assert.AreEqual((Otlp, StoreChange.Seeded, "otlp", (long)body.Length), (changed.Store, changed.Change, changed.Name, changed.ByteCount));
        Assert.AreEqual("0", Values(read, "dropped").Single());
        Assert.AreEqual("False", Values(read, "has_more").Single());
        Assert.AreEqual("1", Values(read, "sequence").Single());
        Assert.AreEqual("traces", Values(read, "signal").Single());
        Assert.AreEqual(clock.GetUtcNow().ToString("O", System.Globalization.CultureInfo.InvariantCulture), Values(read, "received").Single());
        Assert.AreEqual("json", Values(read, "encoding").Single());
        Assert.AreEqual("/v1/traces", Values(read, "path").Single());
        Assert.AreEqual(TraceA, Values(read, "trace_id").Single());
        Assert.AreEqual("GET /", Values(read, "name").Single());
        Assert.AreEqual("server", Values(read, "kind").Single());
        Assert.AreEqual("ok", Values(read, "status_code").Single());
        Assert.AreEqual("fine", Values(read, "status_message").Single());
        StringAssert.Contains(Values(read, "attributes").Single(), "\"key\":\"http.method\"");
        StringAssert.Contains(Values(read, "events").Single(), "\"name\":\"ev\"");
        StringAssert.Contains(Values(read, "links").Single(), TraceB);
        StringAssert.Contains(Values(read, "resource_attributes").Single(), "service.name");
        Assert.AreEqual("lib", Values(read, "scope_name").Single());
        Assert.AreEqual("1.0", Values(read, "scope_version").Single());
    }

    [TestMethod]
    public async Task AddExport_AProtobufBodyGivenAsBase64_IsKeptAsProtobuf()
    {
        await using var rig = new RigScope(Create());
        byte[] trace = [0x0A, 0x00];

        await RunAsync(rig.Rig, "add_export", ("signal", "traces"), ("content_type", "application/x-protobuf"), ("body_base64", Convert.ToBase64String(trace)));
        var exports = await RunAsync(rig.Rig, "list_exports");

        Assert.AreEqual("protobuf", Values(exports, "encoding").Single());
        Assert.AreEqual("0", Values(exports, "record_count").Single());
        Assert.AreEqual("2", Values(exports, "byte_count").Single());
        Assert.AreEqual("[]", Values(exports, "resource_attributes").Single());
    }

    [TestMethod]
    public async Task AddExport_WhatTheReceiverOrTheArgumentsRefuse_IsTheStoresRefusalAndKeepsNothing()
    {
        await using var rig = new RigScope(Create());

        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "add_export", ("signal", "traces"), ("body", "{"u8.ToArray())), "invalid json");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "add_export", ("signal", "traces"), ("body", "{}"u8.ToArray()), ("content_type", "text/plain")), "content type");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "add_export", ("signal", "bogus"), ("body", "{}"u8.ToArray())), "signal must be one of traces, metrics, logs");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "add_export", ("signal", "traces")), "body or body_base64");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "add_export", ("signal", "traces"), ("body", "{}"u8.ToArray()), ("body_base64", "e30=")), "body or body_base64");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "add_export", ("signal", "traces"), ("body_base64", "not*base64!")), "not valid base64");
        Assert.IsEmpty(Values(await RunAsync(rig.Rig, "list_exports"), "sequence"));
    }

    [TestMethod]
    public async Task Receiver_AcceptedExports_PublishWrittenNamedBySignalSequenceAndCountWithTheBodySize()
    {
        await using var rig = new RigScope(Create());
        await using var subscription = rig.Rig.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());
        var receiver = new OtlpReceiver(rig.Rig.Telemetry);
        var logs = Encoding.UTF8.GetBytes(LogsJson);

        receiver.Receive("/v1/traces", "application/json", null, Encoding.UTF8.GetBytes(Spans((TraceA, "a", "x"), (TraceB, "b", "x"))), false);
        receiver.Receive("/v1/metrics", "application/json", null, Encoding.UTF8.GetBytes(MetricsJson), false);
        receiver.Receive("/v1/logs", "application/json", null, logs, false);
        receiver.Receive("/v1/traces", "application/json", null, "{"u8.ToArray(), false);

        var changes = TestStoreChanges.Drain(subscription);
        CollectionAssert.AreEqual(new[] { "traces/1/2", "metrics/2/2", "logs/3/2" }, changes.Select(changed => changed.Name).ToArray());
        Assert.IsTrue(changes.All(changed => changed.Store == Otlp && changed.Change == StoreChange.Written));
        Assert.AreEqual((long)logs.Length, changes[2].ByteCount);
    }

    [TestMethod]
    public async Task ReadSpans_EveryFilter_NarrowsAndTheFiltersAreAnded()
    {
        await using var rig = new RigScope(Create());
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "GET /a", "api"), (TraceB, "POST /b", "db")));

        Assert.AreEqual(2, Values(await RunAsync(rig.Rig, "read_spans"), "name").Length);
        CollectionAssert.AreEqual(new[] { "POST /b" }, Values(await RunAsync(rig.Rig, "read_spans", ("trace_id", TraceB.ToUpperInvariant())), "name"));
        CollectionAssert.AreEqual(new[] { "GET /a" }, Values(await RunAsync(rig.Rig, "read_spans", ("name", "GET /a")), "name"));
        Assert.AreEqual(2, Values(await RunAsync(rig.Rig, "read_spans", ("span_id", "A1A2A3A4A5A6A7A8")), "name").Length);
        CollectionAssert.AreEqual(new[] { "POST /b" }, Values(await RunAsync(rig.Rig, "read_spans", ("name_contains", "POST")), "name"));
        CollectionAssert.AreEqual(new[] { "GET /a" }, Values(await RunAsync(rig.Rig, "read_spans", ("service_name", "api")), "name"));
        Assert.AreEqual(2, Values(await RunAsync(rig.Rig, "read_spans", ("kind", "server")), "name").Length);
        Assert.IsEmpty(Values(await RunAsync(rig.Rig, "read_spans", ("kind", "client")), "name"));
        Assert.AreEqual(2, Values(await RunAsync(rig.Rig, "read_spans", ("status", "ok")), "name").Length);
        Assert.AreEqual(2, Values(await RunAsync(rig.Rig, "read_spans", ("attribute", "http.method=GET")), "name").Length);
        Assert.AreEqual(2, Values(await RunAsync(rig.Rig, "read_spans", ("attribute", "list={\"arrayValue\":{\"values\":[{\"intValue\":\"1\"}]}}")), "name").Length);
        Assert.IsEmpty(Values(await RunAsync(rig.Rig, "read_spans", ("attribute", "http.method=PUT")), "name"));
        CollectionAssert.AreEqual(new[] { "POST /b" }, Values(await RunAsync(rig.Rig, "read_spans", ("kind", "server"), ("service_name", "db")), "name"));
    }

    [TestMethod]
    public async Task ReadSpans_AfterLimitAndTheirRefusals_PageOldestFirstAndSayThereIsMore()
    {
        await using var rig = new RigScope(Create());
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "one", "x")));
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "two", "x")));
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "three", "x")));

        var first = await RunAsync(rig.Rig, "read_spans", ("limit", 2L));
        var rest = await RunAsync(rig.Rig, "read_spans", ("after", 2L));

        CollectionAssert.AreEqual(new[] { "one", "two" }, Values(first, "name"));
        Assert.AreEqual("True", Values(first, "has_more").Single());
        CollectionAssert.AreEqual(new[] { "three" }, Values(rest, "name"));
        Assert.AreEqual("False", Values(rest, "has_more").Single());
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "read_spans", ("limit", 0L)), "limit must be 1 to 1000");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "read_spans", ("limit", 1001L)), "limit must be 1 to 1000");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "read_spans", ("after", -1L)), "after must not be negative");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "read_spans", ("kind", "weird")), "kind must be one of");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "read_spans", ("status", "weird")), "status must be one of");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "read_spans", ("attribute", "novalue")), "key=value");
    }

    [TestMethod]
    public async Task ReadMetrics_EveryFilter_NarrowsAndShowsTheDataPoints()
    {
        await using var rig = new RigScope(Create());
        await AddAsync(rig.Rig, "metrics", MetricsJson);

        var all = await RunAsync(rig.Rig, "read_metrics");

        CollectionAssert.AreEqual(new[] { "requests", "latency" }, Values(all, "name"));
        CollectionAssert.AreEqual(new[] { "sum", "histogram" }, Values(all, "type"));
        CollectionAssert.AreEqual(new[] { "True", "False" }, Values(all, "is_monotonic"));
        StringAssert.Contains(Values(all, "data_points")[0], "\"value\":\"3\"");
        StringAssert.Contains(Values(all, "data_points")[1], "\"bucketCounts\":[\"1\",\"1\"]");
        CollectionAssert.AreEqual(new[] { "latency" }, Values(await RunAsync(rig.Rig, "read_metrics", ("name", "latency")), "name"));
        CollectionAssert.AreEqual(new[] { "requests" }, Values(await RunAsync(rig.Rig, "read_metrics", ("name_contains", "quest")), "name"));
        CollectionAssert.AreEqual(new[] { "latency" }, Values(await RunAsync(rig.Rig, "read_metrics", ("type", "histogram")), "name"));
        Assert.AreEqual(2, Values(await RunAsync(rig.Rig, "read_metrics", ("service_name", "api")), "name").Length);
        Assert.IsEmpty(Values(await RunAsync(rig.Rig, "read_metrics", ("service_name", "other")), "name"));
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "read_metrics", ("type", "weird")), "type must be one of");
    }

    [TestMethod]
    public async Task ReadLogs_EveryFilter_Narrows()
    {
        await using var rig = new RigScope(Create());
        await AddAsync(rig.Rig, "logs", LogsJson);

        var all = await RunAsync(rig.Rig, "read_logs");

        CollectionAssert.AreEqual(new[] { "hello world", "boom" }, Values(all, "body"));
        CollectionAssert.AreEqual(new[] { "boom" }, Values(await RunAsync(rig.Rig, "read_logs", ("severity_min", 10L)), "body"));
        CollectionAssert.AreEqual(new[] { "hello world" }, Values(await RunAsync(rig.Rig, "read_logs", ("body_contains", "hello")), "body"));
        CollectionAssert.AreEqual(new[] { "hello world" }, Values(await RunAsync(rig.Rig, "read_logs", ("trace_id", TraceA)), "body"));
        Assert.AreEqual(2, Values(await RunAsync(rig.Rig, "read_logs", ("service_name", "web")), "body").Length);
        CollectionAssert.AreEqual(new[] { "boom" }, Values(await RunAsync(rig.Rig, "read_logs", ("attribute", "code=7")), "body"));
        CollectionAssert.AreEqual(new[] { "hello world" }, Values(await RunAsync(rig.Rig, "read_logs", ("attribute", "list={\"arrayValue\":{\"values\":[{\"intValue\":\"1\"}]}}")), "body"));
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "read_logs", ("severity_min", 25L)), "severity_min must be 0 to 24");
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "read_logs", ("severity_min", -1L)), "severity_min must be 0 to 24");
    }

    [TestMethod]
    public async Task ListExports_OneSummaryPerExport_FilteredBySignal()
    {
        await using var rig = new RigScope(Create());
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "a", "api")));
        await AddAsync(rig.Rig, "logs", LogsJson);
        await AddAsync(rig.Rig, "metrics", MetricsJson);

        var all = await RunAsync(rig.Rig, "list_exports");
        var logs = await RunAsync(rig.Rig, "list_exports", ("signal", "logs"));
        var paged = await RunAsync(rig.Rig, "list_exports", ("after", 1L), ("limit", 1L));

        CollectionAssert.AreEqual(new[] { "1", "2", "3" }, Values(all, "sequence"));
        CollectionAssert.AreEqual(new[] { "traces", "logs", "metrics" }, Values(all, "signal"));
        CollectionAssert.AreEqual(new[] { "1", "2", "2" }, Values(all, "record_count"));
        StringAssert.Contains(Values(all, "resource_attributes")[0], "api");
        CollectionAssert.AreEqual(new[] { "2" }, Values(logs, "sequence"));
        CollectionAssert.AreEqual(new[] { "2" }, Values(paged, "sequence"));
        Assert.AreEqual("True", Values(paged, "has_more").Single());
        StringAssert.Contains(await RefusalOfAsync(rig.Rig, "list_exports", ("signal", "weird")), "signal must be one of");
    }

    [TestMethod]
    public async Task Bound_PastTheCapacity_DropsTheOldestAndReadsSayHowManyWereDropped()
    {
        await using var rig = new RigScope(Create(capacity: 2));
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "one", "x"), (TraceA, "two", "x"), (TraceA, "three", "x")));
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "four", "x")));

        var spans = await RunAsync(rig.Rig, "read_spans");
        var exports = await RunAsync(rig.Rig, "list_exports");
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "five", "x")));
        var metrics = await RunAsync(rig.Rig, "read_metrics");

        CollectionAssert.AreEqual(new[] { "three", "four" }, Values(spans, "name"));
        Assert.AreEqual("2", Values(spans, "dropped").Single());
        Assert.AreEqual("0", Values(exports, "dropped").Single());
        Assert.AreEqual("0", Values(metrics, "dropped").Single());
        Assert.AreEqual("1", Values(await RunAsync(rig.Rig, "list_exports"), "dropped").Single());
    }

    [TestMethod]
    public async Task Bound_TheDefault_IsTenThousandSpans()
    {
        await using var rig = new RigScope(Create());
        var export = new OtlpExport("/v1/traces", OtlpEncoding.Json, 1);
        var span = new OtlpSpan(TraceA, "a1a2a3a4a5a6a7a8", string.Empty, string.Empty, 0, "s", "internal", "1", "2", [], 0, "unset", string.Empty, [], 0, [], 0, [], string.Empty, string.Empty, []);

        rig.Rig.Telemetry.AcceptSpans(export, Enumerable.Repeat(span, OtlpTelemetryStore.MaxRecordsPerSignal + 1).ToArray());

        var read = await RunAsync(rig.Rig, "read_spans", ("limit", 1L));
        Assert.AreEqual(10_000, OtlpTelemetryStore.MaxRecordsPerSignal);
        Assert.AreEqual("1", Values(read, "dropped").Single());
    }

    [TestMethod]
    public async Task ResetAndClear_EmptyTheStorePublishResetNamedOtlpAndRestartTheSequenceAtOne()
    {
        await using var rig = new RigScope(Create());
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "a", "x")));
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "b", "x")));
        await using var subscription = rig.Rig.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await rig.Rig.Instance.Stores.ResetAsync(Otlp, TestContext.CancellationToken);
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "c", "x")));
        var afterReset = await RunAsync(rig.Rig, "read_spans");
        await RunAsync(rig.Rig, "clear");
        var afterClear = await RunAsync(rig.Rig, "read_spans");

        CollectionAssert.AreEqual(new[] { "c" }, Values(afterReset, "name"));
        CollectionAssert.AreEqual(new[] { "1" }, Values(afterReset, "sequence"));
        Assert.IsEmpty(Values(afterClear, "name"));
        var changes = TestStoreChanges.Drain(subscription);
        CollectionAssert.AreEqual(new[] { "reset", "seeded", "reset" }, changes.Select(changed => changed.Change.Text).ToArray());
        Assert.IsTrue(changes.All(changed => changed.Name == "otlp" || changed.Change == StoreChange.Seeded));
    }

    [TestMethod]
    public async Task SnapshotAndRestore_GiveBackTheRecordsTheSequenceAndTheDropCountAndPublishRestored()
    {
        await using var rig = new RigScope(Create(capacity: 2));
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "one", "x"), (TraceA, "two", "x"), (TraceA, "three", "x")));
        await AddAsync(rig.Rig, "logs", LogsJson);
        var snapshot = await rig.Rig.Instance.Stores.TakeSnapshotAsync(Otlp, TestContext.CancellationToken);
        await rig.Rig.Instance.Stores.ResetAsync(Otlp, TestContext.CancellationToken);
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "other", "x")));
        await using var subscription = rig.Rig.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await rig.Rig.Instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        var spans = await RunAsync(rig.Rig, "read_spans");
        await AddAsync(rig.Rig, "traces", Spans((TraceA, "next", "x")));
        var exports = await RunAsync(rig.Rig, "list_exports");

        CollectionAssert.AreEqual(new[] { "two", "three" }, Values(spans, "name"));
        Assert.AreEqual("1", Values(spans, "dropped").Single());
        CollectionAssert.AreEqual(new[] { "1", "2", "3" }, Values(exports, "sequence"));
        var restored = TestStoreChanges.Drain(subscription).First();
        Assert.AreEqual(("restored", "otlp"), (restored.Change.Text, restored.Name));
        Assert.IsGreaterThan(0L, snapshot.ByteCount);
    }

    [TestMethod]
    public async Task Constructors_NullArguments_Throw()
    {
        await using var rig = new RigScope(Create());

        Assert.ThrowsExactly<ArgumentNullException>(() => new OtlpTelemetryStore(null!, rig.Rig.Instance.Events));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OtlpTelemetryStore(TimeProvider.System, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => OtlpStoreRegistration.For(null!, rig.Rig.Instance.Events));
        Assert.ThrowsExactly<ArgumentNullException>(() => OtlpStoreRegistration.For(rig.Rig.Telemetry, null!));
    }

    [TestMethod]
    public async Task RunOperation_Cancelled_Throws()
    {
        await using var rig = new RigScope(Create());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Rig.Instance.Stores.RunOperationAsync(Otlp, "read_spans", new Dictionary<string, StoreArgumentValue>(), new TestStoreResultWriter(), cancelled.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Rig.Instance.Stores.RunOperationAsync(Otlp, "clear", new Dictionary<string, StoreArgumentValue>(), new TestStoreResultWriter(), cancelled.Token));
    }

    private sealed class RigScope(Rig rig) : IAsyncDisposable
    {
        public Rig Rig { get; } = rig;

        public ValueTask DisposeAsync() => Rig.Instance.DisposeAsync();
    }
}
