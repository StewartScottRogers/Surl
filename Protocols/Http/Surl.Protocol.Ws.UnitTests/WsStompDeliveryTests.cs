using System.Buffers.Binary;
using System.Text;
using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using Surl.WebSocketSubprotocol.Stomp;
using static Surl.Protocol.Ws.ClientFrames;
using static Surl.Protocol.Ws.WsServerHarness;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.Protocol.Ws;

/// <summary>
/// A <c>v12.stomp</c> <c>ack:auto</c> queue delivery the exchange does not write whole, because the client's <c>CLOSE</c>
/// decided the close first, is not acknowledged: after a restart over the bus's files the message is still queued (BL-2962).
/// </summary>
[TestClass]
public sealed class WsStompDeliveryTests
{
    private const string Offer = "Connection: Upgrade\r\nSec-WebSocket-Protocol: v12.stomp\r\n";

    private static readonly string BusFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AutoDelivery_WaitingBehindAnotherWriteWhenTheClientSendsClose_IsStillQueuedAfterARestart()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var clock = new ManualTimeProvider(Now);
        var deliveryWaiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // The 101 and the CONNECTED are written; the heart-beat then stalls, holding the writes back.
        var connection = new ControlledClientConnection(writesBeforeStalling: 2);
        var subprotocol = new SendWatchingSubprotocol(
            await StompOverAsync(fileSystem, heartBeatMilliseconds: 1000),
            text =>
            {
                if (text.StartsWith("MESSAGE", StringComparison.Ordinal))
                {
                    deliveryWaiting.TrySetResult();
                }
            });
        var serving = Serve(subprotocol, connection, clock);
        connection.Send(StompFrame("CONNECT", "accept-version:1.2\nhost:surl\nheart-beat:0,1000"));
        await WaitUntilAsync(() => connection.WritesStarted == 2);
        connection.Send(StompFrame("SUBSCRIBE", "id:s\ndestination:/queue/jobs"));
        clock.Advance(TimeSpan.FromSeconds(1));
        await WaitUntilAsync(() => connection.WritesStarted == 3);
        connection.Send(StompFrame("SEND", "destination:/queue/jobs", "a"));
        await deliveryWaiting.Task.WaitAsync(ExchangeEndTimeout, TestContext.CancellationToken);

        connection.Send(Close(1000));
        connection.ResumeReading();
        await EndAsync(connection, serving);
        await subprotocol.PumpEndedAsync();

