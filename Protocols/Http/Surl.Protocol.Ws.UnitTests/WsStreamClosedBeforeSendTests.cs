using System.Net;
using Surl.Content;
using Surl.Hpack;
using Surl.Http2;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using static Surl.Protocol.Ws.ClientFrames;
using static Surl.Protocol.Ws.WsServerHarness;

namespace Surl.Protocol.Ws;

/// <summary>
/// A subprotocol session that sends after the client closed the stream it would write to - HTTP/2's <c>RST_STREAM</c>
/// (RFC 9113 section 5.1), HTTP/3's <c>STOP_SENDING</c> (RFC 9000 section 3.5) - is told the message was not taken
/// whole, and nothing of it follows (BL-2970). The exchange has not yet seen the stream end when the session sends.
/// </summary>
[TestClass]
public sealed class WsStreamClosedBeforeSendTests
{
    // The PING the client sends behind its RST_STREAM: once it is acknowledged, the reset has been processed.
    private static readonly Http2PingFrame PingBehindTheReset = new(false, 2970);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    [DataRow(false, DisplayName = "reset with the client's half open")]
    [DataRow(true, DisplayName = "reset after the client's END_STREAM")]
    public async Task Http2_SendAfterTheClientResetTheStream_IsNotTakenWholeAndNoDataFollows(bool endsItsHalfFirst)
    {
        var connection = default(InMemoryConnection);
        var subprotocol = new SendingSubprotocol(async () => await WaitUntilAsync(() => HasAnswered(connection!, PingBehindTheReset)));
        var client = new Http2TestClient();
        connection = new InMemoryConnection(
        [
            Http2TestClient.Concat(
                Http2TestClient.Start(),
                client.Headers(1, Connect("http"), endStream: false),
                Http2TestClient.Frame(new Http2DataFrame(1, Masked(0x81, "go"), endsItsHalfFirst)),
                Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)),
                Http2TestClient.Frame(PingBehindTheReset)),
        ]);

        await WithinTimeout(Http2Server(subprotocol).ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token)));

        Assert.AreEqual(WebSocketSendOutcome.NotTakenWhole, await subprotocol.Outcome.Task.WaitAsync(ExchangeEndTimeout, Token));
        Assert.IsEmpty(Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2DataFrame>().ToList());
        Assert.IsEmpty(Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2RstStreamFrame>().ToList());
    }

    [TestMethod]
    public async Task Http3_SendAfterTheClientsStopSending_IsNotTakenWholeAndTheSendingTaskDoesNotFault()
    {
        var subprotocol = new SendingSubprotocol(() => Task.CompletedTask) { SendsOnAMessage = false };
        var client = new Http3TestQuicClient();
        var log = new RecordingExchangeLog();
        var clock = new ManualTimeProvider(Now);
        var context = new ExchangeContext(
            1,
            new ListenUrl("https", "127.0.0.1", 18301).WithBoundPort(18301),
            new IPEndPoint(IPAddress.Loopback, 18301),
            new IPEndPoint(IPAddress.Loopback, 50000),
            log,
            clock,
            Token);
        var handler = new WebSocketHttp3ExtendedConnectHandler(
            context,
            new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions()),
            new AnonymousAuthenticationPolicy().StartHttpConnection(null),
            false,
            new WebSocketSubprotocolSet([subprotocol]),
            false);
        _ = client.Serve(new Http3ConnectionServer(new UnreachableRequestHandler(), new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, context), clock, Token);
        await client.OpenAsync(Token);
        client.Send(0, client.Headers(Connect("https").Select(field => (field.Name, field.Value)).ToArray()));
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0, Token);
        // The answer is sent before the session starts, so there is nothing to send with until it has (BL-3230).
        await subprotocol.Started.Task.WaitAsync(ExchangeEndTimeout, Token);
        var sentBefore = client.StreamSent(0).Data.Length;

        client.StopSending(0);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);
        var outcome = await subprotocol.SendAsync().WaitAsync(ExchangeEndTimeout, Token);

        Assert.AreEqual(WebSocketSendOutcome.NotTakenWhole, outcome);
        Assert.AreEqual(sentBefore, client.StreamSent(0).Data.Length);

        // The client's CLOSE: the exchange's own CLOSE and FIN are refused the same way, with no fault.
        client.Send(0, Http3TestQuicClient.Frame(0x00, Close(1000)));
        await subprotocol.Ended.Task.WaitAsync(ExchangeEndTimeout, Token);
        await client.UntilAsync(() => true, Token);
        Assert.IsFalse(log.Notes.Any(note => note.Contains("before its answer was sent", StringComparison.Ordinal) || note.Contains("threw", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Http2_PingTheSessionReadsAfterTheClientResetTheStream_IsNotAnsweredAndNotLoggedAsAnswered()
    {
        var connection = default(InMemoryConnection);
        var subprotocol = new SendingSubprotocol(async () => await WaitUntilAsync(() => HasAnswered(connection!, PingBehindTheReset)));
        var client = new Http2TestClient();
        connection = new InMemoryConnection(
        [
            Http2TestClient.Concat(
                Http2TestClient.Start(),
                client.Headers(1, Connect("http"), endStream: false),
                Http2TestClient.Frame(new Http2DataFrame(1, Masked(0x81, "go"), false)),
                Http2TestClient.Frame(new Http2DataFrame(1, Masked(0x89, "ping"), false)),
                Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)),
                Http2TestClient.Frame(PingBehindTheReset)),
        ]);
        var log = new RecordingExchangeLog();

        await WithinTimeout(Http2Server(subprotocol).ServeAsync(connection, Context(log, new ManualTimeProvider(Now), Token)));

        Assert.IsEmpty(Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2DataFrame>().ToList());
        Assert.IsFalse(log.Notes.Any(note => note.StartsWith("Answered PING", StringComparison.Ordinal)));
    }

    private static WsProtocolServer Http2Server(IWebSocketSubprotocol subprotocol) => new(
        new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions()),
        new AnonymousAuthenticationPolicy(),
        false,
        new WebSocketSubprotocolSet([subprotocol]),
        false,
        true);

    private static bool HasAnswered(InMemoryConnection connection, Http2PingFrame ping) =>
        Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2PingFrame>().Any(frame => frame == ping with { Ack = true });

    private static HpackHeaderField[] Connect(string scheme) =>
    [
        new(":method", "CONNECT"),
        new(":protocol", "websocket"),
        new(":scheme", scheme),
        new(":path", "/"),
        new(":authority", "127.0.0.1:18301"),
        new("sec-websocket-version", "13"),
        new("sec-websocket-protocol", "sender"),
    ];

    // A subprotocol whose session sends one message, on the client's message once ready, or when the test says.
    private sealed class SendingSubprotocol(Func<Task> untilReady) : IWebSocketSubprotocol
    {
        private IWebSocketMessageSender? sender;

        public bool SendsOnAMessage { get; init; } = true;

        public TaskCompletionSource<WebSocketSendOutcome> Outcome { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Name => "sender";

        public Task<WebSocketSendOutcome> SendAsync() => sender!.SendTextAsync("job");

        public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context)
        {
            sender = context.Sender;
            Started.TrySetResult();

            return new Session(this, untilReady);
        }

        private sealed class Session(SendingSubprotocol subprotocol, Func<Task> untilReady) : IWebSocketSubprotocolSession
        {
            public async Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken)
            {
                if (subprotocol.SendsOnAMessage)
                {
                    await untilReady();
                    subprotocol.Outcome.TrySetResult(await subprotocol.SendAsync());
                }
            }

            public string RedactMessage(string text) => text;

            public void Dispose() => subprotocol.Ended.TrySetResult();
        }
    }

    private sealed class UnreachableRequestHandler : IHttp3RequestStreamHandler
    {
        public Task ServeRequestStreamAsync(Http3RequestStream stream, CancellationToken cancellationToken) =>
            throw new AssertFailedException("An extended CONNECT must not reach the request-stream handler.");
    }
}
