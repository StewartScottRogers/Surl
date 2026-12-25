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

    [TestMethod]
    public async Task DisposeAsync_TheUnfinishedSecuredReadFailsOnAMalformedRecord_StillDiscardsUnderTls()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        var connection = Connection(settings, server);
        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        await using var client = await ClientAsync(clientTransport);
        await upgrade;
        await CancelAReadAsync((buffer, token) => connection.ReadAsync(buffer, token));

        await SendMalformedRecordThenCloseAsync(clientTransport);
        await connection.DisposeAsync();

        Assert.IsTrue(server.ReadToEnd);
        Assert.AreEqual(1, server.DisposeCount);
    }

    [TestMethod]
    public async Task DisposeAsync_TheUnfinishedSecuredReadOutlastsTheLingeringTime_ClosesAtThatTime()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var closing = new ManualTimeProvider();
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        var connection = Connection(settings, server, closing);
        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        await using var client = await ClientAsync(clientTransport);
        await upgrade;
        await CancelAReadAsync((buffer, token) => connection.ReadAsync(buffer, token));

        var disposing = connection.DisposeAsync().AsTask();
        await closing.TimersCreated(2);
        Assert.IsFalse(disposing.IsCompleted);
        closing.Advance(StreamConnection.LingeringCloseTime);
        await disposing;

        Assert.AreEqual(1, server.DisposeCount);
    }

    [TestMethod]
    public async Task DisposeAsync_AnOriginConnectionsUnfinishedReadFailsWithAnotherException_ClosesAllTheSame()
    {
        var (inner, _) = InMemoryDuplexStream.CreatePair();
        var failing = new FailingReadStream(inner);
        var connection = new StreamConnection(new UncancelledReadStream(failing), Local, Remote, new InMemoryOnlyControl(inner));
        await CancelAReadAsync((buffer, token) => connection.ReadAsync(buffer, token));

        failing.Fail(new InvalidOperationException("Not an IOException."));
        await connection.DisposeAsync();

        Assert.AreEqual(1, inner.DisposeCount);
    }

    [TestMethod]
    public async Task DisposeAsync_CloseNotifyFailsAfterAMalformedRecord_StillEndsTheSendSideAndDiscardsUnderTls()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        var control = new CountingControl(server);
        var connection = new StreamConnection(
            server, Local, Remote, control, ServerTlsHandshake.ForListener(settings, new ListenUrl("https", "127.0.0.1", 443)))
        {
            CloseNotifySender = (_, _) => throw new IOException("The TLS context is in error."),
        };
        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        await using var client = await ClientAsync(clientTransport);
        await upgrade;
        await CancelAReadAsync((buffer, token) => connection.ReadAsync(buffer, token));
        await SendMalformedRecordThenCloseAsync(clientTransport);

        await connection.DisposeAsync();

        Assert.AreEqual(1, control.ShutdownSendCount);
        Assert.IsTrue(server.ReadToEnd);
        Assert.AreEqual(1, server.DisposeCount);
    }

    [TestMethod]
    public async Task CompleteWritesAsync_CloseNotifyFails_TellsTheCallerAndSendsNoFin()
    {
        var (server, _) = InMemoryDuplexStream.CreatePair();
        var control = new CountingControl(server);
        await using var connection = new StreamConnection(server, Local, Remote, control)
        {
            CloseNotifySender = (_, _) => throw new InvalidOperationException("No close_notify."),
        };

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => connection.CompleteWritesAsync(TestContext.CancellationToken).AsTask());

        Assert.AreEqual(0, control.ShutdownSendCount);
    }

    [TestMethod]
    public async Task DisposeAsync_CloseNotifyFailsAndTheSendSideCannotBeEnded_ClosesWithoutDiscarding()
    {
        var (server, peer) = InMemoryDuplexStream.CreatePair();
        var control = new CountingControl(server) { ShutdownSendFails = true };
        var connection = new StreamConnection(server, Local, Remote, control)
        {
            CloseNotifySender = (_, _) => throw new IOException("No close_notify."),
        };

        await connection.DisposeAsync();

        Assert.AreEqual(1, control.ShutdownSendCount);
        Assert.IsFalse(server.ReadToEnd);
        Assert.AreEqual(1, server.DisposeCount);
        await peer.DisposeAsync();
    }

    [TestMethod]
    public async Task DisposeAsync_CloseNotifyOutlastsTheGracefulTime_ClosesWithoutEndingTheSendSide()
    {
        var closing = new ManualTimeProvider();
        var (server, _) = InMemoryDuplexStream.CreatePair();
        var control = new CountingControl(server);
        var connection = new StreamConnection(server, Local, Remote, control, timeProvider: closing)
        {
            CloseNotifySender = (_, _) => new TaskCompletionSource().Task,
        };

        var disposing = connection.DisposeAsync().AsTask();
        await closing.FirstTimerCreated;
        closing.Advance(StreamConnection.GracefulCloseTime);
        await disposing;

        Assert.AreEqual(0, control.ShutdownSendCount);
        Assert.AreEqual(1, server.DisposeCount);
    }

    [TestMethod]
    public async Task DisposeAsync_TheUnfinishedSecuredReadEndsBeforeTheTransportDoes_StillDiscardsUnderTls()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        var connection = Connection(settings, server);
        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        await using var client = await ClientAsync(clientTransport);
        await upgrade;
        await CancelAReadAsync((buffer, token) => connection.ReadAsync(buffer, token));

        // The TLS read gives 0 bytes at the close_notify, while the transport still has more to give.
        await client.ShutdownAsync();
        await clientTransport.WriteAsync(new byte[64], TestContext.CancellationToken);
        clientTransport.CompleteWrites();
        await connection.DisposeAsync();

        Assert.IsTrue(server.ReadToEnd);
        Assert.AreEqual(1, server.DisposeCount);
    }

    // What the platform's TLS does with a read still pending when the close_notify is sent and a
    // record it cannot read then arrives: it fails the read, or ends it with 0 bytes. Neither is the transport's end, which is why DisposeAsync goes by the transport.
    [TestMethod]
    public async Task SslStream_AReadPendingAcrossItsShutdown_EndsOnAMalformedRecordWithTheTransportStillOpen()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        await using var _ = server;
        var upgrade = new TlsStreamUpgrader(settings).UpgradeAsync(server, new ListenUrl("https", "127.0.0.1", 443), TestContext.CancellationToken);
        await using var client = await ClientAsync(clientTransport);
        var result = await upgrade;
        await using var secured = result.SecuredStream;
        var reading = secured.ReadAsync(new byte[16], TestContext.CancellationToken).AsTask();

        await result.SendCloseNotifyAsync(TestContext.CancellationToken);
        byte[] malformed = [23, 3, 3, 0, 32, .. new byte[32]];
        await clientTransport.WriteAsync(malformed, TestContext.CancellationToken);

        try
        {
            var count = await reading;
            TestContext.WriteLine($"BL-3014: the pending read returned {count}.");
            Assert.AreEqual(0, count);
        }
        catch (IOException exception)
        {
            TestContext.WriteLine($"BL-3014: the pending read threw {exception.GetType().Name}.");
        }

        Assert.IsFalse(server.ReadToEnd);
    }

    [TestMethod]
    public async Task DisposeAsync_AfterASecuredReadFailedOnAMalformedRecord_StillEndsTheSendSideAndDiscardsUnderTls()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var (server, clientTransport) = InMemoryDuplexStream.CreatePair();
        var control = new CountingControl(server);
        var connection = new StreamConnection(
            server, Local, Remote, control, ServerTlsHandshake.ForListener(settings, new ListenUrl("https", "127.0.0.1", 443)));
        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        await using var client = await ClientAsync(clientTransport);
        await upgrade;
        await SendMalformedRecordThenCloseAsync(clientTransport);

        // The read fails first, so the close_notify meets a TLS stream already in error: OpenSSL refuses it.
        await Assert.ThrowsExactlyAsync<IOException>(
            () => connection.ReadAsync(new byte[16], TestContext.CancellationToken).AsTask());
        await connection.DisposeAsync();

        Assert.AreEqual(1, control.ShutdownSendCount);
        Assert.IsTrue(server.ReadToEnd);
        Assert.AreEqual(1, server.DisposeCount);
    }

    private static StreamConnection Connection(
        ServerTlsSettings settings, InMemoryDuplexStream server, TimeProvider? closing = null) =>
        new(
            server,
            Local,
            Remote,
            new InMemoryOnlyControl(server),
            ServerTlsHandshake.ForListener(settings, new ListenUrl("https", "127.0.0.1", 443)),
            closing);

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

    // An application-data record of 32 bytes no key encrypted, then more for the discard to read.
    private async Task SendMalformedRecordThenCloseAsync(InMemoryDuplexStream clientTransport)
    {
        byte[] malformed = [23, 3, 3, 0, 32, .. new byte[32]];
        await clientTransport.WriteAsync(malformed, TestContext.CancellationToken);
        await clientTransport.WriteAsync(new byte[64], TestContext.CancellationToken);
        clientTransport.CompleteWrites();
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

    // Writes go to the pipe; its one read ends only when the test fails it.
    private sealed class FailingReadStream(InMemoryDuplexStream pipe) : Stream
    {
        private readonly TaskCompletionSource<int> read = new();

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public void Fail(Exception failure) => read.SetException(failure);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => new(read.Task);

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => pipe.Write(buffer, offset, count);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing) => pipe.Dispose();
    }

    private sealed class CountingControl(InMemoryDuplexStream stream) : IConnectionTransportControl
    {
        public bool ShutdownSendFails { get; init; }

        public int ShutdownSendCount { get; private set; }

        public void ShutdownSend()
        {
            ShutdownSendCount++;

            if (ShutdownSendFails)
            {
                throw new System.Net.Sockets.SocketException();
            }

            stream.CompleteWrites();
        }

        public void ResetAndClose() => stream.Dispose();
    }

    private sealed class InMemoryOnlyControl(InMemoryDuplexStream stream) : IConnectionTransportControl
    {
        public void ShutdownSend() => stream.CompleteWrites();

        public void ResetAndClose() => stream.Dispose();
    }
}
