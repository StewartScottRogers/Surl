using System.Text;
using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Nats.UnitTests;

/// <summary>
/// What a <c>PUB</c> puts on the bus is written to the bus's files before its <c>+OK</c>, and though
/// the exchange is cancelled (BL-2955).
/// </summary>
public sealed partial class NatsServerConnectionTests
{
    private static readonly string BusFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    [TestMethod]
    public async Task ServeAsync_ShutdownCancelsTheExchangeAsAPubArrives_ARestartHoldsTheMessage()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var first = await LoadedBusAsync(fileSystem);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new ShutdownAfterLastByteConnection(
            [Encoding.UTF8.GetBytes(Connect()), "PUB news 5\r\nhello\r\n"u8.ToArray()], shutdown);

        try
        {
            await new NatsServer(new UnitTestNatsAuthenticationPolicy(), first)
                .ServeAsync(connection, Context(new ManualTimeProvider(), cancellation: shutdown.Token));
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }

        var second = await LoadedBusAsync(fileSystem);
        Assert.AreEqual("hello", Encoding.UTF8.GetString(second.ReadLog("news", 0, long.MaxValue).Records.Single().Message.Payload.Span));
    }

    [TestMethod]
    public async Task ServeAsync_PubWhenTheBusFilesCannotBeWritten_IsNotedAndAnswered()
    {
        var bus = await LoadedBusAsync(new InMemoryContentFileSystem(TimeProvider.System, maxTotalBytes: 1));
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection([(ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes(Connect() + "PUB news 5\r\nhello\r\nPING\r\n")]);

        await new NatsServer(new UnitTestNatsAuthenticationPolicy(), bus)
            .ServeAsync(connection, Context(new ManualTimeProvider(), log, TestContext.CancellationToken));

        Assert.Contains("PONG\r\n", Encoding.UTF8.GetString(connection.WrittenBytes));
        Assert.IsTrue(log.Notes.Any(note => note.StartsWith("The message bus could not save its files (", StringComparison.Ordinal)));
    }

    private async Task<Surl.MessageBus.MessageBus> LoadedBusAsync(InMemoryContentFileSystem fileSystem)
    {
        var bus = UnitTestMessageBus.Create();
        await bus.LoadAsync(new MessageBusFiles(fileSystem, BusFolderPath), TestContext.CancellationToken);
        return bus;
    }
}