        Assert.DoesNotContain("MESSAGE", Latin1(connection.WrittenBytes));
        Assert.AreEqual(1, await ReadyAfterARestartAsync(fileSystem));
    }

    [TestMethod]
    public async Task AutoDelivery_OfALongMessageWrittenOnlyInPartWhenTheClientSendsClose_IsStillQueuedAfterARestart()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var clock = new ManualTimeProvider(Now);
        // The 101 and the CONNECTED are written; the MESSAGE's first frame then stalls.
        var connection = new ControlledClientConnection(writesBeforeStalling: 2);
        var subprotocol = new SendWatchingSubprotocol(await StompOverAsync(fileSystem, heartBeatMilliseconds: 0), _ => { });
        var serving = Serve(subprotocol, connection, clock);
        connection.Send(StompFrame("CONNECT", "accept-version:1.2\nhost:surl"));
        connection.Send(StompFrame("SEND", "destination:/queue/jobs", new string('a', 2 * WebSocketExchange.MaxFramePayloadBytes)));
        connection.Send(StompFrame("SUBSCRIBE", "id:s\ndestination:/queue/jobs"));
        await WaitUntilAsync(() => connection.WritesStarted == 3);

        connection.Send(Close(1000));
        connection.ResumeReading();
        await EndAsync(connection, serving);
        await subprotocol.PumpEndedAsync();

        // The first frame of the MESSAGE went out, without FIN, then the CLOSE and no continuation.
        var written = Latin1(connection.WrittenBytes);
        Assert.Contains("MESSAGE", written);
        Assert.EndsWith("\x88\x02\x03\u00e8", written);
        Assert.IsLessThan(WebSocketExchange.MaxFramePayloadBytes + 1024, written.Length);
        Assert.AreEqual(1, await ReadyAfterARestartAsync(fileSystem));
    }

    // BL-2966: the connection ends with a delivery not acknowledged, and the redelivered mark is stored before the exchange ends.
    [TestMethod]
    public async Task ClientAckDelivery_NotAcknowledgedWhenTheClientCloses_IsRedeliveredAfterARestart()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var connection = new ControlledClientConnection(writesBeforeStalling: int.MaxValue);
        var serving = Serve(await StompOverAsync(fileSystem, heartBeatMilliseconds: 0), connection, new ManualTimeProvider(Now));
        connection.Send(StompFrame("CONNECT", "accept-version:1.2\nhost:surl"));
        connection.Send(StompFrame("SEND", "destination:/queue/jobs\npersistent:true", "a"));
        connection.Send(StompFrame("SUBSCRIBE", "id:s\ndestination:/queue/jobs\nack:client"));
        await WaitUntilAsync(() => Latin1(connection.WrittenBytes).Contains("MESSAGE", StringComparison.Ordinal));

        connection.Send(Close(1000));
        await EndAsync(connection, serving);

        var redelivered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        (await LoadedBusAsync(fileSystem)).Connect(null).Consume("jobs", delivery => redelivered.TrySetResult(delivery.Redelivered)).Consumer!.Start();
        Assert.IsTrue(await redelivered.Task.WaitAsync(ExchangeEndTimeout, TestContext.CancellationToken));
    }

    // BL-3000: the session is told the listen URL, so what it changes on the bus names the whole exchange.
    [TestMethod]
    public async Task Subprotocol_Chosen_IsStartedWithTheExchangesIdAndListenUrlAsReported()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        WebSocketSubprotocolContext? started = null;
        var subprotocol = new SendWatchingSubprotocol(await StompOverAsync(fileSystem, heartBeatMilliseconds: 0), _ => { })
        {
            Started = context => started = context,
        };
        var connection = new ControlledClientConnection(writesBeforeStalling: int.MaxValue);
        var serving = Serve(subprotocol, connection, new ManualTimeProvider(Now));
        connection.Send(Close(1000));
        await EndAsync(connection, serving);

        var exchange = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken);
        Assert.AreEqual(exchange.ExchangeId, started!.ExchangeId);
        Assert.AreEqual(ReportedListenUrl.Format(exchange.ListenUrl), started.ListenUrl);
    }

    private static byte[] StompFrame(string command, string headers, string body = "") =>
        Masked(0x81, $"{command}\n{headers}\n\n{body}\0");

    private async Task<StompSubprotocol> StompOverAsync(InMemoryContentFileSystem fileSystem, long heartBeatMilliseconds) =>
        new(await LoadedBusAsync(fileSystem), new SequentialIdentifierRandom(), heartBeatMilliseconds);

    private Task Serve(IWebSocketSubprotocol subprotocol, ControlledClientConnection connection, TimeProvider clock)
    {
        var server = new WsProtocolServer(
            new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions()),
            new AnonymousAuthenticationPolicy(),
            false,
            new WebSocketSubprotocolSet([subprotocol]),
            false);
        connection.Send(RecordedUpgradeRequestWith("Connection: Upgrade\r\n", Offer));

        return server.ServeAsync(connection, Context(new RecordingExchangeLog(), clock, TestContext.CancellationToken));
    }

    // The client half-closes, which ends the lingering close.
    private static async Task EndAsync(ControlledClientConnection connection, Task serving)
    {
        connection.Send([]);
        await WithinTimeout(serving);
    }

    private async Task<MessageBusStore> LoadedBusAsync(InMemoryContentFileSystem fileSystem)
    {
        var bus = new MessageBusStore(TimeProvider.System);
        await bus.LoadAsync(new MessageBusFiles(fileSystem, BusFolderPath), TestContext.CancellationToken);

        return bus;
    }

    private async Task<int> ReadyAfterARestartAsync(InMemoryContentFileSystem fileSystem) =>
        (await LoadedBusAsync(fileSystem)).Connect(null).InspectQueue("jobs").ReadyMessageCount;

    private sealed class SequentialIdentifierRandom : IIdentifierRandom
    {
        private ulong next;

        public void NextBytes(Span<byte> destination) => BinaryPrimitives.WriteUInt64LittleEndian(destination, next++);
    }

    // The v12.stomp subprotocol, telling the test each text its session hands to the sender, once the sender has it.
    private sealed class SendWatchingSubprotocol(StompSubprotocol stomp, Action<string> handedToTheSender) : IWebSocketSubprotocol
    {
        private IWebSocketSubprotocolSession? session;

        public string Name => stomp.Name;

        public Action<WebSocketSubprotocolContext>? Started { get; init; }

        public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context)
        {
            Started?.Invoke(context);

            return session = stomp.StartSession(context with { Sender = new WatchingSender(context.Sender, handedToTheSender) });
        }

        // Disposing a session does not wait for the delivery it is making; this does.
        public async Task PumpEndedAsync() => await ((StompSession)session!).Pump.WaitAsync(ExchangeEndTimeout);

        private sealed class WatchingSender(IWebSocketMessageSender sender, Action<string> handedToTheSender) : IWebSocketMessageSender
        {
            public Task<WebSocketSendOutcome> SendTextAsync(string text)
            {
                var sending = sender.SendTextAsync(text);
                handedToTheSender(text);

                return sending;
            }

            public void Close(ushort closeCode, string reason) => sender.Close(closeCode, reason);
        }
    }
}
