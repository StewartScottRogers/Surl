using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// A failed login's refusal delay is not cut short by the client resetting the request's stream
/// with <c>RST_STREAM</c> (RFC 9113 section 6.4), or passwords could be guessed faster (BL-3125).
/// </summary>
[TestClass]
public sealed class Http2LoginRefusalDelayTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(HttpAuthenticationOutcome.Challenge, DisplayName = "Challenged")]
    [DataRow(HttpAuthenticationOutcome.Forbidden, DisplayName = "Forbidden")]
    [DataRow(HttpAuthenticationOutcome.Proceed, DisplayName = "Proceeds")]
    public async Task ServeStreamAsync_ClientResetsAStreamWhoseLoginIsBeingJudged_TheDelayStillRunsAndNothingIsAnswered(HttpAuthenticationOutcome outcome)
    {
        var clock = new ManualTimeProvider(HttpServerHarness.Now);
        var delay = new DelayedVerdict(outcome, clock);

        await ResetWhileJudgingAsync(clock, delay, delay, "GET");
    }

    [TestMethod]
    [DataRow("GET", HttpAuthenticationOutcome.Challenge, DisplayName = "GET challenged")]
    [DataRow("GET", HttpAuthenticationOutcome.Proceed, DisplayName = "GET proceeds")]
    [DataRow("PUT", HttpAuthenticationOutcome.Challenge, DisplayName = "PUT challenged")]
    [DataRow("PUT", HttpAuthenticationOutcome.Proceed, DisplayName = "PUT proceeds")]
    public async Task ServeStreamAsync_ClientResetsAStreamWhoseBodyBoundLoginIsBeingJudged_TheDelayStillRunsAndNothingIsAnswered(string method, HttpAuthenticationOutcome outcome)
    {
        var clock = new ManualTimeProvider(HttpServerHarness.Now);
        var delay = new DelayedVerdict(outcome, clock);

        await ResetWhileJudgingAsync(clock, new FixedSession(new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null, BodyCheck: delay)), delay, method);
    }

    private async Task ResetWhileJudgingAsync(ManualTimeProvider clock, IHttpAuthenticationSession session, DelayedVerdict delayed, string method)
    {
        var context = HttpServerHarness.Context(new RecordingExchangeLog(), clock, TestContext.CancellationToken);
        var fileSystem = new InMemoryContentFileSystem(clock);
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions { AllowUploads = true });
        var writer = new Http2StreamAnswerWriter(new HttpRequestAnswerer(context, store, session), context);
        var client = new Http2TestClient();
        var connection = new LaterBytesConnection();
        var serving = new Http2ConnectionServer(writer, context, connection).ServeAsync();
        connection.Send([.. Http2TestClient.Settings(), .. client.Headers(1, Http2TestClient.RequestFields(method, "/upload.txt", ("authorization", "Basic YWxpY2U6d3Jvbmc=")), endStream: true)]);
        var judging = await delayed.Judging.Task.WaitAsync(Deadline, TestContext.CancellationToken);

        // The ping's acknowledgement shows the server has read the reset sent ahead of it.
        connection.Send([.. Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)), .. Http2TestClient.Frame(new Http2PingFrame(Ack: false, 1))]);
        await Http2TestClient.WaitUntilAsync(() => Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2PingFrame>().Any(ping => ping.Ack));

        Assert.IsFalse(judging.IsCompleted, "The reset ended the refusal delay.");
        clock.Advance(DelayedVerdict.Delay);
        await judging.WaitAsync(Deadline, TestContext.CancellationToken);
        connection.HalfClose();
        await serving.WaitAsync(Deadline, TestContext.CancellationToken);
        Assert.IsFalse(Http2TestClient.Responses(connection.WrittenBytes).ContainsKey(1), "The reset stream was answered.");
    }

    // Judges after a delay on the test's clock, as the composed session delays a failed login: the
    // request's head as a session, or its body as that session's body check.
    private sealed class DelayedVerdict(HttpAuthenticationOutcome outcome, TimeProvider clock) : IHttpAuthenticationSession, IHttpRequestBodyCheck
    {
        public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);

        public TaskCompletionSource<Task> Judging { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken) =>
            DelayedAsync(cancellationToken);

        public ValueTask<HttpAuthenticationVerdict> JudgeBodyAsync(ReadOnlyMemory<byte> bodySha256, CancellationToken cancellationToken) =>
            DelayedAsync(cancellationToken);

        private async ValueTask<HttpAuthenticationVerdict> DelayedAsync(CancellationToken cancellationToken)
        {
            var delay = Task.Delay(Delay, clock, cancellationToken);
            Judging.SetResult(delay);
            await delay;

            return new HttpAuthenticationVerdict(outcome, [], null);
        }
    }

    private sealed class FixedSession(HttpAuthenticationVerdict verdict) : IHttpAuthenticationSession
    {
        public ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(verdict);
    }
}
