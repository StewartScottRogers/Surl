using System.IO.Compression;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build posts OpenTelemetry exports to a live, in-process <c>surl --otlp-receiver</c> (ADR-0212;
/// BL-2649). Upstream curl 8.21.0 has no telemetry option, so it posts what a test made: a JSON export with
/// <c>--json @file</c> (<c>Content-Type: application/json</c>) and a protobuf export with <c>--data-binary @file -H
/// "Content-Type: application/x-protobuf"</c>, to <c>/v1/traces</c>, <c>/v1/metrics</c> and <c>/v1/logs</c> (OTLP specification,
/// "OTLP/HTTP"). The bodies are written by hand from the specification: the JSON mapping of the <c>Export*ServiceRequest</c>
/// messages (lowerCamelCase keys, hex ids, enums as integers, 64-bit integers as decimal strings) and the field numbers of
/// <c>opentelemetry-proto</c>'s <c>trace.proto</c>, <c>common.proto</c> and <c>resource.proto</c> (fetched raw 2026-12-12:
/// <c>resource_spans = 1</c>; <c>ResourceSpans.resource = 1</c>, <c>scope_spans = 2</c>; <c>ScopeSpans.scope = 1</c>,
/// <c>spans = 2</c>; <c>Span.trace_id = 1</c>, <c>span_id = 2</c>, <c>name = 5</c>, <c>kind = 6</c>,
/// <c>start_time_unix_nano = 7</c>, <c>end_time_unix_nano = 8</c>, <c>attributes = 9</c>, <c>status = 15</c>). The receiver
/// answers <c>200</c> with the empty <c>Export*ServiceResponse</c> in the request's encoding (zero bytes for protobuf, <c>{}</c>
/// for JSON), <c>415</c> for another media type, and <c>400</c> with a <c>google.rpc.Status</c> (<c>code</c> 3) for a body it
/// cannot decode; a gzip <c>Content-Encoding</c> is accepted. Each case reads what arrived back through the <c>otlp</c> store.
/// Every request curl sends is checked against the bytes recorded with <c>Record-CurlExchange.ps1</c> on 2026-12-12
/// (Fixtures/README.md), with only the recorder's port replaced, and the same recorded bytes, body included, are replayed over a
/// socket. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlExportsTelemetryToSurlTests
{
    private const string TraceId = "5b8efff798038103d269b633813fc60c";

    private const string SpanId = "eee19b7ec3c1b174";

    private const string ServiceResource = "\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"surl-curl-test\"}}]},";

    private static readonly byte[] TraceJson = Encoding.UTF8.GetBytes(
        "{\"resourceSpans\":[{" + ServiceResource.TrimEnd(',') + ",\"scopeSpans\":[{\"scope\":{\"name\":\"curl-exporter\",\"version\":\"1.0\"},"
        + $"\"spans\":[{{\"traceId\":\"{TraceId}\",\"spanId\":\"{SpanId}\",\"name\":\"GET /hello\",\"kind\":3,"
        + "\"startTimeUnixNano\":\"1544712660000000000\",\"endTimeUnixNano\":\"1544712661000000000\","
        + "\"attributes\":[{\"key\":\"http.method\",\"value\":{\"stringValue\":\"GET\"}}],\"status\":{\"code\":1}}]}]}]}");

    private static readonly byte[] MetricsJson = Encoding.UTF8.GetBytes(
        "{\"resourceMetrics\":[{" + ServiceResource.TrimEnd(',') + ",\"scopeMetrics\":[{\"scope\":{\"name\":\"curl-exporter\"},"
        + "\"metrics\":[{\"name\":\"curl.transfers\",\"unit\":\"1\",\"sum\":{\"dataPoints\":[{\"asInt\":\"3\","
        + "\"startTimeUnixNano\":\"1544712660000000000\",\"timeUnixNano\":\"1544712661000000000\"}],"
        + "\"aggregationTemporality\":2,\"isMonotonic\":true}}]}]}]}");

    private static readonly byte[] LogsJson = Encoding.UTF8.GetBytes(
        "{\"resourceLogs\":[{" + ServiceResource.TrimEnd(',') + ",\"scopeLogs\":[{\"scope\":{\"name\":\"curl-exporter\"},"
        + "\"logRecords\":[{\"timeUnixNano\":\"1544712660300000000\",\"severityNumber\":9,\"severityText\":\"Info\","
        + $"\"body\":{{\"stringValue\":\"transfer finished\"}},\"traceId\":\"{TraceId}\",\"spanId\":\"{SpanId}\"}}]}}]}}]}}");

    private static readonly byte[] TraceProtobuf = BuildTraceProtobuf();

    private readonly List<IDisposable> disposables = [];

    public TestContext TestContext { get; set; } = null!;

    private static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    [TestCleanup]
    public void DisposeFiles()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }

    [TestMethod]
    public async Task JsonTraceExport_ExitsZeroWith200AndAnEmptyJsonObjectAndTheStoreKeepsTheSpan()
    {
        await using var server = await StartAsync();

        var posted = await PostWithCurlAsync(server, "v1/traces", TraceJson, "--json");

        AssertAccepted(posted, "application/json", "{}"u8.ToArray());
        AssertCurlSentTheRecordedRequest(server, "otlp-json-trace-post");
        var span = await ReadSingleRecordAsync(server, "read_spans", "spans");
        AssertTheSpanThatWasSent(span, "json");
    }

    [TestMethod]
    public async Task ProtobufTraceExport_ExitsZeroWith200AndZeroBytesAndTheStoreKeepsTheSameSpan()
    {
        await using var server = await StartAsync();

        var posted = await PostWithCurlAsync(server, "v1/traces", TraceProtobuf, "-H", "Content-Type: application/x-protobuf", "--data-binary");

        AssertAccepted(posted, "application/x-protobuf", []);
        AssertCurlSentTheRecordedRequest(server, "otlp-protobuf-trace-post");
        var span = await ReadSingleRecordAsync(server, "read_spans", "spans");
        AssertTheSpanThatWasSent(span, "protobuf");
    }

    [TestMethod]
    public async Task JsonMetricsExport_ExitsZeroWith200AndAnEmptyJsonObjectAndTheStoreKeepsTheSum()
    {
        await using var server = await StartAsync();

        var posted = await PostWithCurlAsync(server, "v1/metrics", MetricsJson, "--json");

        AssertAccepted(posted, "application/json", "{}"u8.ToArray());
        AssertCurlSentTheRecordedRequest(server, "otlp-json-metrics-post", "/v1/metrics");
        var metric = await ReadSingleRecordAsync(server, "read_metrics", "metrics");
        Assert.AreEqual("curl.transfers", metric.GetProperty("name").GetString());
        Assert.AreEqual("sum", metric.GetProperty("type").GetString());
        Assert.AreEqual("1", metric.GetProperty("unit").GetString());
        Assert.IsTrue(metric.GetProperty("is_monotonic").GetBoolean());
        Assert.AreEqual("json", metric.GetProperty("encoding").GetString());
        Assert.AreEqual("/v1/metrics", metric.GetProperty("path").GetString());
        StringAssert.Contains(metric.GetProperty("data_points").GetString(), "\"value\":\"3\"");
        StringAssert.Contains(metric.GetProperty("resource_attributes").GetString(), "surl-curl-test");
    }

    [TestMethod]
    public async Task JsonLogsExport_ExitsZeroWith200AndAnEmptyJsonObjectAndTheStoreKeepsTheRecord()
    {
        await using var server = await StartAsync();

        var posted = await PostWithCurlAsync(server, "v1/logs", LogsJson, "--json");

        AssertAccepted(posted, "application/json", "{}"u8.ToArray());
        AssertCurlSentTheRecordedRequest(server, "otlp-json-logs-post", "/v1/logs");
        var log = await ReadSingleRecordAsync(server, "read_logs", "logs");
        Assert.AreEqual("transfer finished", log.GetProperty("body").GetString());
        Assert.AreEqual(9, log.GetProperty("severity_number").GetInt32());
        Assert.AreEqual("Info", log.GetProperty("severity_text").GetString());
        Assert.AreEqual(TraceId, log.GetProperty("trace_id").GetString());
        Assert.AreEqual(SpanId, log.GetProperty("span_id").GetString());
        Assert.AreEqual("/v1/logs", log.GetProperty("path").GetString());
    }

    [TestMethod]
    public async Task GzipJsonTraceExport_ExitsZeroWith200AndTheStoreKeepsTheSpan()
    {
        await using var server = await StartAsync();
        var gzipped = ReadFixtureBody("otlp-gzip-post");

        var posted = await PostWithCurlAsync(
            server, "v1/traces", gzipped, "-H", "Content-Type: application/json", "-H", "Content-Encoding: gzip", "--data-binary");

        AssertAccepted(posted, "application/json", "{}"u8.ToArray());
        AssertCurlSentTheRecordedRequest(server, "otlp-gzip-post");
        AssertTheSpanThatWasSent(await ReadSingleRecordAsync(server, "read_spans", "spans"), "json");
    }

    [TestMethod]
    public async Task TextPlainExport_ExitsZeroWith415AndTheShortTextBodyAndTheStoreKeepsNothing()
    {
        await using var server = await StartAsync();
        var body = "not telemetry"u8.ToArray();

        var posted = await PostWithCurlAsync(server, "v1/traces", body, "-H", "Content-Type: text/plain", "--data-binary");

        Assert.AreEqual(0, posted.ExitCode, posted.StandardError);
        Assert.AreEqual("415", posted.Status);
        Assert.AreEqual("415 Unsupported Media Type\n", Encoding.ASCII.GetString(posted.Body));
        AssertCurlSentTheRecordedRequest(server, "otlp-text-plain-post");
        await AssertTheStoreKeptNothingAsync(server);
    }

    [TestMethod]
    public async Task TextPlainExport_WithFail_ExitsTwentyTwo()
    {
        await using var server = await StartAsync();
        var file = await WriteBodyAsync("not telemetry"u8.ToArray());

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "-f", "--http1.1", "-o", NullDevice,
            "-H", "Content-Type: text/plain", "--data-binary", "@" + file, Url(server, "v1/traces"));

        Assert.AreEqual(22, result.ExitCode, result.StandardError);
        StringAssert.Contains(result.StandardError, "415");
        await AssertTheStoreKeptNothingAsync(server);
    }

    [TestMethod]
    public async Task TruncatedProtobufExport_ExitsZeroWith400AndAProtobufStatusBodyAndTheStoreKeepsNothing()
    {
        await using var server = await StartAsync();
        var truncated = TraceProtobuf[..^6];

        var posted = await PostWithCurlAsync(server, "v1/traces", truncated, "-H", "Content-Type: application/x-protobuf", "--data-binary");

        Assert.AreEqual(0, posted.ExitCode, posted.StandardError);
        Assert.AreEqual("400", posted.Status);
        Assert.AreEqual("application/x-protobuf", posted.ContentType);
        AssertIsAGoogleRpcStatusOfCodeThree(posted.Body);
        AssertCurlSentTheRecordedRequest(server, "otlp-protobuf-truncated-post");
        await AssertTheStoreKeptNothingAsync(server);
    }

    [TestMethod]
    [DataRow("otlp-json-trace-post", "v1/traces")]
    [DataRow("otlp-json-metrics-post", "v1/metrics")]
    [DataRow("otlp-json-logs-post", "v1/logs")]
    public async Task RecordedJsonPost_IsAnsweredWith200AndAnEmptyJsonObject(string fixture, string path)
    {
        await using var server = await StartAsync();

        var answer = await ReplayAsync(server, ReadFixtureRequest(fixture, server));

        Assert.AreEqual(200, answer.Status, answer.Text);
        StringAssert.Contains(answer.Text, "Content-Type: application/json");
        CollectionAssert.AreEqual("{}"u8.ToArray(), answer.Body);
        Assert.AreEqual("/" + path, await ReadSingleExportPathAsync(server));
    }

    [TestMethod]
    [DataRow("otlp-json-trace-post", "resourceSpans")]
    [DataRow("otlp-json-metrics-post", "resourceMetrics")]
    [DataRow("otlp-json-logs-post", "resourceLogs")]
    public void RecordedJsonBody_DecodesAsAnOtlpExportRequest(string fixture, string resourceList)
    {
        using var document = JsonDocument.Parse(ReadFixtureBody(fixture));

        Assert.AreEqual(1, document.RootElement.GetProperty(resourceList).GetArrayLength());
        Assert.AreEqual(JsonValueKind.Object, document.RootElement.GetProperty(resourceList)[0].GetProperty("resource").ValueKind);
    }

    [TestMethod]
    public void RecordedGzipBody_InflatesToTheTraceJson()
    {
        CollectionAssert.AreEqual(TraceJson, Gunzip(ReadFixtureBody("otlp-gzip-post")));
    }

    [TestMethod]
    public async Task RecordedProtobufPost_IsAnsweredWith200AndZeroBytes()
    {
        await using var server = await StartAsync();

        var answer = await ReplayAsync(server, ReadFixtureRequest("otlp-protobuf-trace-post", server));

        Assert.AreEqual(200, answer.Status, answer.Text);
        StringAssert.Contains(answer.Text, "Content-Type: application/x-protobuf");
        Assert.IsEmpty(answer.Body);
        AssertTheSpanThatWasSent(await ReadSingleRecordAsync(server, "read_spans", "spans"), "protobuf");
    }

    [TestMethod]
    public async Task RecordedGzipPost_IsAnsweredWith200()
    {
        await using var server = await StartAsync();

        var answer = await ReplayAsync(server, ReadFixtureRequest("otlp-gzip-post", server));

        Assert.AreEqual(200, answer.Status, answer.Text);
        CollectionAssert.AreEqual("{}"u8.ToArray(), answer.Body);
        AssertTheSpanThatWasSent(await ReadSingleRecordAsync(server, "read_spans", "spans"), "json");
    }

    [TestMethod]
    public async Task RecordedTextPlainPost_IsAnsweredWith415()
    {
        await using var server = await StartAsync();

        var answer = await ReplayAsync(server, ReadFixtureRequest("otlp-text-plain-post", server));

        Assert.AreEqual(415, answer.Status, answer.Text);
        Assert.AreEqual("415 Unsupported Media Type\n", Encoding.ASCII.GetString(answer.Body));
        await AssertTheStoreKeptNothingAsync(server);
    }

    [TestMethod]
    public async Task RecordedTruncatedProtobufPost_IsAnsweredWith400AndAProtobufStatus()
    {
        await using var server = await StartAsync();

        var answer = await ReplayAsync(server, ReadFixtureRequest("otlp-protobuf-truncated-post", server));

        Assert.AreEqual(400, answer.Status, answer.Text);
        StringAssert.Contains(answer.Text, "Content-Type: application/x-protobuf");
        AssertIsAGoogleRpcStatusOfCodeThree(answer.Body);
        await AssertTheStoreKeptNothingAsync(server);
    }

    // The span both encodings carry, read back by its trace id from the store (ADR-0212 decisions 5 and 6).
    private static void AssertTheSpanThatWasSent(JsonElement span, string encoding)
    {
        Assert.AreEqual(TraceId, span.GetProperty("trace_id").GetString());
        Assert.AreEqual(SpanId, span.GetProperty("span_id").GetString());
        Assert.AreEqual("GET /hello", span.GetProperty("name").GetString());
        Assert.AreEqual("client", span.GetProperty("kind").GetString());
        Assert.AreEqual("ok", span.GetProperty("status_code").GetString());
        Assert.AreEqual("1544712660000000000", span.GetProperty("start_time_unix_nano").GetString());
        Assert.AreEqual("1544712661000000000", span.GetProperty("end_time_unix_nano").GetString());
        Assert.AreEqual("curl-exporter", span.GetProperty("scope_name").GetString());
        Assert.AreEqual("1.0", span.GetProperty("scope_version").GetString());
        Assert.AreEqual(encoding, span.GetProperty("encoding").GetString());
        Assert.AreEqual("/v1/traces", span.GetProperty("path").GetString());
        StringAssert.Contains(span.GetProperty("attributes").GetString(), "http.method");
        StringAssert.Contains(span.GetProperty("resource_attributes").GetString(), "surl-curl-test");
    }

    private static void AssertAccepted(Posted posted, string mediaType, byte[] expectedBody)
    {
        Assert.AreEqual(0, posted.ExitCode, posted.StandardError);
        Assert.AreEqual("200", posted.Status);
        Assert.AreEqual(mediaType, posted.ContentType);
        CollectionAssert.AreEqual(expectedBody, posted.Body);
    }

    // google.rpc.Status: code = 1 (int32), message = 2 (string); the receiver answers code 3 (INVALID_ARGUMENT) with a fixed reason.
    private static void AssertIsAGoogleRpcStatusOfCodeThree(byte[] body)
    {
        Assert.IsGreaterThan(4, body.Length);
        Assert.AreEqual((byte)0x08, body[0], "field 1, varint");
        Assert.AreEqual((byte)0x03, body[1], "code 3");
        Assert.AreEqual((byte)0x12, body[2], "field 2, length-delimited");
        Assert.AreEqual(body.Length - 4, body[3], "message length");
        Assert.IsGreaterThan(0, Encoding.UTF8.GetString(body[4..]).Length);
    }

    private static byte[] Gunzip(byte[] bytes)
    {
        using var inflated = new MemoryStream();
        using (var gzip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress))
        {
            gzip.CopyTo(inflated);
        }

        return inflated.ToArray();
    }

    // What curl sent must be the recorded request whole, with only the recorder's port replaced.
    private static void AssertCurlSentTheRecordedRequest(SurlServer server, string fixture, string? path = null)
    {
        var expected = Encoding.Latin1.GetString(ReadFixtureRequest(fixture, server));
        var received = server.Exchanges.Select(exchange => Encoding.Latin1.GetString(exchange.Received)).ToList();
        CollectionAssert.Contains(received, expected, $"curl's request for {fixture} differs from the recorded one.");
        Assert.IsTrue(path is null || expected.StartsWith("POST " + path + " ", StringComparison.Ordinal), expected);
    }

    // The recorded request whole, body included; only the recorder's port is replaced by the server's own.
    private static byte[] ReadFixtureRequest(string fixture, SurlServer server)
    {
        var recorded = Encoding.Latin1.GetString(ReadFixtureBytes(fixture));
        var replayed = Regex.Replace(recorded, @"Host: 127\.0\.0\.1:\d+", $"Host: 127.0.0.1:{server.BoundUrl.Port}", RegexOptions.None, TimeSpan.FromSeconds(5));

        return Encoding.Latin1.GetBytes(replayed);
    }

    // The body curl was given, exactly as recorded.
    private static byte[] ReadFixtureBody(string fixture)
    {
        var recorded = ReadFixtureBytes(fixture);
        var bodyStart = Encoding.Latin1.GetString(recorded).IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;

        return recorded[bodyStart..];
    }

    private static byte[] ReadFixtureBytes(string fixture)
    {
        using var stream = typeof(UpstreamCurlExportsTelemetryToSurlTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);

        return memory.ToArray();
    }

    // The protobuf of ExportTraceServiceRequest the JSON trace carries, hand-encoded from trace.proto, common.proto and resource.proto.
    private static byte[] BuildTraceProtobuf()
    {
        var resource = Field(1, [.. Text(1, "service.name"), .. Field(2, Text(1, "surl-curl-test"))]);
        var scope = (byte[])[.. Text(1, "curl-exporter"), .. Text(2, "1.0")];
        var attribute = Field(9, [.. Text(1, "http.method"), .. Field(2, Text(1, "GET"))]);
        byte[] span =
        [
            .. Field(1, Convert.FromHexString(TraceId)),
            .. Field(2, Convert.FromHexString(SpanId)),
            .. Text(5, "GET /hello"),
            .. Varint(6, 3),
            .. Fixed64(7, 1544712660000000000UL),
            .. Fixed64(8, 1544712661000000000UL),
            .. attribute,
            .. Field(15, Varint(3, 1)),
        ];
        var scopeSpans = (byte[])[.. Field(1, scope), .. Field(2, span)];
        var resourceSpans = (byte[])[.. Field(1, resource), .. Field(2, scopeSpans)];

        return Field(1, resourceSpans);
    }

    private static byte[] Field(int number, byte[] payload) => [.. VarintBytes((ulong)((number << 3) | 2)), .. VarintBytes((ulong)payload.Length), .. payload];

    private static byte[] Text(int number, string value) => Field(number, Encoding.UTF8.GetBytes(value));

    private static byte[] Varint(int number, ulong value) => [.. VarintBytes((ulong)(number << 3)), .. VarintBytes(value)];

    private static byte[] Fixed64(int number, ulong value) => [.. VarintBytes((ulong)((number << 3) | 1)), .. BitConverter.GetBytes(value)];

    private static byte[] VarintBytes(ulong value)
    {
        List<byte> bytes = [];
        while (value >= 0x80)
        {
            bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);

        return [.. bytes];
    }

    private static string Url(SurlServer server, string path) => $"http://127.0.0.1:{server.BoundUrl.Port}/{path}";

    private async Task<Posted> PostWithCurlAsync(SurlServer server, string path, byte[] body, params string[] bodyOption)
    {
        var folder = NewFolder();
        var bodyFile = Path.Combine(folder, "export.bin");
        await File.WriteAllBytesAsync(bodyFile, body, TestContext.CancellationToken);
        var responseFile = Path.Combine(folder, "response.bin");
        string[] arguments =
        [
            "-sS", "--http1.1", "-w", "%{http_code} %{content_type}", "-o", responseFile,
            .. bodyOption[..^1], bodyOption[^1], "@" + bodyFile, Url(server, path),
        ];

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, arguments);

        var written = Encoding.ASCII.GetString(result.StandardOutput).Split(' ', 2);
        var response = File.Exists(responseFile) ? await File.ReadAllBytesAsync(responseFile, TestContext.CancellationToken) : [];

        return new Posted(result.ExitCode ?? -1, result.StandardError, written[0], written.Length > 1 ? written[1] : "", response);
    }

    private async Task<string> WriteBodyAsync(byte[] body)
    {
        var file = Path.Combine(NewFolder(), "export.bin");
        await File.WriteAllBytesAsync(file, body, TestContext.CancellationToken);

        return file;
    }

    private async Task<JsonElement> ReadSingleRecordAsync(SurlServer server, string operation, string list)
    {
        var result = await server.RunStoreOperationAsync(new StoreName("otlp"), operation, null, TestContext.CancellationToken);
        var records = result.Json.GetProperty(list).EnumerateArray().ToList();
        Assert.HasCount(1, records, result.Json.ToString());

        return records[0];
    }

    private async Task<string> ReadSingleExportPathAsync(SurlServer server)
    {
        var result = await server.RunStoreOperationAsync(new StoreName("otlp"), "list_exports", null, TestContext.CancellationToken);
        var exports = result.Json.GetProperty("exports").EnumerateArray().ToList();
        Assert.HasCount(1, exports, result.Json.ToString());

        return exports[0].GetProperty("path").GetString()!;
    }

    private async Task AssertTheStoreKeptNothingAsync(SurlServer server)
    {
        var result = await server.RunStoreOperationAsync(new StoreName("otlp"), "list_exports", null, TestContext.CancellationToken);
        Assert.AreEqual(0, result.Json.GetProperty("exports").GetArrayLength(), result.Json.ToString());
    }

    private async Task<Answer> ReplayAsync(SurlServer server, byte[] request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", server.BoundUrl.Port, TestContext.CancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(request, TestContext.CancellationToken);
        await stream.FlushAsync(TestContext.CancellationToken);
        var received = new List<byte>();
        var buffer = new byte[4096];
        var expectedLength = int.MaxValue;
        while (received.Count < expectedLength)
        {
            var count = await stream.ReadAsync(buffer, TestContext.CancellationToken);
            if (count == 0)
            {
                break;
            }

            received.AddRange(buffer.AsSpan(0, count));
            expectedLength = ExpectedAnswerLength(Encoding.Latin1.GetString([.. received]));
        }

        return Answer.From([.. received]);
    }

    private static int ExpectedAnswerLength(string answerSoFar)
    {
        var separator = answerSoFar.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (separator < 0)
        {
            return int.MaxValue;
        }

        var lengthField = answerSoFar[..separator].Split("\r\n")
            .FirstOrDefault(line => line.StartsWith("Content-Length: ", StringComparison.OrdinalIgnoreCase));

        return lengthField is null ? separator + 4 : separator + 4 + int.Parse(lengthField["Content-Length: ".Length..]);
    }

    private string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "surl-otlp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        disposables.Add(new FolderRemover(folder));

        return folder;
    }

    // One instance with the receiver on its default paths; the exchanges are kept so curl's own bytes can be compared.
    private async Task<SurlServer> StartAsync()
    {
        var options = new SurlServerOptions { RecordExchanges = true, AllowAnonymous = true };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.AdditionalArguments.Add("--otlp-receiver");

        return await SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private sealed record Posted(int ExitCode, string StandardError, string Status, string ContentType, byte[] Body);

    private sealed record Answer(string[] Head, byte[] Body)
    {
        public string Text => string.Join("\r\n", Head);

        public int Status => int.Parse(Head[0].Split(' ')[1]);

        public static Answer From(byte[] output)
        {
            var text = Encoding.Latin1.GetString(output);
            var separator = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            Assert.IsGreaterThan(0, separator, text);

            return new Answer(text[..separator].Split("\r\n"), output[(separator + 4)..]);
        }
    }

    private sealed class FolderRemover(string folder) : IDisposable
    {
        public void Dispose() => Directory.Delete(folder, recursive: true);
    }
}
