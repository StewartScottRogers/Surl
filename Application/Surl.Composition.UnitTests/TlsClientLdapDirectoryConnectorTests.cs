using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Surl.Authentication;
using Surl.Networking;

namespace Surl.Composition;

/// <summary>
/// <see cref="TlsClientLdapDirectoryConnector"/> over loopback sockets (ADR-0149 decision 11; BL-673): the clear
/// connection, an unreachable directory as an <see cref="IOException"/> and a refused handshake as an
/// <see cref="AuthenticationException"/>. They open loopback sockets on port 0, so they run with the fast tests.
/// </summary>
[TestClass]
public sealed class TlsClientLdapDirectoryConnectorTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ConnectAsync_AClearDirectory_GivesItsStream()
    {
        using var listener = Listen(out var port);
        var accepting = listener.AcceptTcpClientAsync(TestContext.CancellationToken).AsTask();

        await using var connection = await Connector().ConnectAsync(new LdapDirectoryEndpoint("127.0.0.1", port, UseTls: false), TestContext.CancellationToken);
        using var server = await accepting;
        await connection.Stream.WriteAsync(new byte[] { 7 }, TestContext.CancellationToken);
        var received = new byte[1];
        await server.GetStream().ReadExactlyAsync(received, TestContext.CancellationToken);

        Assert.AreEqual(7, received[0]);
    }

    [TestMethod]
    public async Task ConnectAsync_NothingListening_IsAnIOException()
    {
        using var boundButNotListening = BindWithoutListening(out var port);

        await Assert.ThrowsAsync<IOException>(
            async () => await Connector().ConnectAsync(new LdapDirectoryEndpoint("127.0.0.1", port, UseTls: false), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ConnectAsync_ADirectoryThatRefusesTheHandshake_IsAnAuthenticationException()
    {
        using var listener = Listen(out var port);
        var closing = CloseNextConnectionAsync(listener);

        await Assert.ThrowsExactlyAsync<AuthenticationException>(
            async () => await Connector().ConnectAsync(new LdapDirectoryEndpoint("127.0.0.1", port, UseTls: true), TestContext.CancellationToken));
        await closing;
    }

    [TestMethod]
    public async Task StartTlsAsync_ADirectoryThatRefusesTheHandshake_IsAnAuthenticationException()
    {
        using var listener = Listen(out var port);
        var closing = CloseNextConnectionAsync(listener);
        await using var connection = await Connector().ConnectAsync(new LdapDirectoryEndpoint("127.0.0.1", port, UseTls: false), TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<AuthenticationException>(async () => await connection.StartTlsAsync(TestContext.CancellationToken));
        await closing;
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.OSX)]
    public async Task ConnectAsync_NothingListening_ReachesTheCallerAsARefusedTlsClientException()
    {
        using var boundButNotListening = BindWithoutListening(out var port);

        var exception = await Assert.ThrowsExactlyAsync<TlsClientException>(
            async () => await Connector().ConnectAsync(new LdapDirectoryEndpoint("127.0.0.1", port, UseTls: false), TestContext.CancellationToken));

        Assert.AreEqual(TlsClientFailure.Refused, exception.Failure);
    }

    // macOS does not answer a connect to a bound, never-listening socket with a reset: the connect
    // waits until the connector's timeout, or (seen under load in CI) fails with a socket error other than a
    // refusal, which TlsClientConnector maps to Unreachable. So there the failure is a refusal, a timeout or
    // unreachable, never a TLS failure.
    [TestMethod]
    [OSCondition(OperatingSystems.OSX)]
    public async Task ConnectAsync_NothingListeningOnMacOs_ReachesTheCallerAsARefusedTimedOutOrUnreachableTlsClientException()
    {
        using var boundButNotListening = BindWithoutListening(out var port);

        var exception = await Assert.ThrowsExactlyAsync<TlsClientException>(
            async () => await Connector().ConnectAsync(new LdapDirectoryEndpoint("127.0.0.1", port, UseTls: false), TestContext.CancellationToken));

        Assert.IsTrue(
            exception.Failure is TlsClientFailure.Refused or TlsClientFailure.TimedOut or TlsClientFailure.Unreachable,
            $"Expected Refused, TimedOut or Unreachable but was {exception.Failure}.");
    }

    [TestMethod]
    public async Task StartTlsAsync_ADirectoryWhoseCertificateIsTrusted_CarriesBytesOverTls()
    {
        using var certificate = ServerCertificate("localhost");
        using var listener = Listen(out var port);
        var serving = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync(TestContext.CancellationToken);
            await using var tls = new SslStream(client.GetStream());
            await tls.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions { ServerCertificate = certificate }, TestContext.CancellationToken);
            var received = new byte[1];
            await tls.ReadExactlyAsync(received, TestContext.CancellationToken);
            await tls.WriteAsync(received, TestContext.CancellationToken);
        }, TestContext.CancellationToken);
        var connector = new TlsClientLdapDirectoryConnector(new TlsClientConnector([certificate]), TimeSpan.FromSeconds(10));
        await using var connection = await connector.ConnectAsync(new LdapDirectoryEndpoint("127.0.0.1", port, UseTls: false), TestContext.CancellationToken);

        await connection.StartTlsAsync(TestContext.CancellationToken);
        await connection.Stream.WriteAsync(new byte[] { 9 }, TestContext.CancellationToken);
        var echoed = new byte[1];
        await connection.Stream.ReadExactlyAsync(echoed, TestContext.CancellationToken);
        await serving;

        Assert.AreEqual(9, echoed[0]);
    }

    [TestMethod]
    public async Task ConnectAsync_ACertificateNothingTrusts_IsAnAuthenticationException()
    {
        using var certificate = ServerCertificate("localhost");
        using var listener = Listen(out var port);
        var serving = ServeHandshakeAsync(listener, certificate);

        await Assert.ThrowsExactlyAsync<AuthenticationException>(
            async () => await Connector().ConnectAsync(new LdapDirectoryEndpoint("127.0.0.1", port, UseTls: true), TestContext.CancellationToken));
        await serving;
    }

    [TestMethod]
    public async Task ConnectAsync_ACertificateNotNamingTheHost_IsAnAuthenticationException()
    {
        using var certificate = ServerCertificate("other.example", includeLoopbackAddress: false);
        using var listener = Listen(out var port);
        var serving = ServeHandshakeAsync(listener, certificate);
        var connector = new TlsClientLdapDirectoryConnector(new TlsClientConnector([certificate]), TimeSpan.FromSeconds(10));

        await Assert.ThrowsExactlyAsync<AuthenticationException>(
            async () => await connector.ConnectAsync(new LdapDirectoryEndpoint("127.0.0.1", port, UseTls: true), TestContext.CancellationToken));
        await serving;
    }

    [TestMethod]
    public async Task ConnectAsync_NullEndpoint_Throws() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            async () => await Connector().ConnectAsync(null!, TestContext.CancellationToken));

    private static TlsClientLdapDirectoryConnector Connector() =>
        new(new TlsClientConnector([]), TimeSpan.FromSeconds(10));

    private static TcpListener Listen(out int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        port = ((IPEndPoint)listener.LocalEndpoint).Port;
        return listener;
    }

    /// <summary>
    /// Holds a loopback port that nothing listens on. The socket stays bound for the whole test, so no other process
    /// can take the port, and a connect to a bound socket that never called Listen is refused on every platform.
    /// (Stopping a listener and connecting to its freed port is not certain: another process may bind it in between.)
    /// </summary>
    private static Socket BindWithoutListening(out int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        port = ((IPEndPoint)socket.LocalEndPoint!).Port;
        return socket;
    }

    private static X509Certificate2 ServerCertificate(string dnsName, bool includeLoopbackAddress = true)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={dnsName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(dnsName);
        if (includeLoopbackAddress)
        {
            names.AddIpAddress(IPAddress.Loopback);
        }

        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var selfSigned = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        return X509CertificateLoader.LoadPkcs12(selfSigned.Export(X509ContentType.Pkcs12), null);
    }

    private async Task ServeHandshakeAsync(TcpListener listener, X509Certificate2 certificate)
    {
        using var client = await listener.AcceptTcpClientAsync(TestContext.CancellationToken);
        await using var tls = new SslStream(client.GetStream());
        try
        {
            await tls.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions { ServerCertificate = certificate }, TestContext.CancellationToken);
        }
        catch (Exception exception) when (exception is IOException or AuthenticationException)
        {
            // The client refuses the certificate and walks away; that is what these tests ask for.
        }
    }

    private async Task CloseNextConnectionAsync(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync(TestContext.CancellationToken);
    }
}
