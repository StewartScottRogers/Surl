using Surl.MailStore;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Imap.ImapTestExchange;

namespace Surl.Protocol.Imap;

/// <summary>
/// ADR-0055 Amendment 3: one head clock bounds a whole command, its literals and the lines after
/// them; <c>APPEND</c>'s message is under none, and the line after it and each <c>AUTHENTICATE</c>
/// continuation line have one of their own.
/// </summary>
[TestClass]
public sealed class ImapHeadClockTests
{
    private const string Continuation = "+ Ready for literal data\r\n";
    private const string TimedOut = "* BYE surl Timeout waiting for a command, closing\r\n";

    private static readonly TimeSpan HeadTimeout = ExchangeLimits.Default.HeadTimeout;
    private static readonly TimeSpan Step = HeadTimeout / 5;
    private static readonly TimeSpan LongerThanTheHeadTimeout = HeadTimeout * 3;
    private static readonly TimeSpan OneTick = TimeSpan.FromTicks(1);

    private readonly ManualTimeProvider clock = new();
    private readonly ClientDrivenConnection connection = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(30_000, CooperativeCancellation = true)]
    public async Task ServeAsync_LaterCommandInsideItsSecondLiteral_IsCutOffAHeadTimeoutAfterItsFirstByte()
    {
        var serving = Serve(Server(AnonymousStore(clock)));
        await WaitingReadAsync();
        await SendAsync("a NOOP\r\n");
        clock.Advance(LongerThanTheHeadTimeout);

        await SendAsync("b LOGIN {1}\r\n");
        clock.Advance(Step);
        await SendAsync("u");
        clock.Advance(Step);
        await SendAsync(" {2}\r\n");
        clock.Advance(Step);
        var waitingRead = await SendAsync("p");

        await AssertCutOffAfterAsync(HeadTimeout - (Step * 3), waitingRead, serving);
        Assert.AreEqual("a OK NOOP completed\r\n" + Continuation + Continuation + TimedOut, AfterGreeting(connection.WrittenBytes));
    }

    [TestMethod]
    [Timeout(30_000, CooperativeCancellation = true)]
    public async Task ServeAsync_LaterCommandWaitingForTheLineAfterALiteral_IsCutOffAHeadTimeoutAfterItsFirstByte()
    {
        var serving = Serve(Server(AnonymousStore(clock)));
        await WaitingReadAsync();
        await SendAsync("a NOOP\r\n");
        clock.Advance(LongerThanTheHeadTimeout);

        await SendAsync("b LOGIN {1}\r\n");
        clock.Advance(Step);
        await SendAsync("u");
        clock.Advance(Step);
        await SendAsync(" {1}\r\n");
        clock.Advance(Step);
        var waitingRead = await SendAsync("p");

        await AssertCutOffAfterAsync(HeadTimeout - (Step * 3), waitingRead, serving);
        Assert.AreEqual("a OK NOOP completed\r\n" + Continuation + Continuation + TimedOut, AfterGreeting(connection.WrittenBytes));
    }

    [TestMethod]
    [Timeout(30_000, CooperativeCancellation = true)]
    public async Task ServeAsync_FirstCommandWithALiteral_IsCutOffWhenTheFirstHeadTimeLeftRunsOut()
    {
        var firstHeadClockStart = clock.GetTimestamp();
        clock.Advance(Step);
        var serving = Serve(Server(AnonymousStore(clock)), firstHeadClockStart);
        await WaitingReadAsync();

        clock.Advance(Step);
        await SendAsync("a LOGIN {10}\r\n");
        clock.Advance(Step);
        var waitingRead = await SendAsync("abc");

        await AssertCutOffAfterAsync(HeadTimeout - (Step * 3), waitingRead, serving);
        Assert.AreEqual(Continuation + TimedOut, AfterGreeting(connection.WrittenBytes));
    }

    [TestMethod]
    [Timeout(30_000, CooperativeCancellation = true)]
    public async Task ServeAsync_FirstCommandAnAppend_ReadsTheMessageUnderNoHeadClockAndGivesTheLineAfterItAWholeOne()
    {
        var firstHeadClockStart = clock.GetTimestamp();
        clock.Advance(Step);
        var serving = Serve(Server(AnonymousStore(clock)), firstHeadClockStart);
        await WaitingReadAsync();
        await SendAsync("a APPEND INBOX {21}\r\n");
        clock.Advance(LongerThanTheHeadTimeout);
        await SendAsync("Subject: s");
        clock.Advance(LongerThanTheHeadTimeout);
        await SendAsync("\r\n\r\nhello\r");
        await SendAsync("\n");
        clock.Advance(LongerThanTheHeadTimeout);

        var waitingRead = await SendAsync("\r");
        clock.Advance(HeadTimeout - OneTick);
        Assert.IsFalse(waitingRead.IsCancellationRequested);
        await SendAsync("\n");

        Assert.AreEqual(
            $"{Continuation}a OK [APPENDUID {UidValidity + (uint)Step.TotalSeconds} 1] APPEND completed\r\n", AfterGreeting(connection.WrittenBytes));
        Assert.IsFalse(serving.IsCompleted);
    }

    [TestMethod]
    [Timeout(30_000, CooperativeCancellation = true)]
    public async Task ServeAsync_LineAfterAnAppendMessageNotComplete_IsCutOffAHeadTimeoutAfterItsFirstByte()
    {
        var store = AnonymousStore(clock);
        var serving = Serve(Server(store));
        await WaitingReadAsync();
        await SendAsync("a NOOP\r\n");
        await SendAsync("b APPEND INBOX {5}\r\n");
        clock.Advance(LongerThanTheHeadTimeout);
        await SendAsync("hello");
        clock.Advance(LongerThanTheHeadTimeout);

        var waitingRead = await SendAsync("\r");

        await AssertCutOffAfterAsync(HeadTimeout, waitingRead, serving);
        Assert.AreEqual("a OK NOOP completed\r\n" + Continuation + TimedOut, AfterGreeting(connection.WrittenBytes));
        Assert.AreEqual(MailStoreOutcome.Succeeded, store.ReadMailbox(store.ViewFor(null), "INBOX", out var snapshot));
        Assert.IsEmpty(snapshot!.Messages);
    }

    [TestMethod]
    [Timeout(30_000, CooperativeCancellation = true)]
    public async Task ServeAsync_EachAuthenticateContinuationLine_HasAWholeHeadTimeoutFromItsFirstByte()
    {
        var policy = new ScriptedLoginPolicy
        {
            Steps = [ScriptedLoginPolicy.Challenge([]), ScriptedLoginPolicy.Challenge([]), ScriptedLoginPolicy.Ended(SaslLoginOutcome.Accepted)],
        };
        var serving = Serve(Server(AnonymousStore(clock), policy));
        await WaitingReadAsync();
        await SendAsync("a AUTHENTICATE PLAIN\r\n");
        clock.Advance(LongerThanTheHeadTimeout);

        var firstLineRead = await SendAsync("A");
        clock.Advance(HeadTimeout - OneTick);
        Assert.IsFalse(firstLineRead.IsCancellationRequested);
        await SendAsync("HUAcA==\r\n");
        clock.Advance(LongerThanTheHeadTimeout);
        var secondLineRead = await SendAsync("A");

        await AssertCutOffAfterAsync(HeadTimeout, secondLineRead, serving);
        Assert.AreEqual("+ \r\n+ \r\n" + TimedOut, AfterGreeting(connection.WrittenBytes));
        Assert.HasCount(1, policy.Responses);
    }

    private Task Serve(ImapProtocolServer server, long? firstHeadClockStartTimestamp = null) =>
        server.ServeAsync(connection, Context(clock, TestContext.CancellationToken, firstHeadClockStartTimestamp: firstHeadClockStartTimestamp));

    private ValueTask<CancellationToken> WaitingReadAsync() => connection.WaitForWaitingReadAsync(TestContext.CancellationToken);

    // Sends the client's bytes and waits until the server asks for more, so the clock is moved
    // only once the server has acted on them.
    private ValueTask<CancellationToken> SendAsync(string text)
    {
        connection.Send(text);
        return WaitingReadAsync();
    }

    // The waiting read is still open one tick before timeLeft has passed, and the session ends at it.
    private async Task AssertCutOffAfterAsync(TimeSpan timeLeft, CancellationToken waitingRead, Task serving)
    {
        clock.Advance(timeLeft - OneTick);
        Assert.IsFalse(waitingRead.IsCancellationRequested);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(OneTick);
        Assert.IsTrue(waitingRead.IsCancellationRequested);
        await serving;
    }
}
