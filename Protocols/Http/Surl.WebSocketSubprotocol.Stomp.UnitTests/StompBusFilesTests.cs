using System.Text;
using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// What a <c>SEND</c> puts on the bus is written to the bus's files before its <c>RECEIPT</c>,
/// whether or not the exchange's token is cancelled (BL-2955).
/// </summary>
[TestClass]
public sealed class StompBusFilesTests
{
    private static readonly string BusFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReceiveMessageAsync_ASendWhoseReceiptCannotBeSent_ARestartHoldsTheMessage()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        using var session = new StompSessionHarness(bus: await LoadedBusAsync(fileSystem));
        await session.ConnectAsync(TestContext.CancellationToken);
        session.Sender.FailSendsWith = new OperationCanceledException();

        try
        {
            await session.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/topic/news\nreceipt:r", "hello"), new CancellationToken(canceled: true));
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }

        var second = await LoadedBusAsync(fileSystem);
        Assert.AreEqual("hello", Encoding.UTF8.GetString(second.ReadLog("news", 0, long.MaxValue).Records.Single().Message.Payload.Span));
    }

    [TestMethod]
    public async Task ReceiveMessageAsync_ACommitRefusedPartway_ARestartHoldsWhatWasPublished()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        using var session = new StompSessionHarness(bus: await LoadedBusAsync(fileSystem, maxTopics: 1));
        await session.ConnectAsync(TestContext.CancellationToken);

        await session.ReceiveFrameAsync("BEGIN", "transaction:t", TestContext.CancellationToken);
        await session.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/topic/news\ntransaction:t", "hello"), TestContext.CancellationToken);
        await session.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/topic/other\ntransaction:t", "no room"), TestContext.CancellationToken);
        await session.ReceiveFrameAsync("COMMIT", "transaction:t", TestContext.CancellationToken);

        var second = await LoadedBusAsync(fileSystem);
        Assert.HasCount(1, second.ReadLog("news", 0, long.MaxValue).Records);
    }

    [TestMethod]
    public async Task ReceiveMessageAsync_ASendWhenTheBusFilesCannotBeWritten_IsNotedAndReceipted()
    {
        var log = new RecordingExchangeLog();
        using var session = new StompSessionHarness(bus: await LoadedBusAsync(new InMemoryContentFileSystem(TimeProvider.System, maxTotalBytes: 1)), log: log);
        await session.ConnectAsync(TestContext.CancellationToken);

        await session.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/topic/news\nreceipt:r", "hello"), TestContext.CancellationToken);

        Assert.Contains("receipt-id:r", session.Sender.Sent.Single());
        Assert.IsTrue(log.Notes.Any(note => note.StartsWith("The message bus could not save its files (", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ReceiveMessageAsync_AQueueMessageDeliveredToAnAutoSubscriber_ARestartFindsTheQueueEmpty()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var harness = new StompSessionHarness(bus: await LoadedBusAsync(fileSystem));
        await harness.ConnectAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/queue/jobs", "a"), TestContext.CancellationToken);

        await harness.ReceiveFrameAsync("SUBSCRIBE", "id:s\ndestination:/queue/jobs\nack:auto", TestContext.CancellationToken);
        await harness.Sender.WaitForSentAsync(1, TestContext.CancellationToken);
        harness.Dispose();
        await ((StompSession)harness.Session).Pump.WaitAsync(TestContext.CancellationToken);

        Assert.AreEqual(0, ReadyIn(await LoadedBusAsync(fileSystem)));
    }

    [TestMethod]
    public async Task ReceiveMessageAsync_AnAutoDeliveryNotYetSent_IsStillInTheBusFiles()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        using var harness = await SubscribedWithASendHeldAsync(await LoadedBusAsync(fileSystem));

        // Another frame's save, while the delivery is under way.
        await harness.Bus.SaveChangesAsync(TestContext.CancellationToken);

        Assert.AreEqual(1, ReadyIn(await LoadedBusAsync(fileSystem)));
        harness.Sender.ReleaseHeldSend();
    }

    [TestMethod]
    public async Task Dispose_WhileAnAutoDeliveryIsBeingSent_ItIsRemovedOnceSent()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var harness = await SubscribedWithASendHeldAsync(await LoadedBusAsync(fileSystem));

        harness.Dispose();
        harness.Sender.ReleaseHeldSend();
        await ((StompSession)harness.Session).Pump.WaitAsync(TestContext.CancellationToken);

        Assert.AreEqual(0, ReadyIn(harness.Bus));
        Assert.AreEqual(0, ReadyIn(await LoadedBusAsync(fileSystem)));
    }

    [TestMethod]
    public async Task Dispose_WhileAnAutoDeliveryFailsToBeSent_ItStaysOnTheQueue()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var harness = await SubscribedWithASendHeldAsync(await LoadedBusAsync(fileSystem));

        harness.Dispose();
        harness.Sender.FailHeldSend(new IOException("The connection was lost"));
        await ((StompSession)harness.Session).Pump.WaitAsync(TestContext.CancellationToken);

        Assert.AreEqual(1, ReadyIn(harness.Bus));
        Assert.AreEqual(1, ReadyIn(await LoadedBusAsync(fileSystem)));
    }

    [TestMethod]
    public async Task ReceiveMessageAsync_ADeliveryAfterTheSessionDecidedTheClose_StaysOnTheQueue()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var harness = new StompSessionHarness(bus: await LoadedBusAsync(fileSystem));
        await harness.ConnectAsync(TestContext.CancellationToken);
        await harness.ReceiveFrameAsync("SUBSCRIBE", "id:s\ndestination:/queue/jobs", TestContext.CancellationToken);
        await harness.ReceiveFrameAsync("DISCONNECT", string.Empty, TestContext.CancellationToken);

        await harness.ReceiveFrameAsync("SEND", "destination:/queue/jobs", TestContext.CancellationToken);
        harness.Dispose();
        await ((StompSession)harness.Session).Pump.WaitAsync(TestContext.CancellationToken);

        Assert.IsEmpty(harness.Sender.Sent);
        Assert.IsFalse(harness.SubprotocolEvents.Any(sent => sent.Phase == WebSocketSubprotocolPhase.SentMessage && sent.MessageType == "MESSAGE"));
        Assert.AreEqual(1, ReadyIn(await LoadedBusAsync(fileSystem)));
    }

    // BL-3004: the exchange can decide a close (the client's CLOSE) under a delivery; the message was not sent, so it is kept.
    [TestMethod]
    public async Task AutoDelivery_NotTakenWholeBecauseACloseWasDecided_StaysOnTheQueueAndIsNotPublishedAsSent()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var harness = await SubscribedWithASendHeldAsync(await LoadedBusAsync(fileSystem));

        harness.Sender.Close(1000, string.Empty);
        harness.Sender.ReleaseHeldSend();
        await harness.EndAsync();
        await ((StompSession)harness.Session).Pump.WaitAsync(TestContext.CancellationToken);

        Assert.IsFalse(harness.SubprotocolEvents.Any(sent => sent.Phase == WebSocketSubprotocolPhase.SentMessage && sent.MessageType == "MESSAGE"));
        Assert.AreEqual(1, ReadyIn(harness.Bus));
        Assert.AreEqual(1, ReadyIn(await LoadedBusAsync(fileSystem)));
    }

    [TestMethod]
    public async Task Dispose_AsAnAutoDeliveryIsAboutToBeSent_ItIsNotSentAndStaysOnTheQueue()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var harness = new StompSessionHarness(bus: await LoadedBusAsync(fileSystem));
        await harness.ConnectAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/queue/jobs", "a"), TestContext.CancellationToken);
        harness.Random.BeforeNext = harness.Dispose;

        await harness.ReceiveFrameAsync("SUBSCRIBE", "id:s\ndestination:/queue/jobs", TestContext.CancellationToken);
        await ((StompSession)harness.Session).Pump.WaitAsync(TestContext.CancellationToken);

        Assert.IsEmpty(harness.Sender.Sent);
        Assert.AreEqual(1, ReadyIn(await LoadedBusAsync(fileSystem)));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the connection is lost")]
    [DataRow(true, DisplayName = "after DISCONNECT")]
    public async Task End_WithADeliveryNotAcknowledged_ARestartFindsItRedelivered(bool disconnects)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var harness = await SubscribedInClientModeAsync(await LoadedBusAsync(fileSystem));
        if (disconnects)
        {
            await harness.ReceiveFrameAsync("DISCONNECT", string.Empty, TestContext.CancellationToken);
        }

        await harness.EndAsync();

        Assert.IsTrue(await RedeliveredAsync(await LoadedBusAsync(fileSystem)));
    }

    [TestMethod]
    public async Task ReceiveMessageAsync_AnUnsubscribeThatPutsAMessageBack_ARestartFindsItRedelivered()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        using var harness = await SubscribedInClientModeAsync(await LoadedBusAsync(fileSystem));

        await harness.ReceiveFrameAsync("UNSUBSCRIBE", "id:s", TestContext.CancellationToken);

        Assert.IsTrue(await RedeliveredAsync(await LoadedBusAsync(fileSystem)));
    }

    [TestMethod]
    public async Task End_WhileAnAutoDeliveryFailsToBeSent_CompletesOnceTheRedeliveredMarkIsStored()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var harness = await SubscribedWithASendHeldAsync(await LoadedBusAsync(fileSystem));

        var ending = harness.EndAsync();
        Assert.IsFalse(ending.IsCompleted);
        harness.Sender.FailHeldSend(new IOException("The connection was lost"));
        await ending.WaitAsync(TestContext.CancellationToken);

        Assert.IsTrue(await RedeliveredAsync(await LoadedBusAsync(fileSystem)));
    }

    [TestMethod]
    public async Task End_WhenTheBusFilesCannotBeWritten_IsNoted()
    {
        var log = new RecordingExchangeLog();
        var harness = new StompSessionHarness(bus: await LoadedBusAsync(new InMemoryContentFileSystem(TimeProvider.System, maxTotalBytes: 1)), log: log);
        await harness.ConnectAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/queue/jobs", "a"), TestContext.CancellationToken);
        var notedBefore = log.Notes.Count;

        await harness.EndAsync();

        Assert.IsTrue(log.Notes.Skip(notedBefore).Any(note => note.StartsWith("The message bus could not save its files (", StringComparison.Ordinal)));
    }

    // A session subscribed with ack:client to a queue holding one durable message, which it has been sent.
    private async Task<StompSessionHarness> SubscribedInClientModeAsync(MessageBusStore bus)
    {
        var harness = new StompSessionHarness(bus: bus);
        await harness.ConnectAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/queue/jobs\npersistent:true", "a"), TestContext.CancellationToken);
        await harness.ReceiveFrameAsync("SUBSCRIBE", "id:s\ndestination:/queue/jobs\nack:client", TestContext.CancellationToken);
        await harness.Sender.WaitForSentAsync(1, TestContext.CancellationToken);
        return harness;
    }

    private async Task<bool> RedeliveredAsync(MessageBusStore bus)
    {
        var delivered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bus.Connect(null).Consume("jobs", delivery => delivered.TrySetResult(delivery.Redelivered)).Consumer!.Start();
        return await delivered.Task.WaitAsync(TestContext.CancellationToken);
    }

    // A session subscribed with ack:auto to a queue holding one message, whose MESSAGE is being sent.
    private async Task<StompSessionHarness> SubscribedWithASendHeldAsync(MessageBusStore bus)
    {
        var harness = new StompSessionHarness(bus: bus);
        await harness.ConnectAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/queue/jobs", "a"), TestContext.CancellationToken);
        harness.Sender.HoldNextSend();
        await harness.ReceiveFrameAsync("SUBSCRIBE", "id:s\ndestination:/queue/jobs", TestContext.CancellationToken);
        await harness.Sender.SendHeldAsync().WaitAsync(TestContext.CancellationToken);
        return harness;
    }

    private static int ReadyIn(MessageBusStore bus) => bus.Connect(null).InspectQueue("jobs").ReadyMessageCount;

    private async Task<MessageBusStore> LoadedBusAsync(InMemoryContentFileSystem fileSystem, int maxTopics = MessageBusStore.DefaultMaxTopics)
    {
        var bus = new MessageBusStore(TimeProvider.System, maxTopics: maxTopics);
        await bus.LoadAsync(new MessageBusFiles(fileSystem, BusFolderPath), TestContext.CancellationToken);
        return bus;
    }
}
