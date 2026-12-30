using System.Net;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Grpc.GrpcHttp2TestFrames;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// A failed login's refusal delay is not cut short by the client resetting the call's stream with
/// <c>RST_STREAM</c> (RFC 9113 section 6.4), or passwords could be guessed faster (BL-3124).
/// </summary>
[TestClass]
public sealed class GrpcLoginRefusalDelayTests
{
    private const string EchoPath = "/surl.test.Echo/Echo";
    private const byte PingType = 0x6;
    private const byte Ack = 0x1;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(HttpAuthenticationOutcome.Challenge, DisplayName = "Challenged")]
    [DataRow(HttpAuthenticationOutcome.Forbidden, DisplayName = "Forbidden")]
    public async Task ServeStreamAsync_ClientResetsACallWhoseLoginIsBeingRefused_TheDelayStillRunsAndNothingIsAnswered(HttpAuthenticationOutcome outcome)
    {
        var clock = new ManuallyAdvancedTimeProvider();
        var log = new RecordingExchangeLog();
        var context = new ExchangeContext(
            1,
            new ListenUrl("grpc", "127.0.0.1", 80).WithBoundPort(80),
            new IPEndPoint(IPAddress.Loopback, 80),
            new IPEndPoint(IPAddress.Loopback, 50000),
            log,
            clock,
            TestContext.CancellationToken);
        var session = new DelayedRefusalSession(outcome, clock);
        var handler = new GrpcStreamHandler([EchoService.Service], session, context);
        var client = new GrpcHttp2TestFrames();
        var connection = new LaterBytesConnection();
        var serving = new Http2ConnectionServer(handler, context, connection).ServeAsync();
        connection.Send([.. Start, .. client.Call(1, EchoPath, endStream: false, ("authorization", "Basic YWxpY2U6d3Jvbmc="))]);
        var refusal = await session.Refusing.Task.WaitAsync(Deadline, TestContext.CancellationToken);

        // The ping's acknowledgement shows the server has read the reset sent ahead of it.
        connection.Send([.. Cancel(1), .. Frame(PingType, 0, 0, new byte[8])]);
        await WaitForPingAcknowledgementAsync(connection);

        Assert.IsFalse(refusal.IsCompleted, "The reset ended the refusal delay.");
        clock.Advance(DelayedRefusalSession.Delay);
        await refusal.WaitAsync(Deadline, TestContext.CancellationToken);
        connection.HalfClose();
        await serving.WaitAsync(Deadline, TestContext.CancellationToken);
        Assert.IsEmpty(Response(connection.WrittenBytes, 1).Fields);
        Assert.Contains($"gRPC call {EchoPath} CANCELLED by the client.", log.Notes);
    }

    private async Task WaitForPingAcknowledgementAsync(LaterBytesConnection connection)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(Deadline);
        while (!HasPingAcknowledgement(connection.WrittenBytes))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
        }
    }

    private static bool HasPingAcknowledgement(byte[] written)
    {
        for (var offset = 0; offset + 9 <= written.Length;)
        {
            if (written[offset + 3] == PingType && (written[offset + 4] & Ack) != 0)
            {
                return true;
            }

            offset += 9 + ((written[offset] << 16) | (written[offset + 1] << 8) | written[offset + 2]);
        }

        return false;
    }

    // Refuses after a delay on the test's clock, as the composed session delays a failed login.
    private sealed class DelayedRefusalSession(HttpAuthenticationOutcome outcome, TimeProvider clock) : IHttpAuthenticationSession
    {
        public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);

        public TaskCompletionSource<Task> Refusing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
        {
            var delay = Task.Delay(Delay, clock, cancellationToken);
            Refusing.SetResult(delay);
            await delay;

            return new HttpAuthenticationVerdict(outcome, [], null);
        }
    }
}
