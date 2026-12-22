using System.Text;
using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Mqtt;

/// <summary>
/// A <c>PUBLISH</c> the server has received whole when it stops is stored and written to the bus's
/// files before the exchange ends, though the exchange is cancelled (BL-2950).
/// </summary>
[TestClass]
public sealed class PublishAtShutdownTests
{
    private static readonly string SurlFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ShutdownCancelsTheExchangeAsAQos0PublishArrives_ARestartHoldsTheMessage()
    {
        // RETAIN set, so it is kept; QoS 0, as upstream curl sends, so the client hears nothing back.
        byte[] request = ClientPackets.Join(ClientPackets.CurlConnect(), ClientPackets.Publish(0x31, "t", "hi"));

        var (restarted, written) = await PublishAtShutdownAndRestartAsync(request);

        CollectionAssert.AreEqual(MqttTestExchange.ConnackAccepted, written);
        Assert.AreEqual("hi", Encoding.ASCII.GetString(restarted.MatchingAny(["t"]).Single().Value));
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownCancelsTheExchangeAsAQos1PublishArrives_ARestartHoldsTheMessage()
    {
        byte[] request = ClientPackets.Join(ClientPackets.CurlConnect(), ClientPackets.Publish(0x33, "t", 1, "hi"));

        var (restarted, _) = await PublishAtShutdownAndRestartAsync(request);

        Assert.AreEqual("hi", Encoding.ASCII.GetString(restarted.MatchingAny(["t"]).Single().Value));
    }

    // Serves the request over a bus loaded from an in-memory data directory, cancelling the exchange as
    // its last byte is read, then loads a second bus from the same files, as a restarted surl does.
    private async Task<(MessageBus.MessageBus Restarted, byte[] Written)> PublishAtShutdownAndRestartAsync(byte[] request)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var bus = TestMessageBus.New();
        await bus.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        var server = new MqttProtocolServer(bus, new AnonymousAuthenticationPolicy());
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new ShutdownAfterLastByteConnection(request, shutdown);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => server.ServeAsync(connection, MqttTestExchange.Context(TimeProvider.System, shutdown.Token)));

        var restarted = TestMessageBus.New();
        await restarted.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        return (restarted, connection.WrittenBytes);
    }
}
