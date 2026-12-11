using System.Net;
using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Stomp.UnitTests;

/// <summary>
/// What a peer may learn (NFR-019, ADR-0207 layer 2): behind the STOMP server's failure paths - a refused
/// login, a refused or unknown frame, a fault in the login check or the fault plan carrying a planted path,
/// user name, message and version, and a limit refusal - no byte it writes holds a value of
/// <see cref="PlantedPeerSecrets"/>.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Planted = $"{PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedLogin_TellsThePeerNothingPlanted()
    {
        var wrongPassword = await ServeAsync(new UnitTestStompAuthenticationPolicy(), "CONNECT\naccept-version:1.2\nlogin:alice\npasscode:wrong\n\n\0");
        var anonymous = await ServeAsync(new UnitTestStompAuthenticationPolicy(), "CONNECT\naccept-version:1.2\n\n\0");
        var noVersionInCommon = await ServeAsync(new UnitTestStompAuthenticationPolicy(), "CONNECT\naccept-version:9.9\nlogin:alice\npasscode:secret\n\n\0");

        AssertNothingPlanted(wrongPassword);
        AssertNothingPlanted(anonymous);
        AssertNothingPlanted(noVersionInCommon);
    }

    [TestMethod]
    public async Task UnknownFrameDestinationAndTransaction_TellThePeerNothingPlanted()
    {
        foreach (var frame in new[]
        {
            "NOSUCH\n\n\0",
            "SEND\ndestination:/elsewhere\n\n\0",
            "SUBSCRIBE\nid:1\ndestination:/queue/q\n\n\0",
            "COMMIT\ntransaction:t\n\n\0",
            "SEND\n\nx\0",
        })
        {
            AssertNothingPlanted(await ServeAsync(new UnitTestStompAuthenticationPolicy(), StompTestSession.AliceConnect12 + frame));
        }
    }

    [TestMethod]
    public async Task LoginCheckThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = NewConnection(StompTestSession.AliceConnect12);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new StompServer(new ThrowingPolicy(), NewBus()).ServeAsync(connection, Context()));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = NewConnection(StompTestSession.AliceConnect12 + "SEND\ndestination:/topic/a\n\nhi\0");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new StompServer(new UnitTestStompAuthenticationPolicy(), NewBus()).ServeAsync(connection, Context() with { Faults = new ThrowingFaultPlan() }));

        AssertNothingPlanted(Encoding.UTF8.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task LimitRefusals_TellThePeerNothingPlanted()
    {
        var limits = new ExchangeLimits(TimeSpan.FromSeconds(30), 102400, 8192, maxMessageBytes: 4, 104857600);
        var tooLarge = await ServeAsync(new UnitTestStompAuthenticationPolicy(), limits, StompTestSession.AliceConnect12 + "SEND\ndestination:/topic/a\n\n0123456789\0");
        var refusal = NewConnection();
        await new StompServer(new UnitTestStompAuthenticationPolicy(), NewBus()).WriteRefusalAsync(refusal, ConnectionRefusal.TooManyConnections, TestContext.CancellationToken);

        AssertNothingPlanted(tooLarge);
        AssertNothingPlanted(Encoding.UTF8.GetString(refusal.WrittenBytes));
    }

    private Task<string> ServeAsync(IAuthenticationPolicy policy, string inbound) => ServeAsync(policy, ExchangeLimits.Default, inbound);

    private async Task<string> ServeAsync(IAuthenticationPolicy policy, ExchangeLimits limits, string inbound)
    {
        var connection = NewConnection(inbound);
        await new StompServer(policy, NewBus()).ServeAsync(connection, Context() with { Limits = limits });
        return Encoding.UTF8.GetString(connection.WrittenBytes);
    }

    private static Surl.MessageBus.MessageBus NewBus() => new(TimeProvider.System);

    private static InMemoryConnection NewConnection(params string[] chunks) =>
        new(chunks.Select(chunk => (ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes(chunk)), new IPEndPoint(IPAddress.Loopback, 61613));

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("stomp", "127.0.0.1", 61613).WithBoundPort(61613),
        new IPEndPoint(IPAddress.Loopback, 61613),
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
