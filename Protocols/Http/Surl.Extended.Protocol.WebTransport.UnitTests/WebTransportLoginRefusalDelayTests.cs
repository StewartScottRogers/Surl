using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.WebTransport;

/// <summary>
/// A failed login's refusal delay is not cut short by the client closing the HTTP/3 connection
/// (RFC 9114 section 5.3), or passwords could be guessed faster (BL-3127). The exchange's cancellation does cut it (BL-3173).
/// </summary>
[TestClass]
public sealed class WebTransportLoginRefusalDelayTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    // How long a delay the close wrongly cancelled has to show it.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task ServeSessionAsync_ClientClosesTheConnectionWhileALoginIsBeingRefused_TheDelayStillRunsAndNothingIsAnswered()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));
        var delayed = new DelayedRefusal(clock);
        await UnitTestWebTransport.StartAsync(client, Token, authenticationPolicy: delayed);
        client.Send(0, UnitTestWebTransport.Connect(client, "/echo", ("authorization", "Basic dXNlcjp3cm9uZw==")));
        var judging = await delayed.Judging.Task.WaitAsync(Deadline, Token);

        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicConnectionCloseFrame(true, 0x100, 0, ReadOnlyMemory<byte>.Empty)));
        await client.UntilAsync(() => client.ApplicationConnection!.Ended.IsCancellationRequested, Token);
        await Task.WhenAny(judging, Task.Delay(Settle, Token));

        Assert.IsFalse(judging.IsCompleted, "Closing the connection ended the refusal delay.");
        clock.Advance(DelayedRefusal.Delay);
        await judging.WaitAsync(Deadline, Token);
        Assert.IsEmpty(client.StreamSent(0).Data, "The closed connection's CONNECT was answered.");
    }

    // The exchange token is what the serving engine cancels once its own shutdown grace has passed (ADR-0059), so
    // the login had that grace already; the drain that follows serves what is open and judges no login on.
    [TestMethod]
    public async Task ServeSessionAsync_ExchangeCancelledWhileALoginIsPending_TheConnectIsResetAsRejectedAndNoFailureIsNoted()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        using var exchange = new CancellationTokenSource();
        var delayed = new DelayedRefusal(new ManualTimeProvider(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero)));
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, authenticationPolicy: delayed, exchangeToken: exchange.Token);
        client.Send(0, UnitTestWebTransport.Connect(client, "/echo", ("authorization", "Basic dXNlcjp3cm9uZw==")));
        var judging = await delayed.Judging.Task.WaitAsync(Deadline, Token);

        await exchange.CancelAsync();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => judging.WaitAsync(Deadline, Token));
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);
        Assert.AreEqual((ulong)Http3ErrorCode.RequestRejected, client.ResetCode(0));
        Assert.IsFalse(log.Notes.Any(note => note.Contains("the protocol server threw", StringComparison.Ordinal)), "The cut CONNECT was noted as a failure.");
        Assert.IsTrue(log.Notes.Any(note => note.Contains("the exchange was cancelled before its login was judged", StringComparison.Ordinal)));
        Assert.IsEmpty(client.StreamSent(0).Data, "The cut CONNECT was answered.");
    }

    // Refuses after a delay on the test's clock, as the composed session delays a failed login.
    private sealed class DelayedRefusal(TimeProvider clock) : IAuthenticationPolicy, IHttpAuthenticationSession
    {
        public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);

        public TaskCompletionSource<Task> Judging { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) =>
            throw new NotSupportedException("WebTransport judges HTTP requests only.");

        public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => this;

        public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
        {
            var delay = Task.Delay(Delay, clock, cancellationToken);
            Judging.SetResult(delay);
            await delay;

            return new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Forbidden, [], null);
        }
    }
}
