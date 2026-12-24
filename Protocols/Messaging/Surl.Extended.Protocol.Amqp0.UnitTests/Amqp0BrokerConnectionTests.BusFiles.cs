using System.Text;
using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0ChannelTestBytes;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0TestBytes;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>A durable queue's changes are saved to the bus's files (ADR-0112 decision 6; BL-967).</summary>
public sealed partial class Amqp0BrokerConnectionTests
{
    private const byte DurableQueue = 2;

    [TestMethod]
    public async Task Publish_ToADurableQueue_IsHeldByASecondBusLoadedFromTheSameFiles()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var first = NewBus();
        await first.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);

        await ServeAsync(NewBroker(first), QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"));
        var second = NewBus();
        await second.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);

        Assert.AreEqual(1, ReadyCount(second, "orders"));
    }

    [TestMethod]
    public async Task Publish_WhenTheBusFilesCannotBeWritten_IsNotedAndTheConnectionGoesOn()
    {
        var fileSystem = new UnitTestFailingContentFileSystem();
        var bus = NewBus();
        await bus.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        fileSystem.FailWrite = true;
        fileSystem.FailDelete = true;

        var (written, log) = await ServeLoggedAsync(
            NewBroker(bus), DefaultTuneOk, QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"), QueueDeclare(1, "after"));

        AssertAnswered(written, QueueDeclareOk(1, "orders"), QueueDeclareOk(1, "after"));
        Assert.DoesNotContain("The write failed", Encoding.ASCII.GetString(written));
        Assert.DoesNotContain("The delete failed", Encoding.ASCII.GetString(written));
        Assert.IsTrue(log.Notes.Any(note => note.StartsWith("The message bus could not save its files (", StringComparison.Ordinal)));
        Assert.AreEqual(1, ReadyCount(bus, "orders"));
    }

    private const byte NoAckConsume = 2;

    [TestMethod]
    public async Task Consume_NoAckDeliveryOfWhatAnotherConnectionGaveBack_IsNotInTheQueueAfterARestart()
    {
        var fileSystem = new UnitTestDeleteSignallingContentFileSystem();
        var broker = NewBroker(await LoadedBusAsync(fileSystem));
        await ServeAsync(broker, QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"));
        var (holding, releaseHolder, held) = ServeGated(broker, Get(1, "orders"));
        await UntilWrittenAsync(holding, "hello");
        var (consuming, releaseConsumer, consumed) = ServeGated(broker, Consume(1, "orders", "c1", NoAckConsume));
        await UntilWrittenAsync(consuming, "c1");

        // The holder ends unacknowledged, so the message goes to the consumer, which sends nothing more.
        releaseHolder.SetResult();
        await held;
        await UntilWrittenAsync(consuming, "hello");

        // Files are not loaded while the broker may be saving them: the message's file is deleted last, after the queue index.
        await fileSystem.FileDeleted.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        Assert.AreEqual(0, ReadyCount(await LoadedBusAsync(fileSystem), "orders"));
        releaseConsumer.SetResult();
        await consumed;
    }

    [TestMethod]
    public async Task Consume_NoAckDurableDeliveryThenChannelClose_IsNotInTheQueueAfterARestart()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await LoadedBusAsync(fileSystem);

        await ServeAsync(
            NewBroker(bus), QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"), Consume(1, "orders", "c1", NoAckConsume), ChannelClose(1));

        Assert.AreEqual(0, ReadyCount(bus, "orders"));
        Assert.AreEqual(0, ReadyCount(await LoadedBusAsync(fileSystem), "orders"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Consume_NoAckDeliveryHeldByChannelFlowAndNeverWritten_StaysInItsQueue(bool cancelFirst)
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await LoadedBusAsync(fileSystem);
        byte[][] cancel = cancelFirst ? [Cancel(1, "c1")] : [];

        var written = await ServeAsync(
            NewBroker(bus),
            [QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"), Flow(1, false), Consume(1, "orders", "c1", NoAckConsume), .. cancel, ChannelClose(1)]);

        Assert.DoesNotContain("hello", Encoding.ASCII.GetString(written));
        Assert.AreEqual(1, ReadyCount(bus, "orders"));
        Assert.AreEqual(1, ReadyCount(await LoadedBusAsync(fileSystem), "orders"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task NoAckDelivery_WhoseWriteFails_StaysInItsQueue(bool get)
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await LoadedBusAsync(fileSystem);
        var broker = NewBroker(bus);
        await ServeAsync(broker, QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"));
        var take = get ? Get(1, "orders", noAck: true) : Consume(1, "orders", "c1", NoAckConsume);
        byte[][] script = [ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), ChannelOpen(1), take, Close()];
        var connection = new UnitTestRefusingWriteConnection(new InMemoryConnection(script.Select(chunk => (ReadOnlyMemory<byte>)chunk)), "hello");

        await Assert.ThrowsExactlyAsync<IOException>(() => broker.ServeAsync(connection, Context(new RecordingExchangeLog())));

        Assert.AreEqual(1, ReadyCount(bus, "orders"));
        Assert.AreEqual(1, ReadyCount(await LoadedBusAsync(fileSystem), "orders"));
    }

    [TestMethod]
    public async Task Get_NoAckOfADurableMessage_IsNotInTheQueueAfterARestart()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var bus = await LoadedBusAsync(fileSystem);

        var written = await ServeAsync(
            NewBroker(bus), QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"), Get(1, "orders", noAck: true));

        Assert.Contains("hello", Encoding.ASCII.GetString(written));
        Assert.AreEqual(0, ReadyCount(bus, "orders"));
        Assert.AreEqual(0, ReadyCount(await LoadedBusAsync(fileSystem), "orders"));
    }

    [TestMethod]
    public async Task Consume_NoAckWhenTheRemovalCannotBeWritten_IsNotedAndTheConnectionGoesOn()
    {
        var fileSystem = new UnitTestFailingContentFileSystem();
        var bus = await LoadedBusAsync(fileSystem);
        var broker = NewBroker(bus);
        await ServeAsync(broker, QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"));
        fileSystem.FailWrite = true;
        fileSystem.FailDelete = true;

        var (written, log) = await ServeLoggedAsync(broker, DefaultTuneOk, Consume(1, "orders", "c1", NoAckConsume), QueueDeclare(1, "after"));

        Assert.Contains("hello", Encoding.ASCII.GetString(written));
        Assert.Contains("after", Encoding.ASCII.GetString(written));
        Assert.IsTrue(log.Notes.Any(note => note.StartsWith("The message bus could not save its files (", StringComparison.Ordinal)));
        Assert.AreEqual(0, ReadyCount(bus, "orders"));
    }

    private async Task<MessageBus.MessageBus> LoadedBusAsync(IContentFileSystem fileSystem)
    {
        var bus = NewBus();
        await bus.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        return bus;
    }

    // A connection that stays open, sending nothing more after script until released.
    private (UnitTestGatedConnection Connection, TaskCompletionSource Release, Task Served) ServeGated(Amqp0Broker broker, params byte[][] script)
    {
        byte[][] before = [ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), ChannelOpen(1), .. script];
        var release = new TaskCompletionSource();
        var connection = new UnitTestGatedConnection(
            new InMemoryConnection([.. before, Close()]), before.Sum(chunk => chunk.Length), release.Task);
        return (connection, release, broker.ServeAsync(connection, Context(new RecordingExchangeLog())));
    }

    private async Task UntilWrittenAsync(UnitTestGatedConnection connection, string text)
    {
        while (!Encoding.ASCII.GetString(connection.WrittenBytes).Contains(text, StringComparison.Ordinal))
        {
            await Task.Delay(1, TestContext.CancellationToken);
        }
    }
}
