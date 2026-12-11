using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// What a peer may learn (NFR-019, ADR-0207 layer 2): behind the MQTT 5 broker's failure paths - a refused
/// CONNECT, a malformed or out-of-order packet, a fault in the login check or the fault plan carrying a
/// planted path, user name, message and version, and a limit refusal - no byte it writes holds a value of
/// <see cref="PlantedPeerSecrets"/>.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Planted = $"{PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.VersionString}";

    // PUBLISH QoS 0 to topic "t", no properties, payload "hi".
    private static readonly byte[] PublishToT = [0x30, 0x06, 0x00, 0x01, 0x74, 0x00, 0x68, 0x69];

    // SUBSCRIBE id 1, no properties, filter "a/#/b" (a multi-level wildcard not last), QoS 0.
    private static readonly byte[] SubscribeToBadFilter = [0x82, 0x0B, 0x00, 0x01, 0x00, 0x00, 0x05, 0x61, 0x2F, 0x23, 0x2F, 0x62, 0x00];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedConnect_TellsThePeerNothingPlanted()
    {
        var wrongPassword = await WrittenByAsync(
            new UnitTestRecordingAuthenticationPolicy(PasswordLoginVerdict.RefusedCredentials), Connect(userName: "alice", password: "wrong"u8.ToArray()));
        var anonymous = await WrittenByAsync(new UnitTestRecordingAuthenticationPolicy(PasswordLoginVerdict.RefusedAnonymous), Connect());

        AssertNothingPlanted(wrongPassword);
        AssertNothingPlanted(anonymous);
    }

    [TestMethod]
    public async Task MalformedPacketPacketBeforeConnectAndBadFilter_TellThePeerNothingPlanted()
    {
        var accepting = new UnitTestRecordingAuthenticationPolicy(PasswordLoginVerdict.AcceptedUnchecked);
        var beforeConnect = await WrittenByAsync(accepting, PingRequest);
        var malformed = await WrittenByAsync(accepting, [0xF0, 0x00]);
        var badFilter = await WrittenByAsync(accepting, Connect(), SubscribeToBadFilter);
        var unknownAcknowledgement = await WrittenByAsync(accepting, Connect(), [0x40, 0x04, 0x00, 0x63, 0x00, 0x00]);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(beforeConnect));
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(malformed));
        AssertNothingPlanted(badFilter);
        AssertNothingPlanted(unknownAcknowledgement);
    }

    [TestMethod]
    public async Task LoginCheckThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = ConnectionSending(staysOpen: false, Connect(userName: "alice", password: "secret"u8.ToArray()));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => Broker(policy: new ThrowingPolicy()).ServeAsync(connection, Context(new ManualTimeProvider(), TestContext.CancellationToken)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = ConnectionSending(staysOpen: false, Connect(), PublishToT);
        var context = Context(new ManualTimeProvider(), TestContext.CancellationToken) with { Faults = new ThrowingFaultPlan() };

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => Broker(policy: new UnitTestRecordingAuthenticationPolicy(PasswordLoginVerdict.AcceptedUnchecked)).ServeAsync(connection, context));

        AssertNothingPlanted(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task LimitRefusals_TellThePeerNothingPlanted()
    {
        var limits = ExchangeLimits.Default with { MaxMessageBytes = 1 };
        var connection = await ServeAsync(
            Broker(policy: new UnitTestRecordingAuthenticationPolicy(PasswordLoginVerdict.AcceptedUnchecked)),
            Context(new ManualTimeProvider(), TestContext.CancellationToken, limits),
            Connect(),
            PublishToT);

        AssertNothingPlanted(connection.WrittenBytes);
    }

    private async Task<byte[]> WrittenByAsync(IAuthenticationPolicy policy, params byte[][] packets) =>
        (await ServeAsync(Broker(policy: policy), Context(new ManualTimeProvider(), TestContext.CancellationToken), packets)).WrittenBytes;

    private static void AssertNothingPlanted(byte[] written)
    {
        Assert.IsNotEmpty(written);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written), "A planted value reached the peer: " + Encoding.Latin1.GetString(written));
    }

    private sealed class ThrowingPolicy : IAuthenticationPolicy
    {
        public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Planted);

        public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => throw new NotSupportedException();
    }

    private sealed class ThrowingFaultPlan : IFaultPlan
    {
        public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Planted);
    }
}
