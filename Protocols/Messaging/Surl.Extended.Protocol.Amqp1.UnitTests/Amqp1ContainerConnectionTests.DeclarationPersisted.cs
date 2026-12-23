using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// The queues an attach declares, the subscriptions a detach or a replacement deletes, and the
/// redelivered mark the end of a link, session or connection leaves, are written to the bus's files,
/// so a restart finds them as the client left them (BL-2963).
/// </summary>
public sealed partial class Amqp1ContainerConnectionTests
{
    [TestMethod]
    public async Task ServeAsync_DurableSubscriptionAttachedThenClosed_ARestartFindsItsQueueThenNone()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var attach = BusFrame(DurableAttach(0, "/topic/news", "never"));

        await ServeOnBusAsync(await LoadedSettlementBusAsync(fileSystem), Open(), Begin(), attach);

        Assert.AreEqual(MessageBusOutcome.Succeeded, await StoredQueueOutcomeAsync(fileSystem, DurableQueue));

        await ServeOnBusAsync(await LoadedSettlementBusAsync(fileSystem), Open(), Begin(), attach, BusFrame(new Amqp1Detach(0) { Closed = true }));

        Assert.AreEqual(MessageBusOutcome.UnknownQueue, await StoredQueueOutcomeAsync(fileSystem, DurableQueue));
    }

    [TestMethod]
    public async Task ServeAsync_DurableSubscriptionAttachAndClosingDetach_AreStoredBeforeEachIsAnswered()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        List<MessageBusOutcome> atAnswer = [];

        await ServeStoringAtAsync(
            await LoadedSettlementBusAsync(fileSystem),
            performative => performative is Amqp1Attach or Amqp1Detach,
            async () => atAnswer.Add(await StoredQueueOutcomeAsync(fileSystem, DurableQueue)),
            Open(),
            Begin(),
            BusFrame(DurableAttach(0, "/topic/news", "never")),
            BusFrame(new Amqp1Detach(0) { Closed = true }));

        CollectionAssert.AreEqual(new[] { MessageBusOutcome.Succeeded, MessageBusOutcome.UnknownQueue }, atAnswer);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a sender")]
    [DataRow(false, DisplayName = "a receiver")]
    public async Task ServeAsync_AttachThatDeclaresAQueue_IsStoredBeforeItIsAnswered(bool isSender)
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        List<MessageBusOutcome> atAnswer = [];

        await ServeStoringAtAsync(
            await LoadedSettlementBusAsync(fileSystem),
            performative => performative is Amqp1Attach,
            async () => atAnswer.Add(await StoredQueueOutcomeAsync(fileSystem, "orders")),
            Open(),
            Begin(),
            BusFrame(isSender ? SenderAttach(0, "orders") : ReceiverAttach(0, "orders")));

        CollectionAssert.AreEqual(new[] { MessageBusOutcome.Succeeded }, atAnswer);
    }

    [TestMethod]
    public async Task ServeAsync_DurableSubscriptionReplacedByOneThatEndsWithItsSession_ARestartFindsNone()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        await ServeOnBusAsync(await LoadedSettlementBusAsync(fileSystem), Open(), Begin(), BusFrame(DurableAttach(0, "/topic/news", "never")));

        await ServeOnBusAsync(await LoadedSettlementBusAsync(fileSystem), Open(), Begin(), BusFrame(DurableAttach(0, "/topic/news", "session-end")));

        Assert.AreEqual(MessageBusOutcome.UnknownQueue, await StoredQueueOutcomeAsync(fileSystem, DurableQueue));
    }

    [TestMethod]
    [DataRow("detach", DisplayName = "the link detaches")]
    [DataRow("end", DisplayName = "the session ends")]
    [DataRow("close", DisplayName = "the connection closes")]
    [DataRow("flow", DisplayName = "an error ends the session")]
    [DataRow("transfer", DisplayName = "an error detaches the link")]
    public async Task ServeAsync_UnsettledDurableMessageWhenItsLinkEnds_IsStoredRedeliveredBeforeTheAnswer(string ending)
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await BusWithOneStoredMessageAsync(fileSystem);
        var last = ending switch
        {
            "detach" => BusFrame(new Amqp1Detach(0)),
            "end" => BusFrame(new Amqp1End()),
            "close" => BusFrame(new Amqp1Close()),
            "flow" => BusFrame(Credit(7, deliveryCount: 0, credit: 1)),
            _ => Publication(0, 0, "not for a receiver"),
        };
        List<bool> atAnswer = [];

        await ServeStoringAtAsync(
            bus,
            performative => performative is Amqp1Detach or Amqp1End or Amqp1Close,
            async () => atAnswer.Add(await StoredRedeliveredAsync(fileSystem)),
            ReceiveFrames(more: last));

        Assert.IsTrue(atAnswer[0]);
    }

    [TestMethod]
    public async Task ServeAsync_UnsettledDurableMessageWhenTheClientGoesAway_IsStoredRedelivered()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await BusWithOneStoredMessageAsync(fileSystem);

        await ServeOnBusAsync(bus, ReceiveFrames());

        Assert.IsTrue(await StoredRedeliveredAsync(fileSystem));
    }

    [TestMethod]
    public async Task ServeAsync_DeclarationTheBusCannotSave_IsNotedAndTheAttachAnswered()
    {
        var bus = Bus();
        await bus.LoadAsync(new MessageBusFiles(new UnitTestUnwritableContentFileSystem(), "/data/.surl"), TestContext.CancellationToken);

        var (written, log) = await ServeOnBusAsync(bus, Open(), Begin(), BusFrame(SenderAttach(0, "orders")));

        Assert.HasCount(1, written.Select(frame => frame.Performative).OfType<Amqp1Attach>().ToList());
        CollectionAssert.Contains(log.Notes.ToList(), "The message bus could not save its files; the change is held in memory.");
    }

    private async Task<MessageBusOutcome> StoredQueueOutcomeAsync(InMemoryContentFileSystem fileSystem, string queue) =>
        (await LoadedSettlementBusAsync(fileSystem)).Connect("alice").InspectQueue(queue).Outcome;

    // Whether a restart over the files as they are now holds the first message of "orders" marked redelivered.
    private async Task<bool> StoredRedeliveredAsync(InMemoryContentFileSystem fileSystem) =>
        (await LoadedSettlementBusAsync(fileSystem)).Connect("alice").GetFromQueue("orders").Delivery!.Redelivered;

    // Serves the frames, running atWrite before the client is handed each frame isWatched picks.
    private async Task ServeStoringAtAsync(
        MessageBus.MessageBus bus, Func<Amqp1Performative?, bool> isWatched, Func<Task> atWrite, params byte[][] frames)
    {
        var connection = new SnapshottingWritesConnection(
            new InMemoryConnection(frames.Select(frame => (ReadOnlyMemory<byte>)frame)),
            async bytes =>
            {
                if (isWatched((await ReadWrittenWithPayloadsAsync(bytes.ToArray())).Single().Performative))
                {
                    await atWrite();
                }
            });

        await new Amqp1ContainerConnection(connection, Context(new RecordingExchangeLog(), TestContext.CancellationToken), Options(), bus, "alice").ServeAsync();
    }
}
