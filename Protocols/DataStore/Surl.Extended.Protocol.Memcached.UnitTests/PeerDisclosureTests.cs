using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// What a peer may learn (NFR-019, ADR-0207 layer 2): behind the memcached server's failure paths - a refused login,
/// bad lines, <c>stats</c>, a fault in the login check or the fault plan carrying a planted path, user name, message
/// and version, and a limit refusal - no byte it writes holds a value of <see cref="PlantedPeerSecrets"/>. The version
/// in the <c>version</c> and <c>stats</c> replies is the server's own constant.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Planted = $"{PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedLoginAndCommandBeforeLogin_TellThePeerNothingPlanted()
    {
        var server = new MemcachedTestServer(anonymous: false);

        var written = await server.SendAsync(
            "get k\r\nset auth 0 0 11\r\nalice wrong\r\nset auth 0 0 6\r\nnobody\r\n", TestContext.CancellationToken);

        AssertNothingPlanted(written);
    }

    [TestMethod]
    public async Task BadLinesStatisticsAndVersion_TellThePeerNothingPlanted()
    {
        var written = await new MemcachedTestServer().SendAsync(
            "nosuch\r\nget " + new string('k', 251) + "\r\ndelete a b c\r\nincr missing x\r\nset k 0 0 1\r\nvalue\r\nstats\r\nversion\r\n",
            TestContext.CancellationToken);

        AssertNothingPlanted(written);
    }

    [TestMethod]
    public async Task LoginCheckThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var server = new MemcachedTestServer();
        var throwing = new MemcachedServer(
            new MemcachedServerOptions(), new ThrowingPolicy(), new ThrowingPolicy(), server.Items, server.Clock);
        var connection = MemcachedTestServer.Connection("set auth 0 0 12\r\nalice s3cret\r\n");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => throwing.ServeAsync(connection, server.Context(TestContext.CancellationToken)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var server = new MemcachedTestServer { Faults = new ThrowingFaultPlan() };
        var connection = MemcachedTestServer.Connection("get k\r\n");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => server.Server.ServeAsync(connection, server.Context(TestContext.CancellationToken)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task LimitRefusals_TellThePeerNothingPlanted()
    {
        var tooLongLogin = await new MemcachedTestServer(anonymous: false).SendAsync("set auth 0 0 16385\r\n", TestContext.CancellationToken);
        var tooLargeValue = await new MemcachedTestServer(maxUploadBytes: 1).SendAsync("set k 0 0 2\r\nvv\r\n", TestContext.CancellationToken);
        var refusal = MemcachedTestServer.Connection(string.Empty);
        await new MemcachedTestServer().Server.WriteRefusalAsync(refusal, ConnectionRefusal.TooManyConnections, TestContext.CancellationToken);

        AssertNothingPlanted(tooLongLogin);
        AssertNothingPlanted(tooLargeValue);
        AssertNothingPlanted(MemcachedTestServer.Written(refusal));
    }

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
