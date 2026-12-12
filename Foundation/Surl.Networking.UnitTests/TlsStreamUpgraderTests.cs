using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// <see cref="TlsStreamUpgrader"/> (BL-2792, ADR-0219 decision 5): the server handshake a listener runs, over a stream that is not a
/// socket, with an <see cref="SslStream"/> client in the test over an in-memory duplex pipe.
/// </summary>
[TestClass]
public sealed class TlsStreamUpgraderTests
{
    private static readonly FixedTimeProvider Time = new(TestCertificates.Now);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Constructor_NoSettings_IsRefused() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new TlsStreamUpgrader(null!));

    [TestMethod]
    public async Task UpgradeAsync_NoTransportOrListenUrl_IsRefused()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var upgrader = new TlsStreamUpgrader(settings);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => upgrader.UpgradeAsync(null!, new ListenUrl("https", "127.0.0.1", 443), TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => upgrader.UpgradeAsync(Stream.Null, null!, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task UpgradeAsync_AnHttpsListenUrl_ServesTheCertificateOffersHttp11AndCarriesPlaintext()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var upgrader = new TlsStreamUpgrader(settings);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        await using var _s = server;
        await using var _c = clientTransport;

        var upgrade = upgrader.UpgradeAsync(server, new ListenUrl("https", "127.0.0.1", 443), TestContext.CancellationToken);
        await using var client = new SslStream(clientTransport, leaveInnerStreamOpen: true);
        await client.AuthenticateAsClientAsync(ClientOptions(), TestContext.CancellationToken);
        var result = await upgrade;
        await using var secured = result.SecuredStream;

        Assert.AreEqual(certificate.Thumbprint, client.RemoteCertificate!.GetCertHashString());
        Assert.AreEqual("http/1.1", result.Session.ApplicationProtocol);
        Assert.AreEqual("localhost", result.Session.ServerName);
        await client.WriteAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);
        var received = new byte[16];
        var count = await secured.ReadAsync(received, TestContext.CancellationToken);
        Assert.AreEqual("ping", Encoding.ASCII.GetString(received, 0, count));
        await secured.WriteAsync(Encoding.ASCII.GetBytes("pong"), TestContext.CancellationToken);
        count = await client.ReadAsync(received, TestContext.CancellationToken);
        Assert.AreEqual("pong", Encoding.ASCII.GetString(received, 0, count));
    }

    [TestMethod]
    public async Task UpgradeAsync_SendCloseNotify_EndsTheClientsReadOfTheSecuredStream()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var upgrader = new TlsStreamUpgrader(settings);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        await using var _s = server;
        await using var _c = clientTransport;
        var upgrade = upgrader.UpgradeAsync(server, new ListenUrl("https", "127.0.0.1", 443), TestContext.CancellationToken);
        await using var client = new SslStream(clientTransport, leaveInnerStreamOpen: true);
        await client.AuthenticateAsClientAsync(ClientOptions(), TestContext.CancellationToken);
        var result = await upgrade;
        await using var secured = result.SecuredStream;

        await result.SendCloseNotifyAsync(TestContext.CancellationToken);
        var count = await client.ReadAsync(new byte[4], TestContext.CancellationToken);

        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public async Task UpgradeAsync_ClientThatSendsNoTlsAndCloses_IsATlsHandshakeException()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var upgrader = new TlsStreamUpgrader(settings);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        await using var _s = server;
        await using var _c = clientTransport;
        await clientTransport.WriteAsync(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\n\r\n"), TestContext.CancellationToken);
        clientTransport.CompleteWrites();

        await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => upgrader.UpgradeAsync(server, new ListenUrl("https", "127.0.0.1", 443), TestContext.CancellationToken));
    }

    private static SslClientAuthenticationOptions ClientOptions() =>
        new()
        {
            TargetHost = "localhost",
            ApplicationProtocols = [SslApplicationProtocol.Http11],
            RemoteCertificateValidationCallback = (_, _, _, _) => true,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
        };
}
