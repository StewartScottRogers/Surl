using System.Net;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// What a peer may learn (NFR-019, ADR-0207 layer 2): behind the AMQP 1.0 container's failure paths - a
/// refused SASL login, a node that is missing or refused, a broken frame, a fault in the login check, the
/// node directory or the fault plan carrying a planted path, user name, message and version, and a limit
/// refusal - no byte it writes holds a value of <see cref="PlantedPeerSecrets"/>.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Planted = $"{PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.VersionString}";

    private const string SaslHeader = "414D515003010000";
    private const string AmqpHeader = "414D515000010000";

    // sasl-init PLAIN with the RFC 4616 message "\0alice\0secret".
    private const string InitPlainAliceSecret = "0000002402010000" + "005341C01702A305504C41494EA00D00616C69636500736563726574";

    // open with container-id "client" and every other field left out.
    private const string ClientOpenHex = "0000001602000000" + "005310C00901A106636C69656E74";

    private const string LoggedInAndOpen = SaslHeader + InitPlainAliceSecret + AmqpHeader + ClientOpenHex;

    // A frame whose size field says one mebibyte, past the container's 64 KiB maximum.
    private const string OversizedFrameHex = "0010000002000000";

    private static readonly Amqp1Attach SenderToOrders = new("sender-link", 0, IsReceiver: false)
    {
        Target = new Amqp1Described(Amqp1Descriptor.Target, new List<object?> { "orders" }),
    };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedSaslLogin_TellsThePeerNothingPlanted()
    {
        foreach (var outcome in new[] { SaslLoginOutcome.RefusedCredentials, SaslLoginOutcome.RefusedMechanism })
        {
            var policy = new UnitTestAmqp1SaslPolicy("PLAIN") { ScriptedSteps = [new SaslLoginStep(outcome, ReadOnlyMemory<byte>.Empty, null, null, "refused: " + Planted)] };

            var written = await ServeAsync(policy, new UnitTestAmqp1NodeDirectory(), Bytes(SaslHeader + InitPlainAliceSecret));

            AssertNothingPlanted(written);
        }
    }

    [TestMethod]
    public async Task MissingAndRefusedNodesAndBrokenFrames_TellThePeerNothingPlanted()
    {
        foreach (var resolution in new[] { Amqp1NodeResolution.NotFound, Amqp1NodeResolution.Unauthorized, Amqp1NodeResolution.ResourceLimitExceeded })
        {
            var nodes = new UnitTestAmqp1NodeDirectory(_ => resolution);

            var written = await ServeAsync(new UnitTestAmqp1SaslPolicy("PLAIN"), nodes, Bytes(LoggedInAndOpen), Frame(new Amqp1Begin(0, 100, 100)), Frame(SenderToOrders));

            AssertNothingPlanted(written);
        }

        var unknownFrame = await ServeAsync(new UnitTestAmqp1SaslPolicy("PLAIN"), new UnitTestAmqp1NodeDirectory(), Bytes(LoggedInAndOpen), Bytes("FFFFFFFF02000000"));
        var plainHeaderWhenSaslIsRequired = await ServeAsync(new UnitTestAmqp1SaslPolicy("PLAIN"), new UnitTestAmqp1NodeDirectory(), Bytes(AmqpHeader + ClientOpenHex));

        AssertNothingPlanted(unknownFrame);
        AssertNothingPlanted(plainHeaderWhenSaslIsRequired);
    }

    [TestMethod]
    public async Task LoginCheckThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = new InMemoryConnection([Bytes(SaslHeader + InitPlainAliceSecret)]);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => Container(new ThrowingPolicy(), new UnitTestAmqp1NodeDirectory()).ServeAsync(connection, Context()));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task NodeDirectoryThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = new InMemoryConnection([Bytes(LoggedInAndOpen), Frame(new Amqp1Begin(0, 100, 100)), Frame(SenderToOrders)]);
        var nodes = new UnitTestAmqp1NodeDirectory(_ => throw new IOException(Planted));

        await Assert.ThrowsExactlyAsync<IOException>(
            () => Container(new UnitTestAmqp1SaslPolicy("PLAIN"), nodes).ServeAsync(connection, Context()));

        AssertNothingPlanted(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = new InMemoryConnection([Bytes(LoggedInAndOpen), Frame(new Amqp1Begin(0, 100, 100)), Frame(SenderToOrders)]);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => Container(new UnitTestAmqp1SaslPolicy("PLAIN"), new UnitTestAmqp1NodeDirectory()).ServeAsync(connection, Context() with { Faults = new ThrowingFaultPlan() }));

        AssertNothingPlanted(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task FramePastTheMaximumFrameSize_TellsThePeerNothingPlanted()
    {
        var written = await ServeAsync(new UnitTestAmqp1SaslPolicy("PLAIN"), new UnitTestAmqp1NodeDirectory(), Bytes(LoggedInAndOpen), Bytes(OversizedFrameHex));

        AssertNothingPlanted(written);
    }

    private async Task<byte[]> ServeAsync(ISaslAuthenticationPolicy policy, UnitTestAmqp1NodeDirectory nodes, params byte[][] chunks)
    {
        var connection = new InMemoryConnection(chunks.Select(chunk => (ReadOnlyMemory<byte>)chunk));
        await Container(policy, nodes).ServeAsync(connection, Context());
        return connection.WrittenBytes;
    }

    private static Amqp1Container Container(ISaslAuthenticationPolicy policy, UnitTestAmqp1NodeDirectory nodes) => new(
        policy,
        new Surl.MessageBus.MessageBus(new ManualTimeProvider()),
        new Amqp1ContainerOptions { ContainerId = "surl-00000000000000000000000000000001" },
        null,
        nodes.On);

    private static byte[] Bytes(string hex) => Convert.FromHexString(hex);

    private static byte[] Frame(Amqp1Performative performative) => Amqp1Frame.Carrying(0, performative).Encode();

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("amqp1", "127.0.0.1", 5672).WithBoundPort(5672),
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
