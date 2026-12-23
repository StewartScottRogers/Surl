using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Redis.RedisTestExchanges;

namespace Surl.Extended.Protocol.Redis;

/// <summary>
/// What a <c>PUBLISH</c> puts on the bus is written to the bus's files before its reply, and though
/// the exchange is cancelled (BL-2955).
/// </summary>
[TestClass]
public sealed class RedisPublishBusFilesTests
{
    private static readonly string BusFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ShutdownCancelsTheExchangeAsAPublishArrives_ARestartHoldsTheMessage()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var first = await LoadedBusAsync(fileSystem);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new ShutdownAfterLastByteConnection(
            [Encoding.Latin1.GetBytes(Command("PUBLISH", "news", "hello"))], shutdown);

        try
        {
            await Server(first).ServeAsync(connection, Context(shutdown.Token));
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }

        var second = await LoadedBusAsync(fileSystem);
        Assert.AreEqual("hello", Encoding.UTF8.GetString(second.ReadLog("news", 0, long.MaxValue).Records.Single().Message.Payload.Span));
    }

    [TestMethod]
    public async Task ServeAsync_PublishWhenTheBusFilesCannotBeWritten_IsNotedAndAnswered()
    {
        var bus = await LoadedBusAsync(new InMemoryContentFileSystem(TimeProvider.System, maxTotalBytes: 1));
        var log = new RecordingExchangeLog();
        var connection = Connection([Command("PUBLISH", "news", "hello")]);

        await Server(bus).ServeAsync(connection, Context(TestContext.CancellationToken, log: log));

        Assert.AreEqual(":0\r\n", Written(connection));
        Assert.IsTrue(log.Notes.Any(note => note.StartsWith("The message bus could not save its files (", StringComparison.Ordinal)));
    }

    private static RedisServer Server(MessageBus.MessageBus bus) => new(new UnitTestRedisAuthenticationPolicy(true), bus);

    private async Task<MessageBus.MessageBus> LoadedBusAsync(InMemoryContentFileSystem fileSystem)
    {
        var bus = new MessageBus.MessageBus(TimeProvider.System);
        await bus.LoadAsync(new MessageBus.MessageBusFiles(fileSystem, BusFolderPath), TestContext.CancellationToken);
        return bus;
    }
}
