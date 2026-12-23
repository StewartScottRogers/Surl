using System.Text;
using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Stomp.UnitTests;

/// <summary>
/// What a <c>SEND</c> puts on the bus is written to the bus's files before its <c>RECEIPT</c>, and
/// though the exchange is cancelled (BL-2955).
/// </summary>
public sealed partial class StompServerConnectionTests
{
    private static readonly string BusFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    [TestMethod]
    [DataRow("SEND\ndestination:/topic/news\n\nhello\0", DisplayName = "SEND")]
    [DataRow("BEGIN\ntransaction:t\n\n\0SEND\ndestination:/topic/news\ntransaction:t\n\nhello\0COMMIT\ntransaction:t\n\n\0", DisplayName = "COMMIT")]
    public async Task ServeAsync_ShutdownCancelsTheExchangeAsASendArrives_ARestartHoldsTheMessage(string frames)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var first = await LoadedBusAsync(fileSystem);

        await ServeUntilShutdownAsync(first, frames);

        var second = await LoadedBusAsync(fileSystem);
        Assert.AreEqual("hello", Encoding.UTF8.GetString(second.ReadLog("news", 0, long.MaxValue).Records.Single().Message.Payload.Span));
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownCancelsTheExchangeAsASendToAQueueArrives_ARestartHoldsTheMessage()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var first = await LoadedBusAsync(fileSystem);

        await ServeUntilShutdownAsync(first, "SEND\ndestination:/queue/orders\n\nhello\0");

