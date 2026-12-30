using System.Net;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.DnsQuery.DnsHttp2TestFrames;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// A failed DNS over HTTPS login's refusal delay is not cut short by the client resetting the
/// request's stream with <c>RST_STREAM</c> (RFC 9113 section 6.4), or passwords could be guessed
/// faster (BL-3126).
/// </summary>
[TestClass]
public sealed class DnsOverHttpsLoginRefusalDelayTests
{
    private const byte PingType = 0x6;
    private const byte Ack = 0x1;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(HttpAuthenticationOutcome.Challenge, DisplayName = "Challenged")]
    [DataRow(HttpAuthenticationOutcome.Forbidden, DisplayName = "Forbidden")]
    [DataRow(HttpAuthenticationOutcome.Proceed, DisplayName = "Proceeds")]
    public async Task ServeStreamAsync_ClientResetsAStreamWhoseLoginIsBeingJudged_TheDelayStillRunsAndNothingIsAnswered(HttpAuthenticationOutcome outcome)
    {
        var clock = new ManualTimeProvider();
        var context = new ExchangeContext(
            1,
            new ListenUrl("https", "127.0.0.1", 443).WithBoundPort(443),
            new IPEndPoint(IPAddress.Loopback, 443),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            clock,
            TestContext.CancellationToken);
        var session = new DelayedVerdictSession(outcome, clock);
        var handler = new DnsOverHttpsHandler(DnsTestZones.LoadExample(), context, authentication: session);
        var client = new DnsHttp2TestFrames();
        var connection = new DnsLaterBytesConnection();
        var serving = new Http2ConnectionServer(handler, context, connection).ServeAsync();
        connection.Send([.. Start, .. client.Request(1, "GET", $"{DnsOverHttpsHandler.Path}?dns={DnsOverHttpsHandlerTests.ExampleGetParameter}", endStream: true, ("authorization", "Basic YWxpY2U6d3Jvbmc="))]);
        var judging = await session.Judging.Task.WaitAsync(Deadline, TestContext.CancellationToken);

        // The ping's acknowledgement shows the server has read the reset sent ahead of it.
        connection.Send([.. Frame(RstStreamType, 0, 1, [0, 0, 0, 0x8]), .. Frame(PingType, 0, 0, new byte[8])]);
        await WaitForPingAcknowledgementAsync(connection);

        Assert.IsFalse(judging.IsCompleted, "The reset ended the refusal delay.");
        clock.Advance(DelayedVerdictSession.Delay);
        await judging.WaitAsync(Deadline, TestContext.CancellationToken);
        connection.HalfClose();
        await serving.WaitAsync(Deadline, TestContext.CancellationToken);
        Assert.IsEmpty(Response(connection.WrittenBytes, 1).Fields);
    }

    private async Task WaitForPingAcknowledgementAsync(DnsLaterBytesConnection connection)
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

    // Judges after a delay on the test's clock, as the composed session delays a failed login.
    private sealed class DelayedVerdictSession(HttpAuthenticationOutcome outcome, TimeProvider clock) : IHttpAuthenticationSession
    {
        public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);

        public TaskCompletionSource<Task> Judging { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
        {
            var delay = Task.Delay(Delay, clock, cancellationToken);
            Judging.SetResult(delay);
            await delay;

            return new HttpAuthenticationVerdict(outcome, [], null);
        }
    }
}
