using System.Text;
using Surl.Content;
using Surl.MessageBus;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A <c>PUBLISH</c> the broker has received whole when it stops is stored and written to the bus's
/// files before the exchange ends, though the exchange is cancelled (BL-2951).
/// </summary>
[TestClass]
public sealed class Mqtt5PublishAtShutdownTests
{
    private static readonly string SurlFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ShutdownCancelsTheExchangeAsARetainedPublishArrives_ARestartHoldsTheMessage()
    {
        // PUBLISH QoS 0, RETAIN set, topic "t", no properties, payload "hi".
        byte[] publish = [0x31, 0x06, 0x00, 0x01, 0x74, 0x00, 0x68, 0x69];
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var bus = new Surl.MessageBus.MessageBus(TimeProvider.System);
        await bus.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new ShutdownAfterLastByteConnection([Connect(), publish], shutdown);

        try
        {
            await Broker(new Mqtt5BrokerState(bus)).ServeAsync(connection, ServerStoppingContext(TimeProvider.System, shutdown.Token));
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }

        var restarted = new Surl.MessageBus.MessageBus(TimeProvider.System);
        await restarted.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        Assert.AreEqual("hi", Encoding.ASCII.GetString(restarted.GetRetainedMessage("t")!.Payload.Span));
    }
}
