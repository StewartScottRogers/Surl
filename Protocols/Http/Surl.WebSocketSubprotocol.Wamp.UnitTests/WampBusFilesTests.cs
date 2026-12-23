using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// What a <c>PUBLISH</c> puts on the bus is written to the bus's files before its <c>PUBLISHED</c>,
/// whether or not the exchange's token is cancelled (BL-2955).
/// </summary>
[TestClass]
public sealed class WampBusFilesTests
{
    private const string Publish = """[16,5,{"acknowledge":true},"com.example.news",["hello"]]""";

    private static readonly string BusFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReceiveMessageAsync_APublishWhosePublishedCannotBeSent_ARestartHoldsTheMessage()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        using var session = new WampSessionHarness(bus: await LoadedBusAsync(fileSystem));
        await session.WelcomeAsync(TestContext.CancellationToken);
        session.Sender.FailSendsWith = new OperationCanceledException();

        try
        {
            await session.ReceiveAsync(Publish, new CancellationToken(canceled: true));
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }

        var second = await LoadedBusAsync(fileSystem);
        var record = second.ReadLog("com/example/news", 0, long.MaxValue).Records.Single();
        Assert.AreEqual("""["hello"]""", System.Text.Encoding.UTF8.GetString(record.Message.Payload.Span));
    }

    [TestMethod]
    public async Task ReceiveMessageAsync_APublishWhenTheBusFilesCannotBeWritten_IsNotedAndAcknowledged()
    {
        var log = new RecordingExchangeLog();
        using var session = new WampSessionHarness(bus: await LoadedBusAsync(new InMemoryContentFileSystem(TimeProvider.System, maxTotalBytes: 1)), log: log);
        await session.WelcomeAsync(TestContext.CancellationToken);

        await session.ReceiveAsync(Publish, TestContext.CancellationToken);

        Assert.StartsWith("[17,5,", session.Sender.Sent.Single());
        Assert.IsTrue(log.Notes.Any(note => note.StartsWith("The message bus could not save its files (", StringComparison.Ordinal)));
    }

    private async Task<MessageBusStore> LoadedBusAsync(InMemoryContentFileSystem fileSystem)
    {
        var bus = new MessageBusStore(TimeProvider.System);
        await bus.LoadAsync(new MessageBusFiles(fileSystem, BusFolderPath), TestContext.CancellationToken);
        return bus;
    }
}
