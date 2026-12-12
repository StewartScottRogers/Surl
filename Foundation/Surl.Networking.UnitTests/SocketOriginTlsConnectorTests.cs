using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// <see cref="SocketOriginTlsConnector"/> (ADR-0222, decision 4; BL-2805) against an in-process
/// <see cref="SslStream"/> server over an in-memory pipe, with the clock on fixed or manual time providers, so no
/// name is resolved and no socket opened; the last tests repeat the main cases over a real loopback socket.
/// </summary>
[TestClass]
public sealed class SocketOriginTlsConnectorTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly FixedTimeProvider Time = new(TestCertificates.Now);
    private static readonly IPEndPoint ServerEnd = new(IPAddress.Loopback, 443);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ConnectAsync_VerifyAndCertificateTrustedByGivenCertificate_CarriesBytesOverTlsWithHttp11Alpn()
    {
        using var certificate = ServerCertificate("origin.example");
        var (sockets, server) = SocketsToServer();
        var negotiated = new TaskCompletionSource<SslApplicationProtocol>();
        var serving = ServeAsync(server, certificate, async stream =>
        {
            negotiated.SetResult(stream.NegotiatedApplicationProtocol);
            await Echo(stream, 4);
        });
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [certificate], Time, sockets);

        var connection = await connector.ConnectAsync("localhost", 443, "origin.example", true, Timeout, TestContext.CancellationToken);
        await connection.WriteAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);
        var echoed = new byte[4];
        await ReadExactlyAsync(connection, echoed);
        await serving;

        Assert.AreEqual("ping", Encoding.ASCII.GetString(echoed));
        Assert.AreEqual(SslApplicationProtocol.Http11, await negotiated.Task);
        Assert.AreEqual(ServerEnd, connection.RemoteEndPoint);
        connection.Abort();
    }

    [TestMethod]
    public async Task ConnectAsync_NoVerifyAndCertificateTrustedByNothingAndNamingAnotherHost_IsAccepted()
    {
        using var certificate = ServerCertificate("other.example");
        var (sockets, server) = SocketsToServer();
        var serving = ServeAsync(server, certificate, _ => Task.CompletedTask);
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], Time, sockets);

        var connection = await connector.ConnectAsync("localhost", 443, "origin.example", false, Timeout, TestContext.CancellationToken);
        await serving;

        Assert.IsNotNull(connection);
        connection.Abort();
    }

    [TestMethod]
    public async Task ConnectAsync_VerifyAndCertificateTrustedByNothing_IsTlsHandshakeFailedNamingTheUntrustedCertificate()
    {
        using var certificate = ServerCertificate("origin.example");
        var (sockets, server) = SocketsToServer();
        _ = ServeAsync(server, certificate, _ => Task.CompletedTask).ContinueWith(_ => { }, TaskScheduler.Default);
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], Time, sockets);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("localhost", 443, "origin.example", true, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.TlsHandshakeFailed, exception.Failure);
        StringAssert.Contains(exception.Message, nameof(TlsClientFailure.UntrustedCertificate));
        StringAssert.Contains(exception.Message, "localhost:443");
    }

    [TestMethod]
    public async Task ConnectAsync_VerifyAndCertificateNotNamingTheServerName_IsTlsHandshakeFailed()
    {
        using var certificate = ServerCertificate("other.example");
        var (sockets, server) = SocketsToServer();
        _ = ServeAsync(server, certificate, _ => Task.CompletedTask).ContinueWith(_ => { }, TaskScheduler.Default);
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [certificate], Time, sockets);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("localhost", 443, "origin.example", true, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.TlsHandshakeFailed, exception.Failure);
        StringAssert.Contains(exception.Message, nameof(TlsClientFailure.CertificateNameMismatch));
    }

    [TestMethod]
    public async Task ConnectAsync_OriginClosesDuringTheHandshake_IsTlsHandshakeFailed()
    {
        var (sockets, server) = SocketsToServer();
        server.Dispose();
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], Time, sockets);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("localhost", 443, "origin.example", false, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.TlsHandshakeFailed, exception.Failure);
        StringAssert.Contains(exception.Message, "handshake failed");
        Assert.IsNotNull(exception.InnerException);
    }

    [TestMethod]
    public async Task ConnectAsync_OriginNeverAnswersTheHandshake_IsTimedOut()
    {
        var time = new ManualTimeProvider();
        var (sockets, _) = SocketsToServer();
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], time, sockets);

        var connect = connector.ConnectAsync("localhost", 443, "origin.example", false, Timeout, TestContext.CancellationToken).AsTask();
        await time.FirstTimerCreated;
        time.Advance(Timeout);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(() => connect);
        Assert.AreEqual(OriginConnectionFailure.TimedOut, exception.Failure);
        StringAssert.Contains(exception.Message, "localhost:443");
    }

    [TestMethod]
    public async Task ConnectAsync_CallerCancelsTheHandshake_ThrowsOperationCanceled()
    {
        var (sockets, _) = SocketsToServer();
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], Time, sockets);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => connector.ConnectAsync("localhost", 443, "origin.example", false, Timeout, new CancellationToken(canceled: true)).AsTask());
    }

    [TestMethod]
    public async Task ConnectAsync_NameResolvesOnlyToForbiddenAddresses_IsNotAllowedWithoutConnecting()
    {
        var sockets = new FakeOriginSockets { Resolve = Resolves("192.0.2.1") };
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], Time, sockets);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("rebound.example", 443, "rebound.example", false, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.NotAllowed, exception.Failure);
        Assert.IsEmpty(sockets.ConnectTargets);
    }

    [TestMethod]
    public async Task ConnectAsync_TheInstancesOwnEndPoint_IsNotAllowed()
    {
        var sockets = new FakeOriginSockets { Resolve = Resolves("127.0.0.1") };
        var connector = new SocketOriginTlsConnector(
            AllowedOriginRule.LoopbackOnly.WithProxyEndPoint(ServerEnd), [], Time, sockets);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("127.0.0.1", ServerEnd.Port, "localhost", false, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.NotAllowed, exception.Failure);
    }

    [TestMethod]
    public async Task ConnectAsync_ResolutionFails_IsHostNotFound()
    {
        var sockets = new FakeOriginSockets { Resolve = (_, _) => throw new SocketException((int)SocketError.HostNotFound) };
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], Time, sockets);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("nowhere.invalid", 443, "nowhere.invalid", true, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.HostNotFound, exception.Failure);
    }

    [TestMethod]
    [DataRow(SocketError.ConnectionRefused, OriginConnectionFailure.Refused)]
    [DataRow(SocketError.HostUnreachable, OriginConnectionFailure.Unreachable)]
    public async Task ConnectAsync_EveryAddressFails_ReportsTheLastFailure(SocketError error, OriginConnectionFailure expected)
    {
        var sockets = new FakeOriginSockets
        {
            Resolve = Resolves("::1", "127.0.0.1"),
            Connect = (_, _) => throw new SocketException((int)error),
        };
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], Time, sockets);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("localhost", 443, "localhost", true, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(expected, exception.Failure);
        Assert.HasCount(2, sockets.ConnectTargets);
    }

    [TestMethod]
    public async Task ConnectAsync_BadArguments_AreRefused()
    {
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, [], Time, new FakeOriginSockets());

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => connector.ConnectAsync("", 443, "n", true, Timeout, TestContext.CancellationToken).AsTask());
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => connector.ConnectAsync("h", 443, "", true, Timeout, TestContext.CancellationToken).AsTask());
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => connector.ConnectAsync("h", 0, "n", true, Timeout, TestContext.CancellationToken).AsTask());
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => connector.ConnectAsync("h", 65536, "n", true, Timeout, TestContext.CancellationToken).AsTask());
        Assert.ThrowsExactly<ArgumentNullException>(() => new SocketOriginTlsConnector(null!));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ConnectAsync_RealLoopbackSocket_ShakesHandsAndCarriesBytes(bool verify)
    {
        using var certificate = ServerCertificate("localhost");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serving = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync(TestContext.CancellationToken);
            await using var tls = new SslStream(client.GetStream());
            await tls.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions { ServerCertificate = certificate, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 },
                TestContext.CancellationToken);
            await Echo(tls, 4);
        }, TestContext.CancellationToken);
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly, verify ? [certificate] : null);

        var connection = await connector.ConnectAsync("127.0.0.1", port, "localhost", verify, System.Threading.Timeout.InfiniteTimeSpan, TestContext.CancellationToken);
        await connection.WriteAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);
        var echoed = new byte[4];
        await ReadExactlyAsync(connection, echoed);
        await serving;

        Assert.AreEqual("ping", Encoding.ASCII.GetString(echoed));
        connection.Abort();
    }

    [TestMethod]
    public async Task ConnectAsync_RealLoopbackSocketWithUntrustedCertificate_VerifyRefusesAndNoVerifyAccepts()
    {
        using var certificate = ServerCertificate("localhost");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serving = Task.Run(async () =>
        {
            for (var accepted = 0; accepted < 2; accepted++)
            {
                using var client = await listener.AcceptTcpClientAsync(TestContext.CancellationToken);
                await using var tls = new SslStream(client.GetStream());

                try
                {
                    await tls.AuthenticateAsServerAsync(
                        new SslServerAuthenticationOptions { ServerCertificate = certificate, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 },
                        TestContext.CancellationToken);
                }
                catch (Exception exception) when (exception is AuthenticationException or IOException)
                {
                    // The verifying client walked away; the next accept is the unverifying one.
                }
            }
        }, TestContext.CancellationToken);
        var connector = new SocketOriginTlsConnector(AllowedOriginRule.LoopbackOnly);

        var refused = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("127.0.0.1", port, "localhost", true, System.Threading.Timeout.InfiniteTimeSpan, TestContext.CancellationToken).AsTask());
        var accepted = await connector.ConnectAsync("127.0.0.1", port, "localhost", false, System.Threading.Timeout.InfiniteTimeSpan, TestContext.CancellationToken);
        await serving;

        Assert.AreEqual(OriginConnectionFailure.TlsHandshakeFailed, refused.Failure);
        accepted.Abort();
    }

    private (FakeOriginSockets Sockets, InMemoryDuplexStream Server) SocketsToServer()
    {
        var transport = InMemoryDataTransport.Create(ServerEnd, ServerEnd);

        return (
            new FakeOriginSockets
            {
                Resolve = Resolves("127.0.0.1"),
                Connect = (_, _) => Task.FromResult(transport.Transport),
            },
            transport.Client);
    }

    private Task ServeAsync(Stream pipe, X509Certificate2 certificate, Func<SslStream, Task> afterHandshake) =>
        Task.Run(async () =>
        {
            await using var tls = new SslStream(pipe, leaveInnerStreamOpen: true);
            await tls.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions
                {
                    ServerCertificate = certificate,
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    ApplicationProtocols = [SslApplicationProtocol.Http11],
                },
                TestContext.CancellationToken);
            await afterHandshake(tls);
        }, TestContext.CancellationToken);

    private async Task ReadExactlyAsync(IConnection connection, byte[] buffer)
    {
        for (var read = 0; read < buffer.Length;)
        {
            var count = await connection.ReadAsync(buffer.AsMemory(read), TestContext.CancellationToken);
            Assert.IsGreaterThan(0, count);
            read += count;
        }
    }

    private async Task Echo(Stream stream, int count)
    {
        var buffer = new byte[count];
        await stream.ReadExactlyAsync(buffer, TestContext.CancellationToken);
        await stream.WriteAsync(buffer, TestContext.CancellationToken);
        await stream.FlushAsync(TestContext.CancellationToken);
    }

    private static Func<string, CancellationToken, Task<IPAddress[]>> Resolves(params string[] addresses) =>
        (_, _) => Task.FromResult(addresses.Select(IPAddress.Parse).ToArray());

    /// <summary>A self-signed server certificate naming <paramref name="dnsName"/> (and 127.0.0.1), with an exportable key.</summary>
    private static X509Certificate2 ServerCertificate(string dnsName)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={dnsName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(dnsName);
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([TestCertificates.ServerAuthenticationUsage], false));
        using var selfSigned = request.CreateSelfSigned(TestCertificates.Now.AddDays(-1), TestCertificates.Now.AddDays(1));

        return X509CertificateLoader.LoadPkcs12(
            selfSigned.Export(X509ContentType.Pkcs12),
            password: null,
            ServerCertificateImport.KeyStorageFlagsFor(OperatingSystem.IsLinux()) | X509KeyStorageFlags.Exportable);
    }
}
