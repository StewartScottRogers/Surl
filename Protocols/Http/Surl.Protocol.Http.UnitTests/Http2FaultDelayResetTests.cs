using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// A fault rule's delay on an HTTP/2 stream ends when the client resets the stream with
/// <c>RST_STREAM</c> (RFC 9113 section 6.4), not when the connection ends (BL-3094).
/// </summary>
[TestClass]
public sealed class Http2FaultDelayResetTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("GET", false, DisplayName = "GET")]
    [DataRow("PUT", false, DisplayName = "PUT")]
    [DataRow("PUT", true, DisplayName = "PUT whose login is bound to the body")]
    [DataRow("GET", true, DisplayName = "GET whose login is bound to the body")]
    public async Task ServeStreamAsync_ClientResetsAStreamHeldByAFaultDelay_EndsTheHandlerWithTheStream(string method, bool isLoginBoundToBody)
    {
        var clock = new ManualTimeProvider(HttpServerHarness.Now);
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 500 });
        var context = HttpServerHarness.Context(new RecordingExchangeLog(), clock, TestContext.CancellationToken) with { Faults = plan };
        var fileSystem = new InMemoryContentFileSystem(clock);
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions { AllowUploads = true });
        var verdict = new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null, BodyCheck: isLoginBoundToBody ? new AcceptingBodyCheck() : null);
        var writer = new RecordingStreamHandler(new Http2StreamAnswerWriter(new HttpRequestAnswerer(context, store, new FixedSession(verdict)), context));
        var client = new Http2TestClient();
        var connection = new LaterBytesConnection();
        var serving = new Http2ConnectionServer(writer, context, connection).ServeAsync();
        connection.Send([.. Http2TestClient.Settings(), .. client.Headers(1, Http2TestClient.RequestFields(method, "/upload.txt"), endStream: true)]);
        await Http2TestClient.WaitUntilAsync(() => plan.Points.Count == 1);

        connection.Send(Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)));
        var handling = await writer.Handling.Task.WaitAsync(Deadline, TestContext.CancellationToken);

        // The clock never advances, so only the reset can end the delay.
        await Assert.ThrowsAsync<OperationCanceledException>(() => handling.WaitAsync(Deadline, TestContext.CancellationToken));
        connection.HalfClose();
        await serving.WaitAsync(Deadline, TestContext.CancellationToken);
        Assert.IsFalse(Http2TestClient.Responses(connection.WrittenBytes).ContainsKey(1), "The reset stream was answered.");
    }

    // Hands over the writer's task for the one stream served, so the test sees it end.
    private sealed class RecordingStreamHandler(IHttp2StreamHandler inner) : IHttp2StreamHandler
    {
        public TaskCompletionSource<Task> Handling { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken)
        {
            var handling = inner.ServeStreamAsync(stream, cancellationToken);
            Handling.SetResult(handling);

            return handling;
        }
    }

    private sealed class AcceptingBodyCheck : IHttpRequestBodyCheck
    {
        public ValueTask<HttpAuthenticationVerdict> JudgeBodyAsync(ReadOnlyMemory<byte> bodySha256, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null));
    }

    private sealed class FixedSession(HttpAuthenticationVerdict verdict) : IHttpAuthenticationSession
    {
        public ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(verdict);
    }
}
