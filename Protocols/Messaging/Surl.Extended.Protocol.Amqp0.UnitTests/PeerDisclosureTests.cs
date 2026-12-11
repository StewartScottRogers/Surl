using System.Net;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0ChannelTestBytes;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0TestBytes;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// What a peer may learn (NFR-019, ADR-0207 layer 2): behind the AMQP 0-9-1 broker's failure paths - a
/// refused login, a missing queue or exchange, an unknown method, a fault in the login check or the fault
/// plan carrying a planted path, user name, message and version, and a limit refusal - no byte it writes
/// holds a value of <see cref="PlantedPeerSecrets"/>.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Planted = $"{PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedLogin_TellsThePeerNothingPlanted()
    {
        var wrongPassword = await ServeAsync(NewBroker(), StartOk("PLAIN", PlainResponse("alice", "wrong")));
        var unknownMechanism = await ServeAsync(NewBroker(), StartOk("NOSUCH", [1, 2, 3]));
        var unknownUser = await ServeAsync(NewBroker(), StartOk("PLAIN", PlainResponse("nobody", "secret")));

        AssertNothingPlanted(wrongPassword);
        AssertNothingPlanted(unknownMechanism);
        AssertNothingPlanted(unknownUser);
    }

    [TestMethod]
    public async Task MissingQueueMissingExchangeUnknownMethodAndBadHeader_TellThePeerNothingPlanted()
    {
        var missingQueue = await ServeLoggedInAsync(NewBroker(), QueueDeclare(1, "missing", bits: 1), ChannelCloseOk(1));
        var missingExchange = await ServeLoggedInAsync(NewBroker(), QueueBind(1, "missing", "missing-exchange", "k"), ChannelCloseOk(1));
        var emptyGet = await ServeLoggedInAsync(NewBroker(), Get(1, "missing"), ChannelCloseOk(1));
        var unknownMethod = await ServeLoggedInAsync(NewBroker(), Method(1, 99, 99), ChannelCloseOk(1));
        var badHeader = await ServeRawAsync(NewBroker(), [0x41, 0x4D, 0x51, 0x50, 0x01, 0x01, 0x00, 0x00]);

        AssertNothingPlanted(missingQueue);
        AssertNothingPlanted(missingExchange);
        AssertNothingPlanted(emptyGet);
        AssertNothingPlanted(unknownMethod);
        AssertNothingPlanted(badHeader);
    }

    [TestMethod]
    public async Task LoginCheckThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = NewConnection(ProtocolHeader, StartOk("PLAIN", PlainResponse("alice", "secret")));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new Amqp0Broker(new ThrowingPolicy(), NewBus()).ServeAsync(connection, Context()));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = NewConnection(LoggedIn(QueueDeclare(1, "orders"), ChannelCloseOk(1)));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => NewBroker().ServeAsync(connection, Context() with { Faults = new ThrowingFaultPlan() }));

        AssertNothingPlanted(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task LimitRefusals_TellThePeerNothingPlanted()
    {
        var smallBus = new Surl.MessageBus.MessageBus(new ManualTimeProvider(), maxMessageBytes: 4);
        var tooLarge = await ServeLoggedInAsync(
            new Amqp0Broker(new UnitTestAmqp0AuthenticationPolicy("PLAIN"), smallBus), QueueDeclare(1, "orders"), PublishText(1, string.Empty, "orders", "hello world"), ChannelCloseOk(1));
        var tooLargeFrame = await ServeRawAsync(
            NewBroker(), ProtocolHeader, StartOk("PLAIN", PlainResponse("alice", "secret")), TuneOk(0, 4096, 0), Open("/"), ChannelOpen(1), Frame(3, 1, new byte[8192]));

        AssertNothingPlanted(tooLarge);
        AssertNothingPlanted(tooLargeFrame);
    }

    private static Surl.MessageBus.MessageBus NewBus() => new(new ManualTimeProvider());

    private static Amqp0Broker NewBroker() => new(new UnitTestAmqp0AuthenticationPolicy("PLAIN"), NewBus());

    private static byte[][] LoggedIn(params byte[][] chunks) =>
        [ProtocolHeader, StartOk("PLAIN", PlainResponse("alice", "secret")), TuneOk(0, 0, 0), Open("/"), ChannelOpen(1), .. chunks, Close()];

    private Task<byte[]> ServeLoggedInAsync(Amqp0Broker broker, params byte[][] chunks) => ServeRawAsync(broker, LoggedIn(chunks));

    private Task<byte[]> ServeAsync(Amqp0Broker broker, byte[] startOk) => ServeRawAsync(broker, ProtocolHeader, startOk);

    private async Task<byte[]> ServeRawAsync(Amqp0Broker broker, params byte[][] chunks)
    {
        var connection = NewConnection(chunks);
        await broker.ServeAsync(connection, Context());
        return connection.WrittenBytes;
    }

    private static InMemoryConnection NewConnection(params byte[][] chunks) =>
        new(chunks.Select(chunk => (ReadOnlyMemory<byte>)chunk));

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("amqp", "127.0.0.1", 5672).WithBoundPort(5672),
        new IPEndPoint(IPAddress.Loopback, 5672),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        new ManualTimeProvider(),
        TestContext.CancellationToken);

    private static void AssertNothingPlanted(byte[] written)
    {
        Assert.IsNotEmpty(written);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written), "A planted value reached the peer: " + Convert.ToHexString(written));
    }

    private sealed class ThrowingPolicy : ISaslAuthenticationPolicy
    {
        public IReadOnlyList<string> GetSaslMechanisms(SaslOfferRequest request) => ["PLAIN"];

        public ISaslExchange StartSaslExchange(SaslExchangeStart start) => throw new InvalidOperationException(Planted);
    }

    private sealed class ThrowingFaultPlan : IFaultPlan
    {
        public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Planted);
    }
}
