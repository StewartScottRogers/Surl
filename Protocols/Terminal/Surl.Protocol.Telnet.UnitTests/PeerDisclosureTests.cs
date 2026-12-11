using System.Net;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Telnet;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the TELNET server plants a path, a user name, an exception message and a version
/// string behind its failure paths and sends the peer none of them. TELNET has no login, no object and no
/// store, so its failure paths are a refused option, a line or subnegotiation past the limit, and an internal
/// fault (a fault plan or a connection that throws).
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const byte Iac = 255;
    private const byte Will = 251;
    private const byte Sb = 250;
    private const byte Se = 240;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedOption_SendsNoPlantedValue()
    {
        var written = await ServeAsync([[Iac, Will, 99, Iac, Will, 1, .. "quit\n"u8]]);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
    }

    [TestMethod]
    public async Task LineAndSubnegotiationPastTheLimit_SendNoPlantedValue()
    {
        var line = await ServeAsync([PeerLine()], maxLineBytes: 6);
        var subnegotiation = await ServeAsync([[Iac, Sb, 24, 0, .. "abcdefgh"u8, Iac, Se]], maxLineBytes: 4);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(line));
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(subnegotiation));
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedText_SendsNoPlantedValue()
    {
        var connection = new InMemoryConnection([new ReadOnlyMemory<byte>("hello\n"u8.ToArray())], peerHalfClosesWhenExhausted: false);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new TelnetProtocolServer().ServeAsync(connection, Context(CancellationToken.None) with { Faults = new ThrowingFaultPlan() }));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ErrorRuleThatDoesNotFit_SendsNoPlantedValue()
    {
        var rule = new FaultRule("f1", FaultKind.Error) { Scheme = "telnet", Reply = "two\r\nlines" };

        var written = await ServeAsync([PeerLine()], new ScriptedFaultPlan(rule));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
    }

    [TestMethod]
    public async Task ConnectionThatThrowsPlantedText_SendsNoPlantedValue()
    {
        var inner = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var connection = new ReadThrowingConnection(inner);

        await Assert.ThrowsExactlyAsync<IOException>(() => new TelnetProtocolServer().ServeAsync(connection, Context(CancellationToken.None)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(inner.WrittenBytes));
    }

    // A line the peer sends is the peer's own text, so the line itself carries no planted value.
    private static byte[] PeerLine() => "abcdefghijklmnop\nnever\n"u8.ToArray();

    private async Task<byte[]> ServeAsync(byte[][] chunks, IFaultPlan? faults = null, long maxLineBytes = 8192)
    {
        var connection = new InMemoryConnection(chunks.Select(chunk => new ReadOnlyMemory<byte>(chunk)), peerHalfClosesWhenExhausted: true);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var context = Context(timeout.Token) with { Limits = ExchangeLimits.Default with { MaxLineBytes = maxLineBytes } };

        await new TelnetProtocolServer().ServeAsync(connection, faults is null ? context : context with { Faults = faults });

        return connection.WrittenBytes;
    }

    private static ExchangeContext Context(CancellationToken cancellationToken) => new(
        1,
        new ListenUrl("telnet", "127.0.0.1", 18623).WithBoundPort(18623),
        new IPEndPoint(IPAddress.Loopback, 18623),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        TimeProvider.System,
        cancellationToken);

    private sealed class ThrowingFaultPlan : IFaultPlan
    {
        public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(PlantedPeerSecrets.ExceptionMessage + PlantedPeerSecrets.WindowsPath);
    }

    private sealed class ReadThrowingConnection(InMemoryConnection inner) : IConnection
    {
        public EndPoint LocalEndPoint => inner.LocalEndPoint;

        public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

        public TlsSession? TlsSession => inner.TlsSession;

        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
            throw new IOException(PlantedPeerSecrets.PosixPath + " " + PlantedPeerSecrets.UserName);

        public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => inner.WriteAsync(bytes, cancellationToken);

        public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

        public void Abort() => inner.Abort();

        public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