        var second = await LoadedBusAsync(fileSystem);
        Assert.AreEqual("hello", Encoding.UTF8.GetString(second.Connect().GetFromQueue("orders").Delivery!.Message.Payload.Span));
    }

    [TestMethod]
    public async Task ServeAsync_ACommitRefusedPartway_ARestartHoldsWhatWasPublished()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var first = await LoadedBusAsync(fileSystem, maxTopics: 1);

        await ServeUntilShutdownAsync(
            first,
            "BEGIN\ntransaction:t\n\n\0SEND\ndestination:/topic/news\ntransaction:t\n\nhello\0"
                + "SEND\ndestination:/topic/other\ntransaction:t\n\nno room\0COMMIT\ntransaction:t\n\n\0");

        var second = await LoadedBusAsync(fileSystem);
        Assert.HasCount(1, second.ReadLog("news", 0, long.MaxValue).Records);
    }

    [TestMethod]
    public async Task ServeAsync_SendWhenTheBusFilesCannotBeWritten_IsNotedAndReceipted()
    {
        var bus = await LoadedBusAsync(new InMemoryContentFileSystem(TimeProvider.System, maxTotalBytes: 1));
        var session = await StompTestSession.StartAsync(bus);

        await session.SendAndWaitForReceiptAsync("SEND\ndestination:/topic/news\nreceipt:r\n\nhello\0", "r");
        await session.CloseAsync();

        Assert.IsTrue(session.Log.Notes.Any(note => note.StartsWith("The message bus could not save its files (", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_AQueueMessageDeliveredToAnAutoSubscriber_ARestartFindsTheQueueEmpty()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var first = await LoadedBusAsync(fileSystem);
        await ServeUntilShutdownAsync(first, "SEND\ndestination:/queue/orders\n\nhello\0");
        var session = await StompTestSession.StartAsync(first);

        session.Send("SUBSCRIBE\nid:0\ndestination:/queue/orders\n\n\0");
        await session.WaitForAsync("hello");
        await session.CloseAsync();

        var second = await LoadedBusAsync(fileSystem);
        Assert.IsNull(second.Connect().GetFromQueue("orders").Delivery);
    }

    [TestMethod]
    public async Task ServeAsync_AnAutoMessageTheTransportNeverTook_ARestartStillHoldsIt()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var bus = await LoadedBusAsync(fileSystem);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var session = await StompTestSession.StartAsync(bus, holdWritesAfter: 1, cancellation: shutdown.Token);
        session.Send("SEND\ndestination:/queue/orders\n\nhello\0SUBSCRIBE\nid:0\ndestination:/queue/orders\n\n\0");
        await session.WaitUntilAsync(() => bus.Connect().InspectQueue("orders") is { ReadyMessageCount: 0, ConsumerCount: 1 });

        await shutdown.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(session.EndAsync);

        Assert.AreEqual(1, bus.Connect().InspectQueue("orders").ReadyMessageCount);
        var second = await LoadedBusAsync(fileSystem);
        Assert.AreEqual(1, second.Connect().InspectQueue("orders").ReadyMessageCount);
    }

    [TestMethod]
    public async Task ServeAsync_UnsubscribeBeforeAnAutoMessageIsWritten_ItIsStillWrittenOnceAndRemoved()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var bus = await LoadedBusAsync(fileSystem);
        var session = await StompTestSession.StartAsync(bus, holdWritesAfter: 1);
        session.Send("SEND\ndestination:/queue/orders\n\nhello\0SUBSCRIBE\nid:0\ndestination:/queue/orders\n\n\0");
        await session.WaitUntilAsync(() => bus.Connect().InspectQueue("orders") is { ReadyMessageCount: 0, ConsumerCount: 1 });
        session.Send("UNSUBSCRIBE\nid:0\n\n\0");
        await session.WaitUntilAsync(() => bus.Connect().InspectQueue("orders").ConsumerCount == 0);

        session.Connection.ReleaseHeldWrites();
        await session.WaitForAsync("hello");
        await session.CloseAsync();

        var second = await LoadedBusAsync(fileSystem);
        Assert.AreEqual(0, second.Connect().InspectQueue("orders").ReadyMessageCount);
    }

    [TestMethod]
    public async Task ServeAsync_ADeliveryArrivingAfterAnAutoSubscriptionEnded_IsNotSentAndStaysQueued()
    {
        var bus = NewBus();
        using var blocked = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        bus.Connect().Subscribe("block", _ =>
        {
            blocked.Set();
            release.Wait(TestContext.CancellationToken);
        });
        var session = await StompTestSession.StartAsync(bus, holdWritesAfter: 1);
        session.Send("SUBSCRIBE\nid:0\ndestination:/queue/q\nreceipt:r\n\n\0");
        await session.WaitUntilAsync(() => bus.Connect().InspectQueue("q").ConsumerCount == 1);

        // While another delivery is under way, the queue's waits its turn and UNSUBSCRIBE overtakes it.
        var publishing = Task.Run(() => bus.Publish(new BusMessage("block", "x"u8.ToArray())), TestContext.CancellationToken);
        blocked.Wait(TestContext.CancellationToken);
        session.Send("SEND\ndestination:/queue/q\n\nlate\0UNSUBSCRIBE\nid:0\n\n\0");
        await session.WaitUntilAsync(() => bus.Connect().InspectQueue("q").ConsumerCount == 0);
        release.Set();
        await publishing;

        session.Connection.ReleaseHeldWrites();
        await session.CloseAsync();

        Assert.DoesNotContain("late", session.Answers);
        Assert.AreEqual(1, bus.Connect().InspectQueue("q").ReadyMessageCount);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the client closes")]
    [DataRow(true, DisplayName = "shutdown cancels the exchange")]
    public async Task ServeAsync_EndedWithoutAckOfAQueueMessage_ARestartFindsItRedelivered(bool cancelled)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var first = await LoadedBusAsync(fileSystem);
        await ServeUntilShutdownAsync(first, "SEND\ndestination:/queue/orders\n\nhello\0");
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var session = await StompTestSession.StartAsync(first, cancellation: shutdown.Token);
        session.Send("SUBSCRIBE\nid:0\ndestination:/queue/orders\nack:client\n\n\0");
        await session.WaitForAsync("hello");

        if (cancelled)
        {
            await shutdown.CancelAsync();
            await Assert.ThrowsAsync<OperationCanceledException>(session.EndAsync);
        }
        else
        {
            await session.CloseAsync();
        }

        var second = await LoadedBusAsync(fileSystem);
        Assert.IsTrue(second.Connect().GetFromQueue("orders").Delivery!.Redelivered);
    }

    [TestMethod]
    public async Task ServeAsync_UnsubscribeWithoutAckOfAQueueMessage_ARestartFindsItRedelivered()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var first = await LoadedBusAsync(fileSystem);
        await ServeUntilShutdownAsync(first, "SEND\ndestination:/queue/orders\n\nhello\0");
        var session = await StompTestSession.StartAsync(first);
        session.Send("SUBSCRIBE\nid:0\ndestination:/queue/orders\nack:client\n\n\0");
        await session.WaitForAsync("hello");

        await session.SendAndWaitForReceiptAsync("UNSUBSCRIBE\nid:0\nreceipt:u\n\n\0", "u");

        var second = await LoadedBusAsync(fileSystem);
        Assert.IsTrue(second.Connect().GetFromQueue("orders").Delivery!.Redelivered);
        await session.CloseAsync();
    }
    private async Task<Surl.MessageBus.MessageBus> LoadedBusAsync(InMemoryContentFileSystem fileSystem, int maxTopics = Surl.MessageBus.MessageBus.DefaultMaxTopics)
    {
        var bus = new Surl.MessageBus.MessageBus(TimeProvider.System, maxTopics: maxTopics);
        await bus.LoadAsync(new MessageBusFiles(fileSystem, BusFolderPath), TestContext.CancellationToken);
        return bus;
    }

    private async Task ServeUntilShutdownAsync(Surl.MessageBus.MessageBus bus, string frames)
    {
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new ShutdownAfterLastByteConnection(
            [Encoding.UTF8.GetBytes(StompTestSession.AliceConnect12), Encoding.UTF8.GetBytes(frames)], shutdown);
        var context = new ExchangeContext(
            1,
            new ListenUrl("stomp", "127.0.0.1", 61613).WithBoundPort(61613),
            connection.LocalEndPoint,
            connection.RemoteEndPoint,
            new RecordingExchangeLog(),
            new ManualTimeProvider(),
            shutdown.Token);

        try
        {
            await new StompServer(new UnitTestStompAuthenticationPolicy(), bus).ServeAsync(connection, context);
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }
    }
}
