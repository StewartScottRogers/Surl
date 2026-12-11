using System.Net;
using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Nats.UnitTests;

/// <summary>
/// What a peer may learn (NFR-019, ADR-0207 layer 2): behind the NATS server's failure paths - a refused
/// login, a bad operation, a fault in the login check or the fault plan carrying a planted path, user name,
/// message and version, and a limit refusal - no byte it writes, the <c>INFO</c> line included, holds a
/// value of <see cref="PlantedPeerSecrets"/>. The <c>INFO</c> version is the server's own constant.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Planted = $"{PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.VersionString}";
    private const string AliceConnect = "CONNECT {\"verbose\":true,\"user\":\"alice\",\"pass\":\"secret\"}\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedLogin_TellsThePeerNothingPlanted()
    {
        var wrongPassword = await ServeAsync(new UnitTestNatsAuthenticationPolicy(), "CONNECT {\"user\":\"alice\",\"pass\":\"wrong\"}\r\nPING\r\n");
        var anonymous = await ServeAsync(new UnitTestNatsAuthenticationPolicy(), "CONNECT {}\r\nPING\r\n");

        AssertNothingPlanted(wrongPassword);
        AssertNothingPlanted(anonymous);
    }

    [TestMethod]
    public async Task UnknownOperationBadSubjectAndUnknownSubscription_TellThePeerNothingPlanted()
    {
        var unknown = await ServeAsync(new UnitTestNatsAuthenticationPolicy(), AliceConnect + "NOSUCH x\r\n");
        var badSubject = await ServeAsync(new UnitTestNatsAuthenticationPolicy(), AliceConnect + "PUB a..b 0\r\n\r\n");
        var unsubscribe = await ServeAsync(new UnitTestNatsAuthenticationPolicy(), AliceConnect + "UNSUB 99\r\nPING\r\n");
        var beforeConnect = await ServeAsync(new UnitTestNatsAuthenticationPolicy(), "PUB foo 0\r\n\r\n");

        AssertNothingPlanted(unknown);
        AssertNothingPlanted(badSubject);
        AssertNothingPlanted(unsubscribe);
        AssertNothingPlanted(beforeConnect);
    }

    [TestMethod]
    public async Task LoginCheckThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = NewConnection(AliceConnect + "PING\r\n");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new NatsServer(new ThrowingPolicy(), UnitTestMessageBus.Create()).ServeAsync(connection, Context()));

        AssertNothingPlanted(Encoding.UTF8.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = NewConnection(AliceConnect + "PUB foo 2\r\nhi\r\nPING\r\n");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create()).ServeAsync(connection, Context() with { Faults = new ThrowingFaultPlan() }));

        AssertNothingPlanted(Encoding.UTF8.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task LimitRefusals_TellThePeerNothingPlanted()
    {
        var payload = await ServeAsync(new UnitTestNatsAuthenticationPolicy(), AliceConnect + "PUB foo 1048577\r\nPING\r\n");
        var refusal = NewConnection();
        await new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create())
            .WriteRefusalAsync(refusal, ConnectionRefusal.TooManyConnections, TestContext.CancellationToken);

        AssertNothingPlanted(payload);
        AssertNothingPlanted(Encoding.UTF8.GetString(refusal.WrittenBytes));
    }

    private async Task<string> ServeAsync(IAuthenticationPolicy policy, string inbound)
    {
        var connection = NewConnection(inbound);
        await new NatsServer(policy, UnitTestMessageBus.Create()).ServeAsync(connection, Context());
        return Encoding.UTF8.GetString(connection.WrittenBytes);
    }

    private static InMemoryConnection NewConnection(params string[] chunks) =>
        new(chunks.Select(chunk => (ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes(chunk)), new IPEndPoint(IPAddress.Loopback, 4222));

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("nats", "127.0.0.1", 4222).WithBoundPort(4222),
        new IPEndPoint(IPAddress.Loopback, 4222),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        new ManualTimeProvider(),
        TestContext.CancellationToken);

    private static void AssertNothingPlanted(string written)
    {
        Assert.IsNotEmpty(written);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(Encoding.UTF8.GetBytes(written)), "A planted value reached the peer: " + written);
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
