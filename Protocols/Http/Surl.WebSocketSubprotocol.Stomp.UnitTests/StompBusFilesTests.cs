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

    private async Task<MessageBusStore> LoadedBusAsync(InMemoryContentFileSystem fileSystem, int maxTopics = MessageBusStore.DefaultMaxTopics)
    {
        var bus = new MessageBusStore(TimeProvider.System, maxTopics: maxTopics);
        await bus.LoadAsync(new MessageBusFiles(fileSystem, BusFolderPath), TestContext.CancellationToken);
        return bus;
    }
}
