using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0ChannelTestBytes;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0TestBytes;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// A <c>basic.publish</c> the broker has received whole when it stops is written to the bus's files
/// before the exchange ends, though the exchange is cancelled (BL-2951).
/// </summary>
public sealed partial class Amqp0BrokerConnectionTests
{
    [TestMethod]
    public async Task Publish_AsShutdownCancelsTheExchange_IsHeldByASecondBusLoadedFromTheSameFiles()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var first = NewBus();
        await first.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        byte[][] chunks =
        [
            ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), ChannelOpen(1),
            QueueDeclare(1, "orders", DurableQueue), PublishText(1, string.Empty, "orders", "hello"),
        ];
        var connection = new ShutdownAfterLastByteConnection(chunks, shutdown);

        try
        {
            await NewBroker(first).ServeAsync(connection, Context(new RecordingExchangeLog()) with { CancellationToken = shutdown.Token, ShutdownToken = shutdown.Token });
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }

        var second = NewBus();
        await second.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        Assert.AreEqual(1, ReadyCount(second, "orders"));
    }
}
