using Surl.Protocol.Abstractions;
using static Surl.Protocol.Smtp.SmtpTestExchange;

namespace Surl.Protocol.Smtp;

/// <summary>
/// <c>STARTTLS</c> (RFC 3207) and implicit TLS, as ADR-0053 decisions 2 and 5 decide: the
/// capability list per TLS state, the upgrade point, the discard of pipelined bytes and the
/// session starting over.
/// </summary>
[TestClass]
public sealed class SmtpStartTlsTests
{
    private const string ReadyToStartTls = "220 2.0.0 Ready to start TLS\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_EhloOnPlaintextWithTlsUpgradeAvailable_AdvertisesStartTlsLast()
    {
        var connection = await ServeStartTlsAsync(new InMemoryConnection(Ascii("EHLO c\r\n")));

        Assert.AreEqual(Greeting + EhloReplyWithStartTls, Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_EhloWithTlsUpgradeUnavailable_DoesNotAdvertiseStartTls()
    {
        var clock = new ManualTimeProvider();
        var connection = new InMemoryConnection(Ascii("EHLO c\r\n"));

        await Server(AnonymousStore(clock)).ServeAsync(connection, Context(clock, TestContext.CancellationToken));

        Assert.AreEqual(Greeting + EhloReply, Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_EhloOnImplicitTls_DoesNotAdvertiseStartTls()
    {
        var connection = await ServeStartTlsAsync(new InMemoryConnection(Ascii("EHLO c\r\n"), initialTlsSession: InMemoryConnection.DefaultUpgradeTlsSession));

        Assert.AreEqual(Greeting + EhloReply, Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_StartTls_Answers220UpgradesAndAdvertisesTheTlsListAfter()
    {
        var connection = await ServeStartTlsAsync(new InMemoryConnection(Ascii("EHLO c\r\nSTARTTLS\r\n", "EHLO c\r\n")));

        Assert.IsTrue(connection.UpgradeRequested);
        Assert.AreSame(InMemoryConnection.DefaultUpgradeTlsSession, connection.TlsSession);
        Assert.AreEqual(Greeting + EhloReplyWithStartTls + ReadyToStartTls + EhloReply, Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_BytesPipelinedAfterStartTls_AreDiscardedNeverRun()
    {
        var log = new RecordingExchangeLog();
        var connection = await ServeStartTlsAsync(new InMemoryConnection(Ascii("STARTTLS\r\nQUIT\r\n", "NOOP\r\n")), log);

        Assert.AreEqual(Greeting + ReadyToStartTls + "250 2.0.0 OK\r\n", Utf8(connection.WrittenBytes));
        Assert.IsFalse(connection.WritesCompleted);
        CollectionAssert.AreEqual(new[] { "Discarded 6 bytes sent after STARTTLS" }, log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_StartTlsTwice_Answers503TheSecondTime()
    {
        var connection = await ServeStartTlsAsync(new InMemoryConnection(Ascii("STARTTLS\r\n", "STARTTLS\r\n")));

        Assert.AreEqual(Greeting + ReadyToStartTls + "503 5.5.1 Already using TLS\r\n", Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_StartTlsWithTlsUpgradeUnavailable_Answers454AndStaysPlaintext()
    {
        var clock = new ManualTimeProvider();
        var connection = new InMemoryConnection(Ascii("STARTTLS\r\n", "NOOP\r\n"));

        await Server(AnonymousStore(clock)).ServeAsync(connection, Context(clock, TestContext.CancellationToken));

        Assert.IsFalse(connection.UpgradeRequested);
        Assert.IsNull(connection.TlsSession);
        Assert.AreEqual(Greeting + "454 4.7.0 TLS not available\r\n250 2.0.0 OK\r\n", Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_StartTlsWithAnArgument_Answers501AndDoesNotUpgrade()
    {
        var connection = await ServeStartTlsAsync(new InMemoryConnection(Ascii("STARTTLS now\r\n")));

        Assert.IsFalse(connection.UpgradeRequested);
        Assert.AreEqual(Greeting + "501 5.5.4 Syntax: STARTTLS takes no argument\r\n", Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_FailedUpgrade_ThrowsTheHandshakeFailureAndWritesNothingAfter220()
    {
        var clock = new ManualTimeProvider();
        var connection = new InMemoryConnection(Ascii("STARTTLS\r\n", "NOOP\r\n"), upgradeFails: true);

        await Assert.ThrowsExactlyAsync<TlsHandshakeException>(
            () => StartTlsServer(AnonymousStore(clock)).ServeAsync(connection, Context(clock, TestContext.CancellationToken)));

        Assert.IsTrue(connection.UpgradeRequested);
        Assert.AreEqual(Greeting + ReadyToStartTls, Utf8(connection.WrittenBytes));
    }

    // ADR-0006, Amendment 6, decision 4: the handshake has one whole head timeout from the upgrade
    // call, however little of the first head clock was left.
    [TestMethod]
    public async Task ServeAsync_HandshakeNotCompleteWithinTheHeadTimeout_NotesItAndEndsWithNothingMoreWritten()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var start = clock.GetTimestamp();
        clock.Advance(TimeSpan.FromSeconds(10));
        var connection = new HandshakeStallingConnection(Ascii("STARTTLS\r\n"));

        var serving = StartTlsServer(AnonymousStore(clock))
            .ServeAsync(connection, Context(clock, TestContext.CancellationToken, log: log, firstHeadClockStartTimestamp: start));
        Assert.IsTrue(connection.UpgradeRequested);
        clock.Advance(ExchangeLimits.Default.HeadTimeout - TimeSpan.FromTicks(1));
        Assert.AreEqual(1, clock.PendingTimerCount);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));
        await serving;

        Assert.AreEqual(Greeting + ReadyToStartTls, Utf8(connection.WrittenBytes));
        Assert.IsFalse(connection.WritesCompleted);
        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual("The TLS handshake after STARTTLS was not complete within the head timeout; the connection was closed.", log.Notes.Single());
    }

    // ADR-0006, Amendment 8: a limit never resets, and a cancelled handshake leaves the connection
    // unusable (IConnection.UpgradeToTlsAsync), so no 421 can follow.
    [TestMethod]
    public async Task ServeAsync_CancelledForALimitDuringTheHandshake_NotesItAndEndsWithNothingMoreWritten()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new HandshakeStallingConnection(Ascii("STARTTLS\r\n"));

        var serving = StartTlsServer(AnonymousStore(clock))
            .ServeAsync(connection, Context(clock, limit.Token, log: log));
        Assert.IsTrue(connection.UpgradeRequested);
        await limit.CancelAsync();
        await serving;

        Assert.AreEqual(Greeting + ReadyToStartTls, Utf8(connection.WrittenBytes));
        Assert.IsFalse(connection.WritesCompleted);
        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual("The exchange was cancelled for a limit during the TLS handshake after STARTTLS; the connection was closed.", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownDuringTheHandshake_Throws()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new HandshakeStallingConnection(Ascii("STARTTLS\r\n"));

        var serving = StartTlsServer(AnonymousStore(clock))
            .ServeAsync(connection, Context(clock, shutdown.Token, log: log, shutdownToken: shutdown.Token));
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.AreEqual(Greeting + ReadyToStartTls, Utf8(connection.WrittenBytes));
        Assert.IsFalse(connection.Aborted);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_CommandAfterTheUpgrade_IsTimedFromItsFirstByte()
    {
        var clock = new ManualTimeProvider();
        var connection = new ClientDrivenConnection();
        connection.Send("STARTTLS\r\n");

        var serving = StartTlsServer(AnonymousStore(clock))
            .ServeAsync(connection, Context(clock, TestContext.CancellationToken));
        Assert.AreEqual(0, clock.PendingTimerCount);
        clock.Advance(ExchangeLimits.Default.HeadTimeout * 2);
        Assert.IsFalse(serving.IsCompleted);
        connection.Send("NOO");
        while (clock.PendingTimerCount < 1)
        {
            Assert.IsFalse(serving.IsCompleted);
            await Task.Delay(1, TestContext.CancellationToken);
        }

        clock.Advance(ExchangeLimits.Default.HeadTimeout - TimeSpan.FromTicks(1));
        Assert.AreEqual(1, clock.PendingTimerCount);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));
        await serving;

        Assert.AreEqual(
            Greeting + ReadyToStartTls + "421 4.4.2 surl Timeout waiting for a command, closing\r\n",
            Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_MailBeforeTheNewEhlo_Answers503()
    {
        var connection = await ServeStartTlsAsync(new InMemoryConnection(Ascii("EHLO c\r\nSTARTTLS\r\n", "MAIL FROM:<a@x>\r\n")));

        Assert.AreEqual(Greeting + EhloReplyWithStartTls + ReadyToStartTls + "503 5.5.1 Send EHLO or HELO first\r\n", Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_TransactionBeforeStartTls_IsForgotten()
    {
        var connection = await ServeStartTlsAsync(new InMemoryConnection(Ascii("EHLO c\r\nMAIL FROM:<a@x>\r\nSTARTTLS\r\n", "EHLO c\r\nRCPT TO:<b@y>\r\n")));

        Assert.AreEqual(
            Greeting + EhloReplyWithStartTls + "250 2.1.0 Sender OK\r\n" + ReadyToStartTls + EhloReply + "503 5.5.1 Send MAIL first\r\n",
            Utf8(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_AuthBeforeTheNewEhlo_Answers503SendEhloFirst()
    {
        var connection = await ServeStartTlsAsync(new InMemoryConnection(Ascii("EHLO c\r\nSTARTTLS\r\n", "AUTH PLAIN AHVzZXIAc2VjcmV0\r\n")));

        Assert.AreEqual(Greeting + EhloReplyWithStartTls + ReadyToStartTls + "503 5.5.1 Send EHLO first\r\n", Utf8(connection.WrittenBytes));
    }

    // The login is dropped at STARTTLS, so a fault rule scoped to its account no longer matches.
    [TestMethod]
    public async Task ServeAsync_RuleScopedToTheAccountLoggedInBeforeStartTls_DoesNotFireAfterTheUpgrade()
    {
        var clock = new ManualTimeProvider();
        var mailPolicy = new ScriptedMailAuthenticationPolicy(["PLAIN"], null, ScriptedMailAuthenticationPolicy.Ended(SaslLoginOutcome.Accepted));
        var server = new SmtpProtocolServer(new AnonymousAuthenticationPolicy(), mailPolicy, AnonymousStore(clock), isTlsUpgradeAvailable: true);
        var faults = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Scheme = "smtp", Command = "NOOP", Account = "user" });
        var events = new RecordingSurlEventPublisher();
        var connection = new InMemoryConnection(Ascii("EHLO c\r\nAUTH PLAIN AHVzZXIAc2VjcmV0\r\nSTARTTLS\r\n", "NOOP\r\n"));

        await server.ServeAsync(connection, Context(clock, TestContext.CancellationToken) with { Faults = faults, Events = events });

        StringAssert.EndsWith(Utf8(connection.WrittenBytes), ReadyToStartTls + "250 2.0.0 OK\r\n");
        Assert.IsNull(faults.Points[^1].Account);
        Assert.IsEmpty(events.Events);
    }

    private async Task<InMemoryConnection> ServeStartTlsAsync(InMemoryConnection connection, IExchangeLog? log = null)
    {
        var clock = new ManualTimeProvider();
        await StartTlsServer(AnonymousStore(clock)).ServeAsync(connection, Context(clock, TestContext.CancellationToken, log: log));
        return connection;
    }
}
