using System.Text;
using Surl.Cli;
using Surl.Content;
using Surl.Core;
using Surl.Otlp;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--otlp-receiver</c> and <c>--otlp-path-prefix</c> as <c>surl</c> composes them (ADR-0212 decision 2, BL-2646): one receiver shared by
/// the HTTP servers and the <c>otlp</c> store, and nothing at all without the option. Over <see cref="FakeListenerFactory"/> with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string OtlpExportBody = "{\"resourceSpans\":[]}";

    private static string OtlpPost(string path) =>
        $"POST {path} HTTP/1.1\r\nHost: x\r\nContent-Type: application/json\r\nContent-Length: {OtlpExportBody.Length}\r\nConnection: close\r\n\r\n{OtlpExportBody}";

    private async Task<(string Reply, bool HoldsOtlpStore)> OtlpExchangeAsync(string request, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]), seams.Seams, TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        var holdsStore = serving.Stores.DescribeStores().Any(description => description.Store.Text == "otlp");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return (Encoding.ASCII.GetString(connection.WrittenBytes), holdsStore);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithTheReceiver_AnswersAnExportAndHoldsTheOtlpStore()
    {
        var (reply, holdsStore) = await OtlpExchangeAsync(OtlpPost("/v1/traces"), "--otlp-receiver");

        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
        Assert.IsTrue(holdsStore);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithTheReceiverAndAPrefix_AnswersUnderThePrefixOnly()
    {
        var (underPrefix, _) = await OtlpExchangeAsync(OtlpPost("/otel/v1/traces"), "--otlp-receiver", "--otlp-path-prefix", "/otel/");
        var (withoutPrefix, _) = await OtlpExchangeAsync(OtlpPost("/v1/traces"), "--otlp-receiver", "--otlp-path-prefix", "/otel");

        StringAssert.StartsWith(underPrefix, "HTTP/1.1 200 ");
        StringAssert.StartsWith(withoutPrefix, "HTTP/1.1 405 ");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithoutTheReceiver_AnswersAsBeforeAndHoldsNoOtlpStore()
    {
        var (reply, holdsStore) = await OtlpExchangeAsync(OtlpPost("/v1/traces"));

        StringAssert.StartsWith(reply, "HTTP/1.1 405 ");
        Assert.IsFalse(holdsStore);
    }

    [TestMethod]
    public void OtlpComposition_Compose_MakesTheReceiverOverTheTelemetryOnlyWithTheOption()
    {
        var events = new SurlEventStream(TimeProvider.System);
        var off = OtlpComposition.Compose(new SurlCommandLine(), TimeProvider.System, events);
        var on = OtlpComposition.Compose(new SurlCommandLine { OtlpReceiver = true }, TimeProvider.System, events);

        Assert.IsNull(off.Telemetry);
        Assert.IsNull(off.Receiver);
        Assert.IsNotNull(on.Telemetry);
        Assert.IsNotNull(on.Receiver);
    }

    [TestMethod]
    public void ComposeHttp3ProtocolServer_WithTheReceiver_GivesTheHttp3ServerThatReceiver()
    {
        var services = SurlServerComposition.ComposeUnservedProtocolServices(
            SurlServerComposition.ComposeContentStore(new SurlCommandLine(), TimeProvider.System), TimeProvider.System);
        var receiver = new OtlpReceiver(new DiscardingOtlpSink());
        using var key = System.Security.Cryptography.ECDsa.Create();

        var server = SurlServerComposition.ComposeHttp3ProtocolServer(
            new SurlCommandLine(),
            services.GetStore<ContentStore>(),
            services.AuthenticationPolicyFor("https"),
            new QuicServerCertificate([new byte[] { 1 }], key),
            [],
            TimeProvider.System,
            null,
            null,
            null,
            null,
            otlpReceiver: receiver);

        Assert.AreSame(receiver, server.OtlpReceiver);
    }

    private sealed class DiscardingOtlpSink : IOtlpExportSink
    {
        public void AcceptSpans(OtlpExport export, IReadOnlyList<OtlpSpan> spans)
        {
        }

        public void AcceptMetrics(OtlpExport export, IReadOnlyList<OtlpMetric> metrics)
        {
        }

        public void AcceptLogs(OtlpExport export, IReadOnlyList<OtlpLogRecord> logs)
        {
        }
    }
}
