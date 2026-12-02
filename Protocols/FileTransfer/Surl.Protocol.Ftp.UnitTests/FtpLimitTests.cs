using System.Net;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ftp.FtpTestExchange;

namespace Surl.Protocol.Ftp;

/// <summary>
/// ADR-0006 section 5's FTP column, as ADR-0052 decision 10 words it: a line past the line
/// limit, a line past the head timeout, an exchange cancelled for a limit - a TLS handshake
/// included - and a connection past a connection limit.
/// </summary>
[TestClass]
public sealed class FtpLimitTests
{
    private static readonly TimeSpan HeadTimeout = ExchangeLimits.Default.HeadTimeout;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task LineOfExactly8192Bytes_IsAnswered()
    {
        var written = await ServeAsync(UserLine(8192), TestContext.CancellationToken);

        Assert.AreEqual(Greeting + "331 Password required\r\n", written);
    }

    [TestMethod]
    public async Task LineOf8193Bytes_Answers500AndClosesWithoutReadingOn()
    {
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection(Ascii(UserLine(8193) + "QUIT\r\n"));

        await Server().ServeAsync(connection, Context(new ManualTimeProvider(), TestContext.CancellationToken, log: log));

        Assert.AreEqual(Greeting + LineTooLongReply, Text(connection.WrittenBytes));
        Assert.IsTrue(connection.WritesCompleted);
        Assert.IsFalse(connection.Aborted);
        CollectionAssert.AreEqual(new[] { "A command line was longer than 8192 bytes; answered 500 and closed." }, log.Notes.ToArray());
    }

    [TestMethod]
    public async Task PartialLine_AfterHeadTimeout_Answers421AndCloses()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection(Ascii("USER anon"), peerHalfClosesWhenExhausted: false);

