using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// A <c>transfer</c> the container has received whole when it stops is written to the bus's files
/// before the exchange ends, though the exchange is cancelled (BL-2951).
/// </summary>
public sealed partial class Amqp1ContainerConnectionTests
{
    [TestMethod]
    public async Task ServeAsync_ShutdownCancelsTheExchangeAsATransferArrives_ARestartHoldsTheMessage()
    {
        var folder = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        var first = Bus();
        await first.LoadAsync(new MessageBusFiles(fileSystem, folder), TestContext.CancellationToken);
        first.Connect().DeclareQueue("orders", new BusQueueFlags(Durable: true));
        await first.SaveChangesAsync(TestContext.CancellationToken);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new ShutdownAfterLastByteConnection(
            [Open(), Begin(), BusFrame(SenderAttach(0, "orders")), BusFrame(new Amqp1Transfer(0) { DeliveryId = 0, DeliveryTag = [7] }, Message)],
            shutdown);

        try
        {
            await new Amqp1ContainerConnection(connection, Context(new RecordingExchangeLog(), shutdown.Token), Options(), first, "alice").ServeAsync();
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }

        var second = Bus();
        await second.LoadAsync(new MessageBusFiles(fileSystem, folder), TestContext.CancellationToken);
        Assert.AreEqual("hello", DataOf(second.Connect().GetFromQueue("orders").Delivery!.Message.NativeForm!.Bytes.ToArray()));
    }
}
