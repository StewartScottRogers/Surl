using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Redis.RedisTestExchanges;

namespace Surl.Extended.Protocol.Redis;

/// <summary>
/// What a peer may learn (NFR-019, ADR-0207 layer 2): behind the Redis server's failure paths - a refused
/// login, a missing key, a fault in the login check or the fault plan carrying a planted path, user name,
/// message and version, and a limit refusal - no byte it writes holds a value of
/// <see cref="PlantedPeerSecrets"/>. The version in the <c>HELLO</c> reply is the server's own constant.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Planted = $"{PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedLoginAndCommandBeforeLogin_TellThePeerNothingPlanted()
    {
        var written = await ServeAsync(new UnitTestRedisAuthenticationPolicy(false), Command("GET", "k"), Command("AUTH", "alice", "wrong"), Command("AUTH", "nobody", "wrong"));

        AssertNothingPlanted(written);
    }

    [TestMethod]
    public async Task MissingKeyWrongTypeAndUnknownCommand_TellThePeerNothingPlanted()
    {
        var written = await ServeAsync(
            new UnitTestRedisAuthenticationPolicy(true),
            Command("GET", "missing"), Command("RPUSH", "list", "a"), Command("GET", "list"), Command("NOSUCH", "x"), Command("CLIENT", "NOSUCH"));

        AssertNothingPlanted(written);
    }

    [TestMethod]
    public async Task HelloReply_HoldsOnlyTheServersOwnVersionConstant()
    {
        var written = await ServeAsync(new UnitTestRedisAuthenticationPolicy(true), Command("HELLO", "3"), Command("INFO"));

        AssertNothingPlanted(written);
    }

    [TestMethod]
    public async Task LoginCheckThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = Connection([Command("AUTH", "alice", "secret")]);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new RedisServer(new ThrowingPolicy()).ServeAsync(connection, Context(TestContext.CancellationToken)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = Connection([Command("PING"), Command("GET", "k")]);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new RedisServer(new UnitTestRedisAuthenticationPolicy(true)).ServeAsync(connection, Context(TestContext.CancellationToken) with { Faults = new ThrowingFaultPlan() }));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task LimitRefusals_TellThePeerNothingPlanted()
    {
        var tooManyElements = await ServeAsync(new UnitTestRedisAuthenticationPolicy(false), Command([.. Enumerable.Repeat("x", 11)]));
        var tooLongBulk = await ServeAsync(new UnitTestRedisAuthenticationPolicy(false), Command("AUTH", new string('p', 16385)));
        var tooLongLine = await ServeAsync(
            new UnitTestRedisAuthenticationPolicy(true), ExchangeLimits.Default with { MaxLineBytes = 32 }, "PING 0123456789abcdef0123456789abcdef0123456789abcdef\r\n");
        var refusal = Connection([]);
        await new RedisServer(new UnitTestRedisAuthenticationPolicy(true)).WriteRefusalAsync(refusal, ConnectionRefusal.TooManyConnections, TestContext.CancellationToken);

        AssertNothingPlanted(tooManyElements);
        AssertNothingPlanted(tooLongBulk);
        AssertNothingPlanted(tooLongLine);
        AssertNothingPlanted(Written(refusal));
    }

    private Task<string> ServeAsync(IAuthenticationPolicy policy, params string[] inbound) =>
        ServeAsync(policy, ExchangeLimits.Default, inbound);

    private async Task<string> ServeAsync(IAuthenticationPolicy policy, ExchangeLimits limits, params string[] inbound)
    {
        var connection = Connection(inbound);
        await new RedisServer(policy).ServeAsync(connection, Context(TestContext.CancellationToken, limits: limits));
        return Written(connection);
    }

    private static void AssertNothingPlanted(string written)
    {
        Assert.IsNotEmpty(written);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(Encoding.Latin1.GetBytes(written)), "A planted value reached the peer: " + written);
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