        var serving = Server().ServeAsync(connection, Context(clock, TestContext.CancellationToken, log: log));
        clock.Advance(HeadTimeout - TimeSpan.FromTicks(1));
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));
        await serving;

        Assert.AreEqual(Greeting + HeadTimedOutReply, Text(connection.WrittenBytes));
        Assert.IsTrue(connection.WritesCompleted);
        Assert.IsFalse(connection.Aborted);
        CollectionAssert.AreEqual(
            new[] { "A command line was not complete within the head timeout; answered 421 and closed." },
            log.Notes.ToArray());
    }

    [TestMethod]
    public async Task WaitBetweenCommands_IsNotCutOffByTheHeadTimeout()
    {
        var clock = new ManualTimeProvider();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new InMemoryConnection(Ascii("NOOP\r\n"), peerHalfClosesWhenExhausted: false);

        var serving = Server().ServeAsync(connection, Context(clock, idleTimeout.Token));
        clock.Advance(HeadTimeout * 4);

        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(Greeting + "200 NOOP ok\r\n", Text(connection.WrittenBytes));

        await idleTimeout.CancelAsync();
        await serving;
        Assert.AreEqual(Greeting + "200 NOOP ok\r\n" + ExchangeCancelledReply, Text(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ExchangeCancelledWhileWaitingForACommand_Answers421TimeoutClosingAndCloses()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new InMemoryConnection(Ascii(AnonymousLogin), peerHalfClosesWhenExhausted: false);

        var serving = Server().ServeAsync(connection, Context(clock, idleTimeout.Token, log: log));
        Assert.IsFalse(serving.IsCompleted);
        await idleTimeout.CancelAsync();
        await serving;

        Assert.AreEqual(Greeting + AnonymousLoginReplies + "421 Timeout, closing\r\n", Text(connection.WrittenBytes));
        Assert.IsTrue(connection.WritesCompleted);
        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual("The exchange was cancelled; answered 421 and closed.", log.Notes[^1]);
    }

    [TestMethod]
    public async Task CancellationReplyNotTakenWithinTheWriteDeadline_ClosesWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new WriteStallingConnection([], writesBeforeStalling: 1);

        var serving = Server().ServeAsync(connection, Context(clock, idleTimeout.Token, log: log));
        await idleTimeout.CancelAsync();
        await connection.WriteStalled.WaitAsync(TestContext.CancellationToken);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(FtpProtocolServer.LimitReplyWriteDeadline);
        await serving;

        Assert.AreEqual(Greeting, Text(connection.WrittenBytes));
        Assert.IsFalse(connection.WritesCompleted);
        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual("The reply was not written within the one-second write deadline; the connection was closed.", log.Notes[^1]);
    }

    [TestMethod]
    public async Task ExchangeCancelledAtShutdownWhileWaitingForACommand_ThrowsWithNoFarewell()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new InMemoryConnection(Ascii(AnonymousLogin), peerHalfClosesWhenExhausted: false);

        var serving = Server().ServeAsync(connection, Context(clock, shutdown.Token, log: log, shutdownToken: shutdown.Token));
        Assert.IsFalse(serving.IsCompleted);
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.AreEqual(Greeting + AnonymousLoginReplies, Text(connection.WrittenBytes));
        Assert.IsFalse(connection.WritesCompleted);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ShutdownWhileALimitReplyIsWritten_Throws()
    {
        var clock = new ManualTimeProvider();
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new WriteStallingConnection([], writesBeforeStalling: 1);

        var serving = Server().ServeAsync(connection, Context(clock, shutdown.Token, shutdownToken: shutdown.Token));
        clock.Advance(HeadTimeout);
        await connection.WriteStalled.WaitAsync(TestContext.CancellationToken);
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.AreEqual(Greeting, Text(connection.WrittenBytes));
        Assert.IsFalse(connection.Aborted);
    }

    [TestMethod]
    public async Task CancellationThrownWhileTheExchangeIsNotCancelled_PropagatesWithoutAReply()
    {
        var fileSystem = new UnitTestThrowingContentFileSystem(new OperationCanceledException(), failsStatus: true);
        var connection = new InMemoryConnection(Ascii(AnonymousLogin + "SIZE a.txt\r\n"));

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => Server(contentStore: fileSystem.ContentStore())
            .ServeAsync(connection, Context(new ManualTimeProvider(), TestContext.CancellationToken)));

        Assert.AreEqual(Greeting + AnonymousLoginReplies, Text(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ReadFailure_PropagatesWithoutAReply()
    {
        var connection = new ReadFailingConnection(Ascii("NOOP\r\n"));

        await Assert.ThrowsExactlyAsync<IOException>(
            () => Server().ServeAsync(connection, Context(new ManualTimeProvider(), TestContext.CancellationToken)));

        Assert.AreEqual(Greeting + "200 NOOP ok\r\n", Text(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task LimitReplyNotTakenWithinTheWriteDeadline_ClosesWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new WriteStallingConnection([], writesBeforeStalling: 1);

        var serving = Server().ServeAsync(connection, Context(clock, TestContext.CancellationToken, log: log));
        clock.Advance(HeadTimeout);
        await connection.WriteStalled.WaitAsync(TestContext.CancellationToken);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(FtpProtocolServer.LimitReplyWriteDeadline);
        await serving;

        Assert.AreEqual(Greeting, Text(connection.WrittenBytes));
        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual("The reply was not written within the one-second write deadline; the connection was closed.", log.Notes[1]);
    }

    [TestMethod]
    public async Task ExchangeCancelledWhileTheLimitReplyIsWritten_StillClosesAtTheWriteDeadline()
    {
        var clock = new ManualTimeProvider();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new WriteStallingConnection([], writesBeforeStalling: 1);

        var serving = Server().ServeAsync(connection, Context(clock, idleTimeout.Token));
        clock.Advance(HeadTimeout);
        await connection.WriteStalled.WaitAsync(TestContext.CancellationToken);
        await idleTimeout.CancelAsync();
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(FtpProtocolServer.LimitReplyWriteDeadline);
        await serving;

        Assert.AreEqual(Greeting, Text(connection.WrittenBytes));
        Assert.IsFalse(connection.Aborted);
    }

    // ADR-0006, section 5: no reset at a limit. A cancelled handshake leaves nothing to write on.
    [TestMethod]
    [DataRow("AUTH TLS")]
    [DataRow("AUTH SSL")]
    public async Task ExchangeCancelledForALimitDuringTheAuthHandshake_NotesItAndEndsWithNothingMoreWritten(string command)
    {
        var log = new RecordingExchangeLog();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var control = new UpgradeStallingConnection(Ascii(command + "\r\n"));

        var serving = Server(isTlsUpgradeAvailable: true).ServeAsync(control, Context(new ManualTimeProvider(), limit.Token, log: log));
        await control.UpgradeStalled.WaitAsync(TestContext.CancellationToken);
        await limit.CancelAsync();
        await serving;

        Assert.AreEqual(Greeting + "234 AUTH accepted, start TLS\r\n", Text(control.WrittenBytes));
        Assert.IsFalse(control.WritesCompleted);
        Assert.IsFalse(control.Aborted);
        CollectionAssert.AreEqual(
            new[] { "The exchange was cancelled for a limit during the TLS handshake after AUTH; the connection was closed." },
            log.Notes.ToArray());
    }

    // The control connection is still usable, so it gets the 421; the data connection gets nothing.
    [TestMethod]
    [DataRow("RETR a.txt", "150 Opening data connection for a.txt (12 bytes)\r\n", DisplayName = "download")]
    [DataRow("STOR b.txt", "150 Opening data connection for b.txt\r\n", DisplayName = "upload")]
    public async Task ExchangeCancelledForALimitDuringADataHandshake_Answers421AndWritesNothingOnTheDataConnection(
        string command, string openingReply)
    {
        var log = new RecordingExchangeLog();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var dataConnection = new UpgradeStallingConnection([]);
        var control = new InMemoryConnection(
            Ascii("PBSZ 0\r\n" + AnonymousLogin + "EPSV\r\n" + command + "\r\n"),
            initialTlsSession: InMemoryConnection.DefaultUpgradeTlsSession);
        var dataConnections = new InMemoryDataConnections().ScriptPassiveListener(new IPEndPoint(IPAddress.Loopback, 50100), dataConnection);
        var context = Context(new ManualTimeProvider(), limit.Token, log: log, dataConnections: dataConnections, scheme: "ftps");

        var serving = Server(contentStore: FtpUploadTests.Store(StandardFileSystem())).ServeAsync(control, context);
        await dataConnection.UpgradeStalled.WaitAsync(TestContext.CancellationToken);
        await limit.CancelAsync();
        await serving;

        Assert.AreEqual(
            Greeting + "200 PBSZ=0\r\n" + AnonymousLoginReplies + "229 Entering Extended Passive Mode (|||50100|)\r\n" + openingReply + ExchangeCancelledReply,
            Text(control.WrittenBytes));
        Assert.IsTrue(control.WritesCompleted);
        Assert.IsFalse(control.Aborted);
        Assert.IsEmpty(dataConnection.WrittenBytes);
        Assert.IsFalse(dataConnection.Aborted);
        Assert.IsTrue(dataConnection.Disposed);
        Assert.AreEqual("The exchange was cancelled; answered 421 and closed.", log.Notes[^1]);
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task WriteRefusalAsync_Answers421InPlaceOfTheGreetingAndCloses(ConnectionRefusal refusal)
    {
        var connection = new InMemoryConnection([]);

        await Server().WriteRefusalAsync(connection, refusal, TestContext.CancellationToken);

        Assert.AreEqual("421 Too many connections\r\n", Text(connection.WrittenBytes));
        Assert.IsTrue(connection.WritesCompleted);
    }

    [TestMethod]
    public async Task WriteRefusalAsync_NullConnection_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => Server().WriteRefusalAsync(null!, ConnectionRefusal.TooManyConnections, TestContext.CancellationToken).AsTask());
    }

    // "USER " and CRLF around a name that makes the line lineBytes long.
    private static string UserLine(int lineBytes) => "USER " + new string('x', lineBytes - 7) + "\r\n";
}
