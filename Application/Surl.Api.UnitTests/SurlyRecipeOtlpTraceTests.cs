using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// Recipe (BL-2900): the Surly book's otel-trace-transfers-with-opentelemetry-in-csharp recipe exports one span as OTLP/HTTP
/// JSON to <c>POST /v1/traces</c> and checks what the collector kept. Through <see cref="SurlServerOptions.OtlpReceiver"/>
/// alone (ADR-0212), with no <c>HttpListener</c>, the export is answered <c>200</c> with the JSON success body <c>{}</c>
/// (OTLP/HTTP specification, "Full Success") and the span's IDs, name, kind and attributes are read back from the otlp store.
/// </summary>
public sealed partial class SurlServerTests
{
    private const string RecipeTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    private const string RecipeSpanId = "b7ad6b7169203331";

    private const string RecipeParentSpanId = "00f067aa0ba902b7";

    private const string RecipeExportJson =
        "{\"resourceSpans\":[{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"curl\"}}]},"
        + "\"scopeSpans\":[{\"scope\":{\"name\":\"curl\"},\"spans\":[{\"traceId\":\"" + RecipeTraceId + "\",\"spanId\":\"" + RecipeSpanId + "\","
        + "\"parentSpanId\":\"" + RecipeParentSpanId + "\",\"name\":\"GET\",\"kind\":3,"
        + "\"startTimeUnixNano\":\"1700000000000000000\",\"endTimeUnixNano\":\"1700000000050000000\","
        + "\"attributes\":[{\"key\":\"http.request.method\",\"value\":{\"stringValue\":\"GET\"}},"
        + "{\"key\":\"http.response.status_code\",\"value\":{\"intValue\":\"200\"}}],\"status\":{\"code\":0}}]}]}]}";

    [TestMethod]
    public async Task StartAsync_OtlpReceiverOnly_AnswersTheRecipesTraceExportWith200AndEmptyJsonAndKeepsItsSpan()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        options.RecordExchanges = true;
        options.OtlpReceiver = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var post = "POST /v1/traces HTTP/1.1\r\nHost: x\r\nContent-Type: application/json\r\n"
            + $"Content-Length: {Encoding.UTF8.GetByteCount(RecipeExportJson)}\r\nConnection: close\r\n\r\n{RecipeExportJson}";

        var reply = await ServeAsync(seams, "http", post);
        var changed = (StoreChangedEvent)await server.WaitForEventAsync(
            new SurlEventQuery { StoreName = new StoreName("otlp") }, ExchangeTimeLimit, TestContext.CancellationToken);
        var spans = await server.RunStoreOperationAsync(
            new StoreName("otlp"), "read_spans",
            new Dictionary<string, StoreArgumentValue> { ["trace_id"] = StoreArgumentValue.Text(RecipeTraceId) },
            TestContext.CancellationToken);

        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
        StringAssert.Contains(reply, "Content-Type: application/json");
        StringAssert.EndsWith(reply, "\r\n\r\n{}");
        Assert.AreEqual(StoreChange.Written, changed.Change);
        var span = Assert.ContainsSingle(spans.Json.GetProperty("spans").EnumerateArray());
        Assert.AreEqual(RecipeTraceId, span.GetProperty("trace_id").GetString());
        Assert.AreEqual(RecipeSpanId, span.GetProperty("span_id").GetString());
        Assert.AreEqual("GET", span.GetProperty("name").GetString());
    }
}
