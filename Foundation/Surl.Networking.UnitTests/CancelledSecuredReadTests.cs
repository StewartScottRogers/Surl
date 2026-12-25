using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// A cancelled read of a secured stream (BL-3011): .NET does not say an <see cref="SslStream"/> may
/// be read again after one of its reads was cancelled, so no stream <c>Surl.Networking</c> hands out
/// ever cancels one. Real <see cref="SslStream"/> handshakes over an in-memory duplex pipe, which
/// counts the reads cancelled under TLS; no socket is opened.
/// </summary>
[TestClass]
public sealed class CancelledSecuredReadTests
{
    private static readonly IPEndPoint Local = new(IPAddress.Loopback, 443);
    private static readonly IPEndPoint Remote = new(IPAddress.Loopback, 50000);
    private static readonly FixedTimeProvider Time = new(TestCertificates.Now);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadAsync_CancelledOnAnAcceptedSecuredConnection_CancelsNothingUnderTlsAndTheNextReadGetsTheBytes()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        await using var connection = Connection(settings, server);
        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        await using var client = await ClientAsync(clientTransport);
        await upgrade;

        await CancelAReadAsync((buffer, token) => connection.ReadAsync(buffer, token));
        await client.WriteAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);

        Assert.AreEqual("ping", await ReadTextAsync((buffer, token) => connection.ReadAsync(buffer, token)));
        Assert.AreEqual(0, server.CancelledReadCount);
    }

    [TestMethod]
    public async Task ReadAsync_CancelledOnAnUpgradedStream_CancelsNothingUnderTlsAndTheNextReadGetsTheBytes()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        await using var _ = server;
        var upgrade = new TlsStreamUpgrader(settings).UpgradeAsync(server, new ListenUrl("https", "127.0.0.1", 443), TestContext.CancellationToken);
        await using var client = await ClientAsync(clientTransport);
        await using var secured = (await upgrade).SecuredStream;

        await CancelAReadAsync(secured.ReadAsync);
        await client.WriteAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);

        Assert.AreEqual("ping", await ReadTextAsync(secured.ReadAsync));
        Assert.AreEqual(0, server.CancelledReadCount);
    }

    [TestMethod]
    public async Task ReadAsync_CancelledOnASecuredOriginConnection_CancelsNothingUnderTlsAndTheNextReadGetsTheBytes()
    {
        using var ephemeral = TestCertificates.CreateEcdsaServerCertificate();
        using var certificate = X509CertificateLoader.LoadPkcs12(
            ephemeral.Export(X509ContentType.Pkcs12), null, ServerCertificateImport.KeyStorageFlagsFor(OperatingSystem.IsLinux()));
        var transport = InMemoryDataTransport.Create(Remote, Local);
        var sockets = new FakeOriginSockets
        {
            Resolve = (_, _) => Task.FromResult(new[] { IPAddress.Loopback }),
            Connect = (_, _) => Task.FromResult(transport.Transport),
        };
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], Time, sockets);
        await using var origin = new SslStream(transport.Client, leaveInnerStreamOpen: true);
        var serving = origin.AuthenticateAsServerAsync(
            new SslServerAuthenticationOptions { ServerCertificate = certificate }, TestContext.CancellationToken);
        await using var connection = await connector.ConnectAsync(
            "localhost", 443, "localhost", false, TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        await serving;

        await CancelAReadAsync((buffer, token) => connection.ReadAsync(buffer, token));
        await origin.WriteAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);

        Assert.AreEqual("ping", await ReadTextAsync((buffer, token) => connection.ReadAsync(buffer, token)));
        Assert.AreEqual(0, ((InMemoryDuplexStream)transport.Transport.Stream).CancelledReadCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DisposeAsync_AfterACancelledSecuredRead_WaitsForThatReadThenDiscardsUnderTls(bool clientSendsBeforeClosing)
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        var connection = Connection(settings, server);
        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        await using var client = await ClientAsync(clientTransport);
        await upgrade;
        await CancelAReadAsync((buffer, token) => connection.ReadAsync(buffer, token));

        var disposing = connection.DisposeAsync().AsTask();
        if (clientSendsBeforeClosing)
        {
            await client.WriteAsync(new byte[64], TestContext.CancellationToken);
        }

        clientTransport.CompleteWrites();
        await disposing;

        Assert.AreEqual(1, server.DisposeCount);
        Assert.AreEqual(0, server.CancelledReadCount);
    }

    private static StreamConnection Connection(ServerTlsSettings settings, InMemoryDuplexStream server) =>
        new(
            server,
            Local,
            Remote,
            new InMemoryOnlyControl(server),
            ServerTlsHandshake.ForListener(settings, new ListenUrl("https", "127.0.0.1", 443)));

    private async Task<SslStream> ClientAsync(InMemoryDuplexStream transport)
    {
        var client = new SslStream(transport, leaveInnerStreamOpen: true);
        await client.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions
            {
                TargetHost = "localhost",
                RemoteCertificateValidationCallback = (_, _, _, _) => true,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            },
            TestContext.CancellationToken);

        return client;
    }

    private async Task CancelAReadAsync(Func<Memory<byte>, CancellationToken, ValueTask<int>> readAsync)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var read = readAsync(new byte[16], cancellation.Token).AsTask();
        Assert.IsFalse(read.IsCompleted);

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => read);
    }

    private async Task<string> ReadTextAsync(Func<Memory<byte>, CancellationToken, ValueTask<int>> readAsync)
    {
        var buffer = new byte[16];
        var count = await readAsync(buffer, TestContext.CancellationToken);

        return Encoding.ASCII.GetString(buffer, 0, count);
    }

    private sealed class InMemoryOnlyControl(InMemoryDuplexStream stream) : IConnectionTransportControl
    {
        public void ShutdownSend() => stream.CompleteWrites();

        public void ResetAndClose() => stream.Dispose();
    }
}
