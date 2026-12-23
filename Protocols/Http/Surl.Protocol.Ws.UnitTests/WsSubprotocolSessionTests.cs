using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using static Surl.Protocol.Ws.ClientFrames;
using static Surl.Protocol.Ws.WsServerHarness;

namespace Surl.Protocol.Ws;

/// <summary>
/// What a chosen subprotocol's session may do through the seam beyond answering a message: close the connection with its own code
/// (ADR-0225 decision 2, RFC 6455 section 7.4), send a message of any size, and be ended with the exchange.
/// </summary>
[TestClass]
public sealed class WsSubprotocolSessionTests
{
    private const string Offer = "Connection: Upgrade\r\nSec-WebSocket-Protocol: sess\r\n";

    private static readonly string Head101Naming = Recorded101Head.Replace("\r\n\r\n", "\r\nSec-WebSocket-Protocol: sess\r\n\r\n", StringComparison.Ordinal);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Session_Close_WritesThatCloseAndStopsAnsweringAndSending()
    {
        WebSocketSendOutcome? outcome = null;
        var subprotocol = new ScriptedSubprotocol(async (context, _) =>
        {
            context.Sender.Close(4401, "Unauthorized");
            context.Sender.Close(4400, "ignored: the first close stands");
            outcome = await context.Sender.SendTextAsync("dropped: a close was decided");
        });

        var (connection, log) = await ServeAsync(subprotocol, [Masked(0x81, "one"), Masked(0x81, "two")]);

        Assert.AreEqual(Head101Naming + "\x88\x0e\x11\x31Unauthorized", Latin1(connection.WrittenBytes));
        Assert.Contains("Closing with 4401: Unauthorized", log.Notes);
        Assert.AreEqual(1, subprotocol.MessagesSeen);
        Assert.IsGreaterThanOrEqualTo(1, subprotocol.DisposedCount);
        Assert.AreEqual(WebSocketSendOutcome.NotTakenWhole, outcome);
    }

    // BL-2962: the client's half-close decides no CLOSE, yet nothing may follow the server's own half-close.
    [TestMethod]
    public async Task Session_SendTextAsync_AsTheServersHalfIsEndedWithNoCloseDecided_IsNotTakenAndWritesNothing()
    {
        var clock = new ManualTimeProvider(Now);
        IWebSocketMessageSender? sender = null;
        Task<WebSocketSendOutcome>? late = null;
        var subprotocol = new ScriptedSubprotocol((_, _) => Task.CompletedTask, context =>
        {
            sender = context.Sender;

            return null;
        });
        var connection = new ControlledClientConnection(writesBeforeStalling: int.MaxValue);
        connection.CompletingWrites = () => late = sender!.SendTextAsync("late");
        connection.Send(RecordedUpgradeRequestWith("Connection: Upgrade\r\n", Offer));
        // The client half-closes, and again for the lingering close.
        connection.Send([]);
        connection.Send([]);

        await WithinTimeout(Server(subprotocol).ServeAsync(connection, Context(new RecordingExchangeLog(), clock, TestContext.CancellationToken)));

        Assert.AreEqual(WebSocketSendOutcome.NotTakenWhole, await late!);
        Assert.AreEqual(Head101Naming, Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Session_SendTextAsync_SplitsAMessagePastTheFrameSizeIntoContinuationFrames()
    {
        WebSocketSendOutcome? outcome = null;
        var subprotocol = new ScriptedSubprotocol(async (context, _) =>
            outcome = await context.Sender.SendTextAsync(new string('x', WebSocketExchange.MaxFramePayloadBytes + 4464)));

        var (connection, _) = await ServeAsync(subprotocol, [Masked(0x81, "go"), Close(1000)]);

        Assert.AreEqual(WebSocketSendOutcome.TakenWhole, outcome);

        var written = Latin1(connection.WrittenBytes)[Head101Naming.Length..];
        Assert.AreEqual('\x01', written[0]);
        Assert.AreEqual('\x7f', written[1]);
        var secondFrame = written[(10 + WebSocketExchange.MaxFramePayloadBytes)..];
        Assert.AreEqual('\x80', secondFrame[0]);
        Assert.AreEqual('\x7e', secondFrame[1]);
        Assert.AreEqual(4464, (secondFrame[2] << 8) | secondFrame[3]);
    }

    [TestMethod]
    public async Task Session_TimerThatClosesWhileTheExchangeWaitsForTheClient_EndsTheWait()
    {
        var clock = new ManualTimeProvider(Now);
        var subprotocol = new ScriptedSubprotocol(
            (_, _) => Task.CompletedTask,
            context => context.TimeProvider.CreateTimer(_ => context.Sender.Close(4408, "Connection initialisation timeout"), null, TimeSpan.FromHours(1), Timeout.InfiniteTimeSpan));
        var connection = new InMemoryConnection([RecordedUpgradeRequestWith("Connection: Upgrade\r\n", Offer)], peerHalfClosesWhenExhausted: false);
        var serving = Server(subprotocol).ServeAsync(connection, Context(new RecordingExchangeLog(), clock, TestContext.CancellationToken));

        await WaitUntilAsync(() => clock.CreatedTimerCount == 2);
        clock.Advance(TimeSpan.FromHours(1));
        await EndLingeringCloseAsync(clock, connection, serving, 3);

        Assert.AreEqual(Head101Naming + "\x88\x23\x11\u0038Connection initialisation timeout", Latin1(connection.WrittenBytes));
        Assert.IsGreaterThanOrEqualTo(1, subprotocol.DisposedCount);
    }

    // BL-2953: the session's wait for the client's first message must find one already received, without yielding first.
    [TestMethod]
    public async Task Session_ConnectionInitReadWithTheRequestHead_IsAcknowledgedBeforeTheServerFirstWaits()
    {
        var clock = new ManualTimeProvider(Now);
        ITimer? initialisationTimer = null;
        var subprotocol = new ScriptedSubprotocol(
            (context, message) =>
            {
                Assert.AreEqual("connection_init", Encoding.UTF8.GetString(message.Payload));
                initialisationTimer!.Dispose();

                return context.Sender.SendTextAsync("connection_ack");
            },
            context => initialisationTimer = context.TimeProvider.CreateTimer(_ => context.Sender.Close(4408, "Connection initialisation timeout"), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan));
        var requestHeadAndInit = RecordedUpgradeRequestWith("Connection: Upgrade\r\n", Offer).Concat(Masked(0x81, "connection_init")).ToArray();
        var connection = new InMemoryConnection([requestHeadAndInit], peerHalfClosesWhenExhausted: false);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var serving = Server(subprotocol).ServeAsync(connection, Context(new RecordingExchangeLog(), clock, exchange.Token) with { ShutdownToken = exchange.Token });

        Assert.AreEqual(Head101Naming + "\x81\x0e" + "connection_ack", Latin1(connection.WrittenBytes));
        Assert.IsFalse(serving.IsCompleted);
        await exchange.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => WithinTimeout(serving));
    }

    [TestMethod]
    public async Task Session_ExchangeThatEndsWithoutAClose_DisposesTheSession()
    {
        var subprotocol = new ScriptedSubprotocol((_, _) => Task.CompletedTask);

        await ServeAsync(subprotocol, []);

        Assert.IsGreaterThanOrEqualTo(1, subprotocol.DisposedCount);
    }

    // BL-2966: a session with something to store at its end is waited for, so a stopping process does not cut it off.
    [TestMethod]
    public async Task Session_ThatStoresSomethingAtItsEnd_IsDisposedAndThenAwaitedBeforeTheExchangeEnds()
    {
        var stored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var subprotocol = new StoringSubprotocol(stored.Task);
        var connection = new InMemoryConnection([RecordedUpgradeRequestWith("Connection: Upgrade\r\n", Offer), Close(1000)]);

        var serving = Server(subprotocol).ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));
        await WithinTimeout(subprotocol.EndStarted);

