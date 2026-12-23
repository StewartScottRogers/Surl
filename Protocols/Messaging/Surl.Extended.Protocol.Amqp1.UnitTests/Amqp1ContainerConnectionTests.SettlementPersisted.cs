using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// What a client receiver's settlement changes in a durable queue is written to the bus's files, so a
/// restart does not deliver a settled message again (BL-2961).
/// </summary>
public sealed partial class Amqp1ContainerConnectionTests
{
    private const byte PreSettled = 1;

    private static readonly string SettlementBusFolder = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    [TestMethod]
    public async Task ServeAsync_PreSettledDeliveryOfADurableMessage_ARestartFindsTheQueueEmpty()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await BusWithOneStoredMessageAsync(fileSystem);

        var (written, _) = await ServeOnBusAsync(bus, ReceiveFrames(senderSettleMode: PreSettled));

        Assert.HasCount(1, Transfers(written));
        Assert.AreEqual(0, await StoredCountAsync(fileSystem, "orders"));
    }

    [TestMethod]
    [DataRow(Amqp1Descriptor.Accepted, true, DisplayName = "accepted, settled")]
    [DataRow(Amqp1Descriptor.Accepted, false, DisplayName = "accepted, not yet settled")]
    [DataRow(Amqp1Descriptor.Rejected, true, DisplayName = "rejected")]
    public async Task ServeAsync_DispositionThatRemovesADurableMessage_ARestartFindsTheQueueEmpty(ulong outcome, bool settled)
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await BusWithOneStoredMessageAsync(fileSystem);

        await ServeOnBusAsync(bus, ReceiveFrames(more: BusFrame(new Amqp1Disposition(true, 0) { Settled = settled, State = State(outcome) })));

        Assert.AreEqual(0, await StoredCountAsync(fileSystem, "orders"));
    }

    [TestMethod]
    [DataRow(Amqp1Descriptor.Released, DisplayName = "released")]
    [DataRow(Amqp1Descriptor.Modified, DisplayName = "modified")]
    [DataRow(null, DisplayName = "settled with no outcome")]
    public async Task ServeAsync_DispositionThatPutsADurableMessageBack_ARestartHoldsItRedelivered(ulong? outcome)
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await BusWithOneStoredMessageAsync(fileSystem);
        var state = outcome is { } descriptor ? State(descriptor) : null;

        // The second flow gives no more credit, so what goes back stays in the queue.
        await ServeOnBusAsync(bus, ReceiveFrames(more: BusFrame(new Amqp1Disposition(true, 0) { Settled = true, State = state })));

        var restarted = await LoadedSettlementBusAsync(fileSystem);
        Assert.IsTrue(restarted.Connect().GetFromQueue("orders").Delivery!.Redelivered);
    }

    [TestMethod]
    public async Task ServeAsync_AcceptedUnderRcvSettleModeSecond_IsStoredBeforeTheContainerSettles()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await BusWithOneStoredMessageAsync(fileSystem);
        var frames = ReceiveFrames(more: BusFrame(new Amqp1Disposition(true, 0) { State = Amqp1DeliveryState.Accepted }));
        frames[2] = BusFrame(ReceiverAttach(0, "orders") with { ReceiverSettleMode = 1 });

        var storedAtSettlement = await StoredCountsAtContainerDispositionsAsync(bus, fileSystem, frames);

        CollectionAssert.AreEqual(new[] { 0 }, storedAtSettlement);
    }

    [TestMethod]
    public async Task ServeAsync_CommitOfAnAcceptedOutcomeUnderRcvSettleModeSecond_IsStoredBeforeTheContainerSettles()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await BusWithOneStoredMessageAsync(fileSystem);
        var frames = AcquisitionFrames(
            "orders",
            receiverSettleMode: 1,
            more: [RetireInTransaction(0, Amqp1DeliveryState.Accepted), Control(0, 1, DischargeCommitHex)]);

        var storedAtSettlement = await StoredCountsAtContainerDispositionsAsync(bus, fileSystem, frames);

        // The declare's and the discharge's dispositions are the container as receiver, so only the delivery's is counted.
        CollectionAssert.AreEqual(new[] { 0 }, storedAtSettlement);
    }

    [TestMethod]
    public async Task ServeAsync_PreSettledDeliveryOfSeveralFrames_StaysStoredUntilTheLastOneIsTaken()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await BusWithOneStoredMessageAsync(fileSystem, new string('x', 1000));
        var frames = ReceiveFrames(senderSettleMode: PreSettled);
        frames[0] = Amqp1Frame.Carrying(0, new Amqp1Open("client") { MaxFrameSize = 512 }).Encode();
        List<int> storedAtTransfers = [];
        var connection = new SnapshottingWritesConnection(
            new InMemoryConnection(frames.Select(frame => (ReadOnlyMemory<byte>)frame)),
            async bytes =>
            {
                if ((await ReadWrittenWithPayloadsAsync(bytes.ToArray())).Single().Performative is Amqp1Transfer)
                {
                    storedAtTransfers.Add(await StoredCountAsync(fileSystem, "orders"));
                }
            });

        await new Amqp1ContainerConnection(connection, Context(new RecordingExchangeLog(), TestContext.CancellationToken), Options(), bus, "alice").ServeAsync();

        CollectionAssert.AreEqual(new[] { 1, 1, 1 }, storedAtTransfers);
        Assert.AreEqual(0, await StoredCountAsync(fileSystem, "orders"));
    }

    [TestMethod]
    [DataRow("detach", DisplayName = "the link ends")]
    [DataRow("end", DisplayName = "the session ends")]
    [DataRow("close", DisplayName = "the connection ends")]
    public async Task ServeAsync_PreSettledDeliveryStillBeingWrittenWhen_ARestartStillHoldsIt(string ending)
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await BusWithOneStoredMessageAsync(fileSystem, new string('x', 1000));
        Amqp1Performative ends = ending switch
        {
            "detach" => new Amqp1Detach(0) { Closed = true },
            "end" => new Amqp1End(),
            _ => new Amqp1Close(),
        };

        // A window of one transfer lets only the first of the delivery's frames be written.
        var (written, _) = await ServeOnBusAsync(
            bus,
            Amqp1Frame.Carrying(0, new Amqp1Open("client") { MaxFrameSize = 512 }).Encode(),
            BusFrame(new Amqp1Begin(0, 1, 100)),
            BusFrame(ReceiverAttach(0, "orders", PreSettled)),
            BusFrame(Credit(0, deliveryCount: 0, credit: 5) with { IncomingWindow = 1 }),
            BusFrame(ends));

        Assert.HasCount(1, Transfers(written));
        Assert.AreEqual(1, await StoredCountAsync(fileSystem, "orders"));
        Assert.AreEqual(1, bus.Connect().InspectQueue("orders").ReadyMessageCount);
    }

    [TestMethod]
    public async Task ServeAsync_SubscriptionMessageItsSelectorRefuses_ARestartFindsTheSubscriptionEmpty()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await LoadedSettlementBusAsync(fileSystem);
        var attach = BusFrame(DurableAttach(0, "/topic/news", "never", filters: SelectorFilter("color = 'red'")));
        await ServeOnBusAsync(bus, Open(), Begin(), attach, BusFrame(new Amqp1Detach(0)));
        bus.Publish(new BusMessage("news", "no color"u8.ToArray()));
        await bus.SaveChangesAsync(TestContext.CancellationToken);
        Assert.AreEqual(1, await StoredCountAsync(fileSystem, DurableQueue));

        var (written, _) = await ServeOnBusAsync(bus, Open(), Begin(), attach, BusFrame(Credit(0, deliveryCount: 0, credit: 10)));

        Assert.IsEmpty(Transfers(written));
        Assert.AreEqual(0, await StoredCountAsync(fileSystem, DurableQueue));
    }

    [TestMethod]
    public async Task ServeAsync_RemovalTheBusCannotSave_IsNotedAndServingGoesOn()
    {
        var bus = Bus();
        await bus.LoadAsync(new MessageBusFiles(new UnitTestUnwritableContentFileSystem(), "/data/.surl"), TestContext.CancellationToken);
        Enqueue(bus, "orders", "first", "second");

        var (written, log) = await ServeOnBusAsync(bus, ReceiveFrames(senderSettleMode: PreSettled, credit: 2));

        Assert.HasCount(2, Transfers(written));
        CollectionAssert.Contains(log.Notes.ToList(), "The message bus could not save its files; the change is held in memory.");
    }

    private static byte[][] ReceiveFrames(byte senderSettleMode = 0, uint credit = 1, params byte[][] more) =>
    [
        Open(),
        Begin(),
        BusFrame(ReceiverAttach(0, "orders", senderSettleMode)),
        BusFrame(Credit(0, deliveryCount: 0, credit: credit)),
        .. more,
    ];

    private async Task<MessageBus.MessageBus> LoadedSettlementBusAsync(InMemoryContentFileSystem fileSystem)
    {
        var bus = Bus();
        await bus.LoadAsync(new MessageBusFiles(fileSystem, SettlementBusFolder), TestContext.CancellationToken);
        return bus;
    }

    private async Task<MessageBus.MessageBus> BusWithOneStoredMessageAsync(InMemoryContentFileSystem fileSystem, string body = "hello")
    {
        var bus = await LoadedSettlementBusAsync(fileSystem);
        Enqueue(bus, "orders", body);
        await bus.SaveChangesAsync(TestContext.CancellationToken);
        return bus;
    }

    // How many messages of the queue a restart over the files as they are now would hold.
    private async Task<int> StoredCountAsync(InMemoryContentFileSystem fileSystem, string queue) =>
        (await LoadedSettlementBusAsync(fileSystem)).Connect("alice").InspectQueue(queue).ReadyMessageCount;

    // The stored count of queue "orders" as each disposition the container writes as sender is handed to the transport.
    private async Task<List<int>> StoredCountsAtContainerDispositionsAsync(MessageBus.MessageBus bus, InMemoryContentFileSystem fileSystem, byte[][] frames)
    {
        List<int> stored = [];
        var connection = new SnapshottingWritesConnection(
            new InMemoryConnection(frames.Select(frame => (ReadOnlyMemory<byte>)frame)),
            async bytes =>
            {
                if ((await ReadWrittenWithPayloadsAsync(bytes.ToArray())).Single().Performative is Amqp1Disposition { IsReceiver: false })
                {
                    stored.Add(await StoredCountAsync(fileSystem, "orders"));
                }
            });

        await new Amqp1ContainerConnection(connection, Context(new RecordingExchangeLog(), TestContext.CancellationToken), Options(), bus, "alice").ServeAsync();
        return stored;
    }
}
