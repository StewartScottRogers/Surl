using Surl.Content;
using Surl.MessageBus;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Mqtt.MqttTestExchange;

namespace Surl.Protocol.Mqtt;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the MQTT server (mqtt, mqtts) plants a path, a user name, an exception message
/// and a version string behind its failure paths - a refused login, a subscription to nothing, a message bus
/// whose file cannot be written, an authentication policy that throws, and a packet past the limit - and sends
/// the peer none of them.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(PasswordLoginVerdict.RefusedCredentials)]
    [DataRow(PasswordLoginVerdict.RefusedPlaintext)]
    [DataRow(PasswordLoginVerdict.RefusedAnonymous)]
    public async Task RefusedLogin_SendsNoPlantedValue(PasswordLoginVerdict verdict)
    {
        var connect = ClientPackets.ConnectWithFields(0xC2, "cid", ClientPackets.String("someone"), ClientPackets.String("secret"));
        var policy = new UnitTestRecordingAuthenticationPolicy(verdict);

        var written = await ServeAsync(TestMessageBus.New(), policy, connect, ClientPackets.Subscribe(1, ("t", 0)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
    }

    [TestMethod]
    public async Task SubscribeToATopicNothingRetains_SendsNoPlantedValue()
    {
        var written = await ServeAsync(
            TestMessageBus.New(), new AnonymousAuthenticationPolicy(), ClientPackets.CurlConnect(), ClientPackets.Subscribe(1, ("planted/missing", 0)), ClientPackets.Disconnect);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task BusFileThatCannotBeWritten_SendsNoPlantedValue(Type failureType)
    {
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedPeerSecrets.ExceptionMessage + " " + PlantedPeerSecrets.PosixPath)!;
        var fileSystem = new UnitTestThrowingContentFileSystem(ContentEntryKind.None, failure);
        var bus = TestMessageBus.New();
        await bus.LoadAsync(new MessageBusFiles(fileSystem, Path.Join(InMemoryContentFileSystem.RootPath, ".surl")), TestContext.CancellationToken);

        var written = await ServeAsync(
            bus, new AnonymousAuthenticationPolicy(), ClientPackets.CurlConnect(), ClientPackets.Publish(0x33, "t", 1, "hi"), ClientPackets.Disconnect);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
    }

    [TestMethod]
    public async Task AuthenticationPolicyThatThrowsPlantedText_SendsNoPlantedValue()
    {
        var connection = new InMemoryConnection([ClientPackets.ConnectWithFields(0xC2, "cid", ClientPackets.String("someone"), ClientPackets.String("secret"))]);
        var server = new MqttProtocolServer(TestMessageBus.New(), new ThrowingAuthenticationPolicy());

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => server.ServeAsync(connection, Context(TimeProvider.System, TestContext.CancellationToken)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task PacketPastTheLimit_SendsNoPlantedValue()
    {
        var publish = PublishOf(1000);
        var limits = ExchangeLimits.Default with { MaxMessageBytes = publish.Length - 1 };
        var connection = new InMemoryConnection([ClientPackets.CurlConnect(), publish], peerHalfClosesWhenExhausted: false);

        await new MqttProtocolServer(TestMessageBus.New(), new AnonymousAuthenticationPolicy())
            .ServeAsync(connection, Context(TimeProvider.System, TestContext.CancellationToken, limits));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task MalformedFirstPacket_SendsNoPlantedValue()
    {
        var written = await ServeAsync(
            TestMessageBus.New(), new AnonymousAuthenticationPolicy(), ClientPackets.Connect("NOTMQTT", 9, 0x02, "cid"), ClientPackets.PingRequest);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
    }

    private async Task<byte[]> ServeAsync(MessageBus.MessageBus bus, IAuthenticationPolicy policy, params byte[][] packets)
    {
        var connection = new InMemoryConnection(packets.Select(packet => (ReadOnlyMemory<byte>)packet));

        await new MqttProtocolServer(bus, policy).ServeAsync(connection, Context(TimeProvider.System, TestContext.CancellationToken));

        return connection.WrittenBytes;
    }

    private sealed class ThrowingAuthenticationPolicy : IAuthenticationPolicy
    {
        public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(PlantedPeerSecrets.ExceptionMessage + PlantedPeerSecrets.WindowsPath + PlantedPeerSecrets.UserName);

        public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => throw new NotSupportedException();
    }
}