        Assert.IsFalse(serving.IsCompleted);
        stored.SetResult();
        await WithinTimeout(serving);
    }

    // A subprotocol whose session, once disposed, has something to store that takes until a task completes.
    private sealed class StoringSubprotocol(Task stored) : IWebSocketSubprotocol
    {
        private readonly TaskCompletionSource endStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task EndStarted => endStarted.Task;

        public string Name => "sess";

        public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context) => new Session(this, stored);

        private sealed class Session(StoringSubprotocol owner, Task stored) : IWebSocketSubprotocolSession, IAsyncDisposable
        {
            private bool disposed;

            public Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken) => Task.CompletedTask;

            public string RedactMessage(string text) => text;

            public void Dispose() => disposed = true;

            public async ValueTask DisposeAsync()
            {
                Assert.IsTrue(disposed);
                owner.endStarted.TrySetResult();
                await stored;
            }
        }
    }

    private static WsProtocolServer Server(IWebSocketSubprotocol subprotocol) => new(
        new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions()),
        new AnonymousAuthenticationPolicy(),
        false,
        new WebSocketSubprotocolSet([subprotocol]),
        false);

    private async Task<(InMemoryConnection Connection, RecordingExchangeLog Log)> ServeAsync(IWebSocketSubprotocol subprotocol, byte[][] clientFrames)
    {
        var request = RecordedUpgradeRequestWith("Connection: Upgrade\r\n", Offer);
        var connection = new InMemoryConnection([request, .. clientFrames.Select(frame => new ReadOnlyMemory<byte>(frame))]);
        var log = new RecordingExchangeLog();

        await WithinTimeout(Server(subprotocol).ServeAsync(connection, Context(log, new ManualTimeProvider(Now), TestContext.CancellationToken)));

        return (connection, log);
    }

    // A subprotocol named "sess" whose session runs a test's script on every message.
    private sealed class ScriptedSubprotocol(Func<WebSocketSubprotocolContext, WebSocketMessage, Task> onMessage, Func<WebSocketSubprotocolContext, IDisposable?>? onStart = null) : IWebSocketSubprotocol
    {
        public Func<WebSocketSubprotocolContext, WebSocketMessage, Task> OnMessage { get; } = onMessage;

        public int MessagesSeen { get; private set; }

        public int DisposedCount { get; private set; }

        public string Name => "sess";

        public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context)
        {
            var started = onStart?.Invoke(context);

            return new Session(this, context, started);
        }

        private sealed class Session(ScriptedSubprotocol owner, WebSocketSubprotocolContext context, IDisposable? started) : IWebSocketSubprotocolSession
        {
            public Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken)
            {
                owner.MessagesSeen++;

                return owner.OnMessage(context, message);
            }

            public string RedactMessage(string text) => text;

            public void Dispose()
            {
                started?.Dispose();
                owner.DisposedCount++;
            }
        }
    }
}
