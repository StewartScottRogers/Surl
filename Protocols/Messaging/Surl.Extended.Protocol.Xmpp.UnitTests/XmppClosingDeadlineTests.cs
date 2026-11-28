using System.Net;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Xmpp.UnitTests.XmppLoginScript;

namespace Surl.Extended.Protocol.Xmpp.UnitTests;

/// <summary>
/// The one-second write deadline of every stream error that closes a stream (ADR-0006 section 5 and
/// amendment 3): from the violation, on the exchange's clock, over the bytes queued ahead, the error
/// and the completion of writes, and a close without an abort. The slow consumer's is in
/// <see cref="XmppStanzaRouterTests"/>.
/// </summary>
[TestClass]
public sealed class XmppClosingDeadlineTests
{
    private const string Domain = "im.example.com";

    private static readonly TimeSpan JustUnderTheDeadline = TimeSpan.FromMilliseconds(999);

    private static readonly TimeSpan TheRestOfTheDeadline = TimeSpan.FromMilliseconds(1);

    private readonly ManualTimeProvider clock = new();
    private readonly UnitTestXmppClientConnection connection = new();
    private readonly RecordingExchangeLog log = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ElementOverTheSizeLimitAndAWriteThatNeverCompletes_EndsOneSecondLaterWithoutAnAbort()
    {
        var serving = await OpenStreamAsync(ExchangeLimits.Default with { MaxMessageBytes = 10000 });
        connection.WritesWaitFor = new TaskCompletionSource().Task;

        connection.Send("<message><body>" + new string('x', 20000));
        await WaitUntilAsync(() => connection.WritesHeld == 1);

        await AssertEndsAtTheDeadlineAsync(serving, "policy-violation");
    }

    [TestMethod]
    public async Task ServeAsync_HeadTimeoutAndAWriteThatNeverCompletes_EndsOneSecondLaterWithoutAnAbort()
    {
        connection.WritesWaitFor = new TaskCompletionSource().Task;
        connection.Send("<?xml version='1.0'?><stream:str");
        var serving = Serve(ExchangeLimits.Default);
        await WaitUntilAsync(() => clock.PendingTimerCount == 2 && connection.ReadsWaiting > 1);

        clock.Advance(ExchangeLimits.Default.HeadTimeout);
        await WaitUntilAsync(() => connection.WritesHeld == 1);

        await AssertEndsAtTheDeadlineAsync(serving, "connection-timeout");
    }

    [TestMethod]
    public async Task ServeAsync_LoginDeadlineAndAWriteThatNeverCompletes_EndsOneSecondLaterWithoutAnAbort()
    {
        var serving = await OpenStreamAsync(ExchangeLimits.Default);
        connection.WritesWaitFor = new TaskCompletionSource().Task;

        clock.Advance(ExchangeLimits.Default.HeadTimeout * 2);
        await WaitUntilAsync(() => connection.WritesHeld == 1);

        await AssertEndsAtTheDeadlineAsync(serving, "policy-violation");
    }

    [TestMethod]
    public async Task ServeAsync_LoginDeadlineWhileTheStreamsOwnAnswerIsStalled_EndsOneSecondLaterWithoutAnAbort()
    {
        var serving = await OpenStreamAsync(ExchangeLimits.Default);
        connection.WritesWaitFor = new TaskCompletionSource().Task;
        connection.Send("<starttls xmlns='urn:ietf:params:xml:ns:xmpp-tls'/>");
        await WaitUntilAsync(() => connection.WritesHeld == 1);

        clock.Advance(ExchangeLimits.Default.HeadTimeout * 2);

        await AssertEndsAtTheDeadlineAsync(serving, "policy-violation");
    }

    [TestMethod]
    public async Task ServeAsync_CompletingTheWritesAfterAStreamErrorNeverCompletes_EndsOneSecondLaterWithoutAnAbort()
    {
        var serving = await OpenStreamAsync(ExchangeLimits.Default);
        connection.CompleteWritesWaitsFor = new TaskCompletionSource().Task;

        connection.Send("<message/>");
        await WaitUntilAsync(() => connection.IsCompletingWrites);

        await AssertEndsAtTheDeadlineAsync(serving, "not-authorized");
        StringAssert.EndsWith(connection.Written, ErrorAndClose("not-authorized"));
    }

    private async Task AssertEndsAtTheDeadlineAsync(Task serving, string condition)
    {
        clock.Advance(JustUnderTheDeadline);
        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(TheRestOfTheDeadline);
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsFalse(connection.IsAborted);
        CollectionAssert.Contains(
            log.Notes.ToList(),
            $"The stream error {condition} was not written and the writes completed within the one-second write deadline; closed.");
    }

    private async Task<Task> OpenStreamAsync(ExchangeLimits limits)
    {
        connection.Send(ClientHeader);
        var serving = Serve(limits);
        await WaitUntilAsync(() => connection.Written.Contains("</stream:features>", StringComparison.Ordinal) && connection.ReadsWaiting > 1);
        return serving;
    }

    private Task Serve(ExchangeLimits limits)
    {
        var context = new ExchangeContext(
            1,
            new ListenUrl("xmpp", Domain, 5222).WithBoundPort(5222),
            new IPEndPoint(IPAddress.Loopback, 5222),
            new IPEndPoint(IPAddress.Loopback, 50000),
            log,
            clock,
            TestContext.CancellationToken)
        {
            Limits = limits,
        };

        return new XmppServer(new XmppServerOptions { RandomSource = new CountingRandomSource(), IsTlsUpgradeAvailable = true })
            .ServeAsync(connection, context);
    }

    private async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail("The server did not reach the expected state in time.");
            }

            await Task.Delay(5, TestContext.CancellationToken);
        }
    }
}
