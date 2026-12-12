using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2647: SurlServerOptions.OtlpReceiver turns on the OTLP/HTTP receiver (ADR-0212): a JSON trace export posted to /v1/traces is
// answered 200 and its span is read back from the otlp store.
public sealed partial class SurlServerTests
{
    private const string OtlpTraceId = "5b8efff798038103d269b633813fc60c";

    private const string OtlpExportJson =
        "{\"resourceSpans\":[{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"checkout\"}}]},"
        + "\"scopeSpans\":[{\"scope\":{\"name\":\"t\"},\"spans\":[{\"traceId\":\"" + OtlpTraceId + "\",\"spanId\":\"eee19b7ec3c1b174\","
        + "\"name\":\"GET /thing\",\"kind\":3,\"startTimeUnixNano\":\"1\",\"endTimeUnixNano\":\"2\"}]}]}]}";

    private static string OtlpPostText(string path) =>
        $"POST {path} HTTP/1.1\r\nHost: x\r\nContent-Type: application/json\r\nContent-Length: {OtlpExportJson.Length}\r\nConnection: close\r\n\r\n{OtlpExportJson}";

    [TestMethod]
    public async Task StartAsync_OtlpReceiverWithAPrefix_AnswersAnExportWith200AndTheSpanIsReadBackFromTheOtlpStore()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        options.RecordExchanges = true;
        options.OtlpReceiver = true;
        options.OtlpPathPrefix = "/otel/";
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = await ServeAsync(seams, "http", OtlpPostText("/otel/v1/traces"));
        var changed = (StoreChangedEvent)await server.WaitForEventAsync(
            new SurlEventQuery { StoreName = new StoreName("otlp") }, ExchangeTimeLimit, TestContext.CancellationToken);
        var spans = await server.RunStoreOperationAsync(
            new StoreName("otlp"), "read_spans",
            new Dictionary<string, StoreArgumentValue> { ["trace_id"] = StoreArgumentValue.Text(OtlpTraceId) },
            TestContext.CancellationToken);

        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
        Assert.AreEqual(StoreChange.Written, changed.Change);
        var span = Assert.ContainsSingle(spans.Json.GetProperty("spans").EnumerateArray());
        Assert.AreEqual(OtlpTraceId, span.GetProperty("trace_id").GetString());
        Assert.AreEqual("GET /thing", span.GetProperty("name").GetString());
    }

    [TestMethod]
    public async Task StartAsync_WithoutOtlpReceiver_AnswersAnExportNotAllowedAndHoldsNoOtlpStore()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = await ServeAsync(seams, "http", OtlpPostText("/v1/traces"));

        StringAssert.StartsWith(reply, "HTTP/1.1 405 ");
        Assert.IsFalse(server.DescribeStores().Any(description => description.Store.Text == "otlp"));
    }
}
