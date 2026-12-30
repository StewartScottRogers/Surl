using Surl.Content;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Protocol.Http;

/// <summary>
/// A failed login's refusal delay is not cut short by the client closing the HTTP/3 connection
/// (RFC 9114 section 5.3), or passwords could be guessed faster (BL-3127).
/// </summary>
[TestClass]
public sealed class Http3LoginRefusalDelayTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    // How long a delay the close wrongly cancelled has to show it.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task ServeAsync_ClientClosesTheConnectionWhileALoginIsBeingRefused_TheDelayStillRunsAndNothingIsAnswered()
    {
        using var client = new Http3TestClient();
        var delayed = new DelayedRefusal(client.Time);
        var context = HttpServerHarness.Context(client.Log, client.Time, Token);
        var store = new ContentStore(HttpServerHarness.Root, HttpServerHarness.StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var writer = new Http3StreamAnswerWriter(new HttpRequestAnswerer(context, store, delayed), context);
        var serving = client.Serve(new Http3ConnectionServer(writer, new Http3ServerOptions(), context), client.Time, Token);
        await client.OpenAsync(Token);
        client.Send(0, client.Request("GET", "/file.txt", ("authorization", "Basic YWxpY2U6d3Jvbmc=")), fin: true);
        var judging = await delayed.Judging.Task.WaitAsync(Deadline, Token);

        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicConnectionCloseFrame(true, 0x100, 0, ReadOnlyMemory<byte>.Empty)));
        await client.UntilAsync(() => client.ApplicationConnection!.Ended.IsCancellationRequested, Token);
        await Task.WhenAny(judging, Task.Delay(Settle, Token));

        Assert.IsFalse(judging.IsCompleted, "Closing the connection ended the refusal delay.");
        client.Time.Advance(DelayedRefusal.Delay);
        await judging.WaitAsync(Deadline, Token);
        await client.FinishAsync(Token).WaitAsync(Deadline, Token);
        Assert.IsTrue(serving.IsCompletedSuccessfully);
        Assert.IsEmpty(client.StreamSent(0).Data, "The closed connection's stream was answered.");
    }

    // Refuses after a delay on the test's clock, as the composed session delays a failed login.
    private sealed class DelayedRefusal(TimeProvider clock) : IHttpAuthenticationSession
    {
        public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);

        public TaskCompletionSource<Task> Judging { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
        {
            var delay = Task.Delay(Delay, clock, cancellationToken);
            Judging.SetResult(delay);
            await delay;

            return new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Forbidden, [], null);
        }
    }
}
