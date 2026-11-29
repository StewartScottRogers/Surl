using System.Text;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Redis.RedisTestExchanges;

namespace Surl.Extended.Protocol.Redis;

/// <summary>
/// The server's command loop, unknown commands and limits (BL-489; ADR-0106 decisions 1, 5 and 6),
/// every byte written by hand from the RESP page and the command reference.
/// </summary>
[TestClass]
public sealed class RedisServerTests
{
    private const string ProtocolErrorNotWritten =
        "A command could not be framed, and the protocol error was not written within the one-second write deadline; closed.";

    private const string TooLongInlineLine = "PING 0123456789abcdef0123456789abcdef0123456789abcdef\r\n";

    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    // Long enough for SUBSCRIBE news as an array, too short for TooLongInlineLine.
    private static readonly ExchangeLimits ShortLines = ExchangeLimits.Default with { MaxLineBytes = 32 };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Schemes_AreRedisAndRediss()
    {
        CollectionAssert.AreEqual(new[] { "redis", "rediss" }, new RedisServer(Anonymous()).Schemes.ToArray());
    }

    [TestMethod]
    public async Task NullArguments_Throw()
    {
        var server = new RedisServer(Anonymous());

        Assert.ThrowsExactly<ArgumentNullException>(() => new RedisServer(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RedisServer(null!, new MessageBus.MessageBus(TimeProvider.System)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RedisServer(Anonymous(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => server.ServeAsync(null!, Context(TestContext.CancellationToken)));
        Assert.ThrowsExactly<ArgumentNullException>(() => server.ServeAsync(Connection([]), null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.WriteRefusalAsync(null!, ConnectionRefusal.TooManyConnections, TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public async Task ServeAsync_UnknownCommand_IsTheUnknownCommandErrorAndTheConnectionStaysOpen()
    {
        var written = await ServeAsync(Anonymous(), TestContext.CancellationToken, Command("FOO", "a", "b"), Command("PING"));

        Assert.AreEqual("-ERR unknown command 'FOO', with args beginning with: 'a' 'b' \r\n+PONG\r\n", written);
    }

    [TestMethod]
    public async Task ServeAsync_UnknownCommandBeforeLogin_IsTheUnknownCommandError()
    {
        var written = await ServeAsync(LoginRequired(), TestContext.CancellationToken, Command("NOSUCH"));

        Assert.AreEqual("-ERR unknown command 'NOSUCH', with args beginning with: \r\n", written);
    }

    [TestMethod]
    public async Task ServeAsync_NameLongerThanAnyServedCommand_IsUnknown()
    {
        var written = await ServeAsync(Anonymous(), TestContext.CancellationToken, Command("PINGPINGPINGPINGPING"));

        Assert.AreEqual("-ERR unknown command 'PINGPINGPINGPINGPING', with args beginning with: \r\n", written);
    }

    [TestMethod]
    public async Task ServeAsync_CommandNamesInAnyCase_AreTheSameCommand()
    {
        var written = await ServeAsync(Anonymous(), TestContext.CancellationToken, "ping\r\n", "PiNg\r\n", Command("eChO", "x"));

        Assert.AreEqual("+PONG\r\n+PONG\r\n$1\r\nx\r\n", written);
    }

    [TestMethod]
    public async Task ServeAsync_PipelinedCommands_AreAnsweredInOrder()
    {
        var written = await ServeAsync(Anonymous(), TestContext.CancellationToken, Command("ECHO", "1") + Command("ECHO", "2") + Command("PING"));

        Assert.AreEqual("$1\r\n1\r\n$1\r\n2\r\n+PONG\r\n", written);
    }

    [TestMethod]
    public async Task ServeAsync_FramingError_AnswersTheProtocolErrorThenCloses()
    {
        var log = new RecordingExchangeLog();
        var connection = Connection(["*1\r\n$x\r\nPING\r\n"]);

        await new RedisServer(Anonymous()).ServeAsync(connection, Context(TestContext.CancellationToken, log: log));

        Assert.AreEqual("-ERR Protocol error: invalid bulk length\r\n", Written(connection));
        Assert.IsTrue(connection.WritesCompleted);
        Assert.AreEqual("A command could not be framed; answered the protocol error and closed.", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_ProtocolErrorNeverTaken_EndsAfterOneSecondWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new WriteStallingConnection(writesBeforeStalling: 0);
        connection.Send(TooLongInlineLine);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, Context(TestContext.CancellationToken, clock, ShortLines, log));
        Assert.AreEqual("-ERR Protocol error: too big inline request\r\n", await connection.WriteStalled.WaitAsync(TestContext.CancellationToken));
        clock.Advance(OneSecond - TimeSpan.FromMilliseconds(1));
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.IsFalse(connection.Aborted);
        Assert.IsEmpty(connection.Written);
        Assert.AreEqual(ProtocolErrorNotWritten, log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_ProtocolErrorBehindADeliveryNeverTaken_EndsAfterOneSecondWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new WriteStallingConnection(writesBeforeStalling: 1);
        var server = new RedisServer(Anonymous());
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var serving = server.ServeAsync(connection, Context(exchange.Token, clock, ShortLines, log));
        await SubscribeThenStallAMessageAsync(server, connection, "hi");
        var deadlineStarted = clock.TimerCreated(OneSecond);
        connection.Send(TooLongInlineLine);
        await deadlineStarted.WaitAsync(TestContext.CancellationToken);
        clock.Advance(OneSecond - TimeSpan.FromMilliseconds(1));
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.IsFalse(connection.Aborted);
        Assert.IsFalse(connection.WritesCompleted);
        Assert.AreEqual("*3\r\n$9\r\nsubscribe\r\n$4\r\nnews\r\n:1\r\n", connection.Written);
        Assert.AreEqual(ProtocolErrorNotWritten, log.Notes.Single());
        await exchange.CancelAsync();
    }

    [TestMethod]
    public async Task ServeAsync_HalfCloseAfterAProtocolErrorNeverCompletes_EndsAfterOneSecondWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new WriteStallingConnection(writesBeforeStalling: 1, halfCloseStalls: true);
        connection.Send(TooLongInlineLine);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, Context(TestContext.CancellationToken, clock, ShortLines, log));
        await connection.FirstWrite.WaitAsync(TestContext.CancellationToken);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(OneSecond);
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual("-ERR Protocol error: too big inline request\r\n", connection.Written);
        Assert.AreEqual(ProtocolErrorNotWritten, log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledForALimitWhileTheProtocolErrorIsWritten_StillGivesItItsSecond()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new WriteStallingConnection(writesBeforeStalling: 0);
        connection.Send(TooLongInlineLine);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, Context(idleTimeout.Token, clock, ShortLines, log));
        await connection.WriteStalled.WaitAsync(TestContext.CancellationToken);
        await idleTimeout.CancelAsync();
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(OneSecond);
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.AreEqual(ProtocolErrorNotWritten, log.Notes.Single());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ServeAsync_ExchangeCancelledForALimitWithAMessageBehindTheProtocolError_StillGivesItItsSecond(bool isPublishedBeforeTheLimit)
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new WriteStallingConnection(writesBeforeStalling: 1);
        var server = new RedisServer(Anonymous());

        var serving = server.ServeAsync(connection, Context(idleTimeout.Token, clock, ShortLines, log));
        connection.Send(Command("SUBSCRIBE", "news"));
        await connection.FirstWrite.WaitAsync(TestContext.CancellationToken);
        connection.Send(TooLongInlineLine);
        await connection.WriteStalled.WaitAsync(TestContext.CancellationToken);
        if (isPublishedBeforeTheLimit)
        {
            await PublishNewsAsync(server, "hi");
            await idleTimeout.CancelAsync();
        }
        else
        {
            await idleTimeout.CancelAsync();
            await PublishNewsAsync(server, "hi");
        }

        clock.Advance(OneSecond - TimeSpan.FromMilliseconds(1));
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.AreEqual(ProtocolErrorNotWritten, log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledForALimitWhileAMessageIsMidWrite_WritesNoProtocolErrorAfterIt()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new WriteStallingConnection(writesBeforeStalling: 1);
        var server = new RedisServer(Anonymous());

        var serving = server.ServeAsync(connection, Context(idleTimeout.Token, clock, ShortLines, log));
        await SubscribeThenStallAMessageAsync(server, connection, "hi");
        var deadlineStarted = clock.TimerCreated(OneSecond);
        connection.Send(TooLongInlineLine);
        await deadlineStarted.WaitAsync(TestContext.CancellationToken);
        await idleTimeout.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TestContext.CancellationToken));
        Assert.AreEqual("*3\r\n$9\r\nsubscribe\r\n$4\r\nnews\r\n:1\r\n", connection.Written);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownWhileTheProtocolErrorIsWritten_CutsItOff()
    {
        var log = new RecordingExchangeLog();
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new WriteStallingConnection(writesBeforeStalling: 0);
        connection.Send(TooLongInlineLine);
        var context = Context(shutdown.Token, limits: ShortLines, log: log) with { ShutdownToken = shutdown.Token };

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, context);
        await connection.WriteStalled.WaitAsync(TestContext.CancellationToken);
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_UnsentMessagesPassTheBoundWhileTheProtocolErrorWaits_ClosesWithNoMoreBytes()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new WriteStallingConnection(writesBeforeStalling: 1);
        var pubSub = new RedisPubSub(new MessageBus.MessageBus(TimeProvider.System), 10, maxUnsentMessageBytes: 40);
        var server = new RedisServer(Anonymous(), new RedisKeyspace(), pubSub);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var serving = server.ServeAsync(connection, Context(exchange.Token, clock, ShortLines, log));
        await SubscribeThenStallAMessageAsync(server, connection, "hi");
        var deadlineStarted = clock.TimerCreated(OneSecond);
        connection.Send(TooLongInlineLine);
        await deadlineStarted.WaitAsync(TestContext.CancellationToken);
        await PublishNewsAsync(server, "hi");
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.AreEqual("*3\r\n$9\r\nsubscribe\r\n$4\r\nnews\r\n:1\r\n", connection.Written);
        Assert.AreEqual("A subscriber's messages could not be sent in time; closed with no more bytes.", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_MoreThanTenElementsBeforeLogin_IsTheUnauthenticatedMultibulkError()
    {
        var written = await ServeAsync(LoginRequired(), TestContext.CancellationToken, Command([.. Enumerable.Repeat("x", 11)]));

        Assert.AreEqual("-ERR Protocol error: unauthenticated multibulk length\r\n", written);
    }

    [TestMethod]
    public async Task ServeAsync_BulkStringOver16KiBBeforeLogin_IsTheUnauthenticatedBulkError()
    {
        var written = await ServeAsync(LoginRequired(), TestContext.CancellationToken, Command("AUTH", new string('p', 16385)));

        Assert.AreEqual("-ERR Protocol error: unauthenticated bulk length\r\n", written);
    }

    [TestMethod]
    public async Task ServeAsync_ElevenElementsAfterLogin_AreRead()
    {
        var written = await ServeAsync(LoginRequired(), TestContext.CancellationToken, Command("AUTH", "hunter2"), Command([.. Enumerable.Repeat("x", 11)]));

        StringAssert.StartsWith(written, "+OK\r\n-ERR unknown command 'x', with args beginning with: 'x' ");
    }

    [TestMethod]
    public async Task ServeAsync_ElevenElementsUnderAllowAnonymous_AreRead()
    {
        var written = await ServeAsync(Anonymous(), TestContext.CancellationToken, Command([.. Enumerable.Repeat("x", 11)]));

        StringAssert.StartsWith(written, "-ERR unknown command 'x'");
    }

    [TestMethod]
    public async Task ServeAsync_CommandPastMaxFilesizeAndFraming_ClosesWithNoBytes()
    {
        var log = new RecordingExchangeLog();
        var limits = ExchangeLimits.Default with { MaxUploadBytes = 8 };
        var connection = Connection([Command([.. Enumerable.Repeat("12345678", 5000)])]);

        await new RedisServer(Anonymous()).ServeAsync(connection, Context(TestContext.CancellationToken, limits: limits, log: log));

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.AreEqual("A command passed --max-filesize plus 64 KiB; closed with no reply.", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_FirstCommandPastTheHeadTimeout_ClosesWithNoBytes()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = Connection(["*1\r\n$4\r\nPI"], peerHalfCloses: false);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, Context(TestContext.CancellationToken, clock, log: log));
        clock.Advance(ExchangeLimits.Default.HeadTimeout);
        await serving;

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.AreEqual("No complete command within the head timeout; closed with no reply.", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_LaterCommandIncompleteWithinTheHeadTimeoutOfItsFirstByte_ClosesWithNoMoreBytes()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = Connection(["PING\r\n*1\r\n"], peerHalfCloses: false);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, Context(TestContext.CancellationToken, clock, log: log));
        clock.Advance(ExchangeLimits.Default.HeadTimeout);
        await serving;

        Assert.AreEqual("+PONG\r\n", Written(connection));
        Assert.AreEqual("No complete command within the head timeout; closed with no reply.", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_QuietBetweenCommands_IsNotBoundByTheHeadTimeout()
    {
        var clock = new ManualTimeProvider();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = Connection(["PING\r\n"], peerHalfCloses: false);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, Context(idleTimeout.Token, clock));
        clock.Advance(TimeSpan.FromDays(1));
        Assert.IsFalse(serving.IsCompleted);
        await idleTimeout.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.AreEqual("+PONG\r\n", Written(connection));
    }

    [TestMethod]
    public async Task ServeAsync_InfiniteHeadTimeout_WaitsUntilTheExchangeIsCancelled()
    {
        var clock = new ManualTimeProvider();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };
        var connection = Connection(["PING\r\n*1\r\n"], peerHalfCloses: false);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, Context(idleTimeout.Token, clock, limits));
        clock.Advance(TimeSpan.FromDays(1));
        Assert.IsFalse(serving.IsCompleted);
        await idleTimeout.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.AreEqual("+PONG\r\n", Written(connection));
    }

    [TestMethod]
    public async Task ServeAsync_FirstCommandOnAHeadClockAlreadyRunning_EndsWhenTheTimeLeftRunsOut()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var context = ContextWithHeadClockStarted(clock, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(10), log);
        var connection = Connection(["*1\r\n$4\r\nPI"], peerHalfCloses: false);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, context);
        clock.Advance(TimeSpan.FromSeconds(6) - TimeSpan.FromTicks(1));

        Assert.AreEqual(1, clock.PendingTimerCount);
        Assert.IsFalse(serving.IsCompleted);
        Assert.IsEmpty(log.Notes);

        clock.Advance(TimeSpan.FromTicks(1));
        Assert.AreEqual(0, clock.PendingTimerCount);
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.AreEqual("No complete command within the head timeout; closed with no reply.", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_FirstCommandOnAHeadClockAlreadyRunOut_ClosesAtOnceWithNoBytes()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var context = ContextWithHeadClockStarted(clock, TimeSpan.FromSeconds(11), TimeSpan.FromSeconds(10), log);
        var connection = Connection(["*1\r\n$4\r\nPI"], peerHalfCloses: false);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, context);

        Assert.IsTrue(serving.IsCompleted);
        await serving;
        Assert.IsEmpty(connection.WrittenBytes);
        Assert.AreEqual("No complete command within the head timeout; closed with no reply.", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_LaterCommandOnAHeadClockAlreadyRunning_GetsTheWholeHeadTimeoutFromItsFirstByte()
    {
        var headTimeout = TimeSpan.FromSeconds(10);
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var context = ContextWithHeadClockStarted(clock, TimeSpan.FromSeconds(4), headTimeout, log);
        var connection = new WriteStallingConnection(writesBeforeStalling: int.MaxValue);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, context);
        connection.Send("PING\r\n");
        await connection.FirstWrite.WaitAsync(TestContext.CancellationToken);
        clock.Advance(TimeSpan.FromDays(1));
        var laterCommandClock = clock.TimerCreated(headTimeout);
        connection.Send("*1\r\n");
        await laterCommandClock.WaitAsync(TestContext.CancellationToken);
        clock.Advance(headTimeout - TimeSpan.FromTicks(1));

        Assert.AreEqual(1, clock.PendingTimerCount);
        Assert.IsFalse(serving.IsCompleted);
        Assert.IsEmpty(log.Notes);

        clock.Advance(TimeSpan.FromTicks(1));
        Assert.AreEqual(0, clock.PendingTimerCount);
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.AreEqual("+PONG\r\n", connection.Written);
        Assert.AreEqual("No complete command within the head timeout; closed with no reply.", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_InfiniteHeadTimeoutOnAHeadClockAlreadyRunning_NeverTimesTheFirstCommandOut()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = ContextWithHeadClockStarted(clock, TimeSpan.FromDays(1), Timeout.InfiniteTimeSpan, log, idleTimeout.Token);
        var connection = Connection(["*1\r\n"], peerHalfCloses: false);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, context);
        clock.Advance(TimeSpan.FromDays(1));

        Assert.AreEqual(0, clock.PendingTimerCount);
        Assert.IsFalse(serving.IsCompleted);
        await idleTimeout.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledBeforeTheFirstCommand_IsNotTakenForAHeadTimeout()
    {
        var log = new RecordingExchangeLog();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = Connection(["*1\r\n"], peerHalfCloses: false);

        var serving = new RedisServer(Anonymous()).ServeAsync(connection, Context(idleTimeout.Token, log: log));
        await idleTimeout.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_ClientClosesWithoutACommand_EndsWithNoBytes()
    {
        var written = await ServeAsync(LoginRequired(), TestContext.CancellationToken);

        Assert.IsEmpty(written);
    }

    [TestMethod]
    public async Task ServeAsync_TlsConnection_PassesItsSessionToThePolicy()
    {
        var policy = LoginRequired();
        var connection = Connection([Command("AUTH", "hunter2")], tlsSession: InMemoryConnection.DefaultUpgradeTlsSession);

        await new RedisServer(policy).ServeAsync(connection, Context(TestContext.CancellationToken));

        Assert.IsTrue(policy.Logins.All(login => login.TlsSession == InMemoryConnection.DefaultUpgradeTlsSession));
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task WriteRefusalAsync_AnyRefusal_IsMaxNumberOfClientsReachedThenClose(ConnectionRefusal refusal)
    {
        var connection = Connection([]);

        await new RedisServer(Anonymous()).WriteRefusalAsync(connection, refusal, TestContext.CancellationToken);

        Assert.AreEqual("-ERR max number of clients reached\r\n", Encoding.Latin1.GetString(connection.WrittenBytes));
        Assert.IsTrue(connection.WritesCompleted);
    }

    // Subscribes the connection to "news" and publishes to it, so the message's write stalls
    // holding the writer's gate.
    private async Task SubscribeThenStallAMessageAsync(RedisServer server, WriteStallingConnection connection, string message)
    {
        connection.Send(Command("SUBSCRIBE", "news"));
        await connection.FirstWrite.WaitAsync(TestContext.CancellationToken);
        await PublishNewsAsync(server, message);
        await connection.WriteStalled.WaitAsync(TestContext.CancellationToken);
    }

    // Publishes on "news" from another connection.
    private Task PublishNewsAsync(RedisServer server, string message) =>
        server.ServeAsync(Connection([Command("PUBLISH", "news", message)]), Context(TestContext.CancellationToken));

    // A context whose first head clock started startedAgo before the clock's present time.
    private ExchangeContext ContextWithHeadClockStarted(
        ManualTimeProvider clock,
        TimeSpan startedAgo,
        TimeSpan headTimeout,
        IExchangeLog log,
        CancellationToken? cancellationToken = null)
    {
        var startTimestamp = clock.GetTimestamp();
        clock.Advance(startedAgo);
        var limits = ExchangeLimits.Default with { HeadTimeout = headTimeout };
        return Context(cancellationToken ?? TestContext.CancellationToken, clock, limits, log) with
        {
            FirstHeadClockStartTimestamp = startTimestamp,
        };
    }

    private static UnitTestRedisAuthenticationPolicy LoginRequired() => new(false);

    private static UnitTestRedisAuthenticationPolicy Anonymous() => new(true);
}
