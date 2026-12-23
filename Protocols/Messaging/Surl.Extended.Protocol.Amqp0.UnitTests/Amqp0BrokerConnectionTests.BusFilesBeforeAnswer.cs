using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0ChannelTestBytes;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0TestBytes;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// The bus's files hold a change before the client is told of it, and what a connection took and did
/// not settle once it has ended (BL-2964).
/// </summary>
public sealed partial class Amqp0BrokerConnectionTests
{
    [TestMethod]
    public async Task QueueDeclareAndDelete_OfADurableQueue_AreInTheBusFilesAsEachAnswerIsWritten()
    {
        var fileSystem = new UnitTestSlowWriteContentFileSystem();
        var broker = NewBroker(await LoadedBusAsync(fileSystem));
        var declareOk = QueueDeclareOk(1, "orders");
        var deleteOk = QueueDeleteOk(1, 0);
        List<MessageBusOutcome> atAnswer = [];

        // The delete is sent only once the declare's answer has been looked at: sent together, the delete may rightly be in
        // the files before the declare's answer is written (BL-2973).
        var declareAnswered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        byte[][] untilDeclare = [ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), ChannelOpen(1), QueueDeclare(1, "orders", DurableQueue)];
        var client = new InMemoryConnection([.. untilDeclare, QueueDelete(1, "orders"), Close()]);
        var connection = new UnitTestObservedWriteConnection(
            new UnitTestGatedConnection(client, untilDeclare.Sum(chunk => chunk.Length), declareAnswered.Task),
            async bytes =>
            {
                if (bytes.Span.SequenceEqual(declareOk) || bytes.Span.SequenceEqual(deleteOk))
                {
                    var restarted = await LoadedBusAsync(fileSystem);
                    atAnswer.Add(restarted.Connect("alice").InspectQueue("orders").Outcome);
                    declareAnswered.TrySetResult();
                }
            });

        await broker.ServeAsync(connection, Context(new RecordingExchangeLog()));

        CollectionAssert.AreEqual(new[] { MessageBusOutcome.Succeeded, MessageBusOutcome.UnknownQueue }, atAnswer);
    }

    [TestMethod]
    public async Task Publish_EndingTheConnectionWithResourceError_LeavesWhatTheOtherQueueTookInTheBusFiles()
    {
        var fileSystem = new UnitTestSlowWriteContentFileSystem();
        var bus = new MessageBus.MessageBus(new ManualTimeProvider(), maxMessagesPerQueue: 1);
        await bus.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        var persistent = Concat(ContentHeader(1, 5, 0x1000, [2]), Body(1, "hello"));

        var written = await ServeAsync(
            NewBroker(bus),
            QueueDeclare(1, "other", DurableQueue),
            QueueDeclare(1, "full", DurableQueue),
            QueueBind(1, "other", "amq.fanout", string.Empty),
            QueueBind(1, "full", "amq.fanout", string.Empty),
            PublishText(1, string.Empty, "full", "first"),
            Publish(1, "amq.fanout", string.Empty),
            persistent);
        var restarted = await LoadedBusAsync(fileSystem);

        Assert.Contains("RESOURCE_ERROR - queue full", System.Text.Encoding.ASCII.GetString(written));
        Assert.AreEqual(1, ReadyCount(restarted, "other"));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "basic.get")]
    [DataRow(false, DisplayName = "basic.consume")]
    public async Task ServeAsync_EndedWithADurableMessageUnacknowledged_ARestartFindsItRedelivered(bool get)
    {
        var fileSystem = new UnitTestSlowWriteContentFileSystem();
        var broker = NewBroker(await LoadedBusAsync(fileSystem));
        await ServeAsync(broker, QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"));

        await ServeAsync(broker, get ? Get(1, "orders") : Consume(1, "orders", "c1"));

        Assert.IsTrue(await StoredRedeliveredAsync(fileSystem));
    }

    // A publish made on the bus itself saves nothing, so only the connection's end can write what it delivered.
    [TestMethod]
    public async Task ServeAsync_EndedWithADeliveryNothingSaved_ARestartFindsItRedelivered()
    {
        var fileSystem = new UnitTestSlowWriteContentFileSystem();
        var bus = await LoadedBusAsync(fileSystem);
        var broker = NewBroker(bus);
        await ServeAsync(broker, QueueDeclare(1, "orders", DurableQueue));
        var (consuming, release, consumed) = ServeGated(broker, Consume(1, "orders", "c1"));
        await UntilWrittenAsync(consuming, "c1");

        bus.PublishToQueue("orders", new BusMessage("orders", "hello"u8.ToArray()), "alice");
        await UntilWrittenAsync(consuming, "hello");
        release.SetResult();
        await consumed;

        Assert.IsTrue(await StoredRedeliveredAsync(fileSystem));
    }

    private async Task<bool> StoredRedeliveredAsync(UnitTestSlowWriteContentFileSystem fileSystem)
    {
        var restarted = await LoadedBusAsync(fileSystem);
        return restarted.Connect("alice").GetFromQueue("orders").Delivery?.Redelivered ?? false;
    }
}
