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
