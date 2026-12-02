using System.Net;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ftp.FtpTestExchange;

namespace Surl.Protocol.Ftp;

/// <summary>
/// ADR-0006 Amendment 6 on FTP: the first command line has the time the first head clock has
/// left, and the TLS handshakes of <c>AUTH TLS</c> and of a protected data connection each have
/// one head timeout of their own.
/// </summary>
[TestClass]
public sealed class FtpHeadClockTests
{
    private const string AuthAccepted = "234 AUTH accepted, start TLS\r\n";
    private const string NoopReply = "200 NOOP ok\r\n";
    private const string SecureLogin = "PBSZ 0\r\nUSER anonymous\r\nPASS ftp@example.com\r\n";
    private const string SecureLoginReplies = "200 PBSZ=0\r\n" + AnonymousLoginReplies;
    private const string PassiveReply = "229 Entering Extended Passive Mode (|||50100|)\r\n";
    private const string CannotOpenDataConnection = "425 Cannot open data connection\r\n";

    private static readonly TimeSpan HeadTimeout = ExchangeLimits.Default.HeadTimeout;
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);
    private static readonly TimeSpan AlreadySpent = TimeSpan.FromSeconds(12);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task FirstLine_StartSetEarlier_Answers421WhenTheTimeLeftRunsOut()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var start = clock.GetTimestamp();
        clock.Advance(AlreadySpent);
        var context = Context(clock, TestContext.CancellationToken, log: log) with { FirstHeadClockStartTimestamp = start };
        var connection = new InMemoryConnection(Ascii("USER anon"), peerHalfClosesWhenExhausted: false);

        var serving = Server().ServeAsync(connection, context);
        clock.Advance(HeadTimeout - AlreadySpent - Tick);
        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(1, clock.PendingTimerCount);
        clock.Advance(Tick);
        await serving;

        Assert.AreEqual(Greeting + HeadTimedOutReply, Text(connection.WrittenBytes));
        Assert.IsTrue(connection.WritesCompleted);
        Assert.IsFalse(connection.Aborted);
        CollectionAssert.AreEqual(
            new[] { "A command line was not complete within the head timeout; answered 421 and closed." },
            log.Notes.ToArray());
    }

    [TestMethod]
    public async Task LaterLine_StartSetEarlier_HasTheWholeHeadTimeout()
    {
        var clock = new ManualTimeProvider();
        var start = clock.GetTimestamp();
        clock.Advance(AlreadySpent);
        var context = Context(clock, TestContext.CancellationToken) with { FirstHeadClockStartTimestamp = start };
        var connection = new InMemoryConnection(Ascii("NOOP\r\nNOO"), peerHalfClosesWhenExhausted: false);

        var serving = Server().ServeAsync(connection, context);
        clock.Advance(HeadTimeout - Tick);
        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(1, clock.PendingTimerCount);
        clock.Advance(Tick);
        await serving;

        Assert.AreEqual(Greeting + NoopReply + HeadTimedOutReply, Text(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FirstLine_NoTimeLeft_Answers421AtOnce()
    {
        var clock = new ManualTimeProvider();
        var start = clock.GetTimestamp();
        clock.Advance(HeadTimeout);
        var context = Context(clock, TestContext.CancellationToken) with { FirstHeadClockStartTimestamp = start };
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);

        await Server().ServeAsync(connection, context);

        Assert.AreEqual(Greeting + HeadTimedOutReply, Text(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FirstLine_InfiniteHeadTimeoutWithAStartSet_NeverTimesOut()
    {
        var clock = new ManualTimeProvider();
        var start = clock.GetTimestamp();
        clock.Advance(AlreadySpent);
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };
        var context = Context(clock, idleTimeout.Token, limits) with { FirstHeadClockStartTimestamp = start };
        var connection = new InMemoryConnection(Ascii("USER anon"), peerHalfClosesWhenExhausted: false);

        var serving = Server().ServeAsync(connection, context);
        clock.Advance(TimeSpan.FromDays(365));

        Assert.AreEqual(0, clock.PendingTimerCount);
        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(Greeting, Text(connection.WrittenBytes));
        await idleTimeout.CancelAsync();
        await serving;
        Assert.AreEqual(Greeting + ExchangeCancelledReply, Text(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task AuthHandshake_StalledForTheHeadTimeout_EndsTheExchangeWithNothingMoreWritten()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var control = new UpgradeStallingConnection(Ascii("AUTH TLS\r\n"));
        var start = clock.GetTimestamp();
        clock.Advance(AlreadySpent);
        var context = Context(clock, TestContext.CancellationToken, log: log) with { FirstHeadClockStartTimestamp = start };

        var serving = Server(isTlsUpgradeAvailable: true).ServeAsync(control, context);
        await control.UpgradeStalled.WaitAsync(TestContext.CancellationToken);
        clock.Advance(HeadTimeout - Tick);
        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(1, clock.PendingTimerCount);
        clock.Advance(Tick);
        await serving;

        Assert.AreEqual(Greeting + AuthAccepted, Text(control.WrittenBytes));
        Assert.IsFalse(control.Aborted);
        CollectionAssert.AreEqual(
            new[] { "The TLS handshake after AUTH was not complete within the head timeout; closed the connection." },
            log.Notes.ToArray());
    }

    [TestMethod]
    public async Task AuthHandshake_CompletedInTime_TimesTheNextLineFromItsFirstByte()
    {
        var clock = new ManualTimeProvider();
        var control = new UpgradeStallingConnection(Ascii("AUTH TLS\r\n", "NOO"));

        var serving = Server(isTlsUpgradeAvailable: true).ServeAsync(control, Context(clock, TestContext.CancellationToken));
        await control.UpgradeStalled.WaitAsync(TestContext.CancellationToken);
        clock.Advance(HeadTimeout - Tick);
        control.CompleteUpgrade();
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(HeadTimeout - Tick);
        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(1, clock.PendingTimerCount);
        clock.Advance(Tick);
        await serving;

        Assert.AreEqual(Greeting + AuthAccepted + HeadTimedOutReply, Text(control.WrittenBytes));
    }

    [TestMethod]
    public async Task AuthHandshake_CompletedInTime_RunsNoClockBeforeTheNextLinesFirstByte()
    {
        var clock = new ManualTimeProvider();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var control = new UpgradeStallingConnection(Ascii("AUTH TLS\r\n"));

        var serving = Server(isTlsUpgradeAvailable: true).ServeAsync(control, Context(clock, idleTimeout.Token));
        await control.UpgradeStalled.WaitAsync(TestContext.CancellationToken);
        control.CompleteUpgrade();
        Assert.AreEqual(0, clock.PendingTimerCount);
        clock.Advance(HeadTimeout * 4);

        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(Greeting + AuthAccepted, Text(control.WrittenBytes));
        await idleTimeout.CancelAsync();
        await serving;
        Assert.AreEqual(Greeting + AuthAccepted + ExchangeCancelledReply, Text(control.WrittenBytes));
    }

    [TestMethod]
    public async Task AuthHandshake_ExchangeCancelledAtShutdown_ThrowsWithNoFarewellAndNoNote()
    {
        var log = new RecordingExchangeLog();
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var control = new UpgradeStallingConnection(Ascii("AUTH TLS\r\n"));
        var context = Context(new ManualTimeProvider(), shutdown.Token, log: log, shutdownToken: shutdown.Token);

        var serving = Server(isTlsUpgradeAvailable: true).ServeAsync(control, context);
        await control.UpgradeStalled.WaitAsync(TestContext.CancellationToken);
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.AreEqual(Greeting + AuthAccepted, Text(control.WrittenBytes));
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    [DataRow("RETR a.txt", "150 Opening data connection for a.txt (12 bytes)\r\n", DisplayName = "download")]
    [DataRow("STOR b.txt", "150 Opening data connection for b.txt\r\n", DisplayName = "upload")]
    public async Task DataHandshake_StalledForTheHeadTimeout_ClosesTheDataConnectionAnswers425AndGoesOn(
        string command, string openingReply)
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var dataConnection = new UpgradeStallingConnection([]);
        var control = new InMemoryConnection(
            Ascii(SecureLogin + "EPSV\r\n" + command + "\r\nNOOP\r\n"), initialTlsSession: InMemoryConnection.DefaultUpgradeTlsSession);
        var dataConnections = new InMemoryDataConnections().ScriptPassiveListener(new IPEndPoint(IPAddress.Loopback, 50100), dataConnection);
        var server = Server(contentStore: FtpUploadTests.Store(StandardFileSystem()));
        var context = Context(clock, TestContext.CancellationToken, log: log, dataConnections: dataConnections, scheme: "ftps");

        var serving = server.ServeAsync(control, context);
        await dataConnection.UpgradeStalled.WaitAsync(TestContext.CancellationToken);
        clock.Advance(HeadTimeout - Tick);
        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(1, clock.PendingTimerCount);
        Assert.IsFalse(dataConnection.Disposed);
        clock.Advance(Tick);
        await serving;

        Assert.AreEqual(
            Greeting + SecureLoginReplies + PassiveReply + openingReply + CannotOpenDataConnection + NoopReply,
            Text(control.WrittenBytes));
        Assert.IsTrue(dataConnection.Disposed);
        Assert.IsFalse(dataConnection.Aborted);
        Assert.IsEmpty(dataConnection.WrittenBytes);
        CollectionAssert.AreEqual(
            new[] { "The TLS handshake on the data connection was not complete within the head timeout; closed it and answered 425." },
            log.Notes.ToArray());
    }
}
