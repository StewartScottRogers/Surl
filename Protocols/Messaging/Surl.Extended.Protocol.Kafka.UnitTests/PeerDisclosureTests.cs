using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Kafka.UnitTests.KafkaRecordBatches;
using static Surl.Extended.Protocol.Kafka.UnitTests.KafkaTestExchanges;

namespace Surl.Extended.Protocol.Kafka.UnitTests;

/// <summary>
/// What a peer may learn (NFR-019, ADR-0207 layer 2): behind the Kafka broker's failure paths - a refused
/// SASL login, an unknown topic or API, a fault in the login check or the fault plan carrying a planted
/// path, user name, message and version, and a limit refusal - no byte it writes holds a value of
/// <see cref="PlantedPeerSecrets"/>.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Planted = $"{PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.VersionString}";

    private static readonly byte[] PlainHandshake = Request(KafkaApiKey.SaslHandshake, 1, String("PLAIN"));

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedSaslLogin_TellsThePeerNothingPlanted()
    {
        var policy = new UnitTestKafkaAuthenticationPolicy(false, "PLAIN");
        var wrongPassword = await ServeAsync(policy, PlainHandshake, Request(KafkaApiKey.SaslAuthenticate, 0, Bytes("\0alice\0wrong")));
        var unknownMechanism = await ServeAsync(policy, Request(KafkaApiKey.SaslHandshake, 1, String("NOSUCH")));

        AssertNothingPlanted(wrongPassword);
        AssertNothingPlanted(unknownMechanism);
    }

    [TestMethod]
    public async Task UnknownTopicUnknownApiAndMalformedRequest_TellThePeerNothingPlanted()
    {
        var policy = new UnitTestKafkaAuthenticationPolicy(true, "PLAIN");
        var unknownTopic = await ServeAsync(policy, Request(KafkaApiKey.Metadata, 0, [.. Int32(1), .. String("missing-topic")]));
        var unknownApi = await ServeAsync(policy, Request((KafkaApiKey)999, 0, [0, 0, 0, 0]));
        var malformed = await ServeAsync(policy, Request(KafkaApiKey.Metadata, 0, [0xFF, 0xFF, 0xFF, 0x7F]));

        AssertNothingPlanted(unknownTopic);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(unknownApi));
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(malformed));
    }

    [TestMethod]
    public async Task LoginCheckThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var policy = new ThrowingPolicy();
        var connection = new InMemoryConnection(
            new[] { PlainHandshake, Request(KafkaApiKey.SaslAuthenticate, 0, Bytes("\0alice\0secret")) }.Select(request => (ReadOnlyMemory<byte>)request));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new KafkaBroker(policy, [new KafkaSaslHandshakeAnswerer(policy), new KafkaSaslAuthenticateAnswerer()]).ServeAsync(connection, Context(TestContext.CancellationToken)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var bus = new Surl.MessageBus.MessageBus(new ManualTimeProvider());
        var connection = new InMemoryConnection([(ReadOnlyMemory<byte>)Produce("orders", Batch([Record(0, "a")]))]);
        var broker = new KafkaBroker(new UnitTestKafkaAuthenticationPolicy(true, "PLAIN"), [new KafkaProduceAnswerer(bus)]);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => broker.ServeAsync(connection, Context(TestContext.CancellationToken) with { Faults = new ThrowingFaultPlan() }));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task RecordPastTheBusLimit_TellsThePeerNothingPlanted()
    {
        var bus = new Surl.MessageBus.MessageBus(new ManualTimeProvider(), maxMessageBytes: 4);
        var connection = new InMemoryConnection([(ReadOnlyMemory<byte>)Produce("orders", Batch([Record(0, "kkk"u8.ToArray(), "vv"u8.ToArray())]))]);
        var broker = new KafkaBroker(new UnitTestKafkaAuthenticationPolicy(true, "PLAIN"), [new KafkaProduceAnswerer(bus)]);

        await broker.ServeAsync(connection, Context(TestContext.CancellationToken));

        AssertNothingPlanted(connection.WrittenBytes);
    }

    private async Task<byte[]> ServeAsync(UnitTestKafkaAuthenticationPolicy policy, params byte[][] requests)
    {
        var (written, _) = await KafkaTestExchanges.ServeAsync(policy, EmptyBusMetadata(), TestContext.CancellationToken, requests);
        return written;
    }

    private static byte[] Produce(string topic, byte[] records) => Request(
        KafkaApiKey.Produce,
        3,
        [0xFF, 0xFF, .. Int16(1), 0, 0, 0x75, 0x30, .. Int32(1), .. String(topic), .. Int32(1), .. Int32(0), .. Int32(records.Length), .. records]);

    private static void AssertNothingPlanted(byte[] written)
    {
        Assert.IsNotEmpty(written);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written), "A planted value reached the peer.");
    }

    private sealed class ThrowingPolicy : IAuthenticationPolicy, ISaslAuthenticationPolicy
    {
        public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Planted);

        public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => throw new NotSupportedException();

        public IReadOnlyList<string> GetSaslMechanisms(SaslOfferRequest request) => ["PLAIN"];

        public ISaslExchange StartSaslExchange(SaslExchangeStart start) => throw new InvalidOperationException(Planted);
    }

    private sealed class ThrowingFaultPlan : IFaultPlan
    {
        public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Planted);
    }
}
