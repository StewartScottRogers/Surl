using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// <see cref="StreamConnection.WatchForPeerCloseAsync"/> (ADR-0141, amendment 2, decision 2; BL-1530)
/// over a scripted stream: bytes then FIN, bytes then reset, a client that stays, and the bytes
/// read ahead reaching the next read or the TLS handshake in order.
/// </summary>
[TestClass]
public sealed class StreamConnectionWatchTests
{
    private static readonly IPEndPoint Local = new(IPAddress.Loopback, 4222);
    private static readonly IPEndPoint Remote = new(IPAddress.Loopback, 50000);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task WatchForPeerCloseAsync_BytesThenFin_ReportsPeerClosed_AndEveryByteIsRead()
    {
        var script = new ScriptedStream();
        await using var connection = NewConnection(script);
        script.Send("GET /\r\n");
        script.Finish();

        var outcome = await connection.WatchForPeerCloseAsync(64, TestContext.CancellationToken);

        Assert.AreEqual(PeerWatchOutcome.PeerClosed, outcome);
        Assert.AreEqual("GET /\r\n", await ReadAllAsync(connection, 2));
    }

    [TestMethod]
    public async Task WatchForPeerCloseAsync_BytesThenReset_ReportsPeerReset_AndTheNextReadsReturnTheBytesThenThrow()
    {
        var script = new ScriptedStream();
        await using var connection = NewConnection(script);
        script.Send("QUIT\r\n");
        script.Reset();

        var outcome = await connection.WatchForPeerCloseAsync(64, TestContext.CancellationToken);
        var buffer = new byte[16];
        var count = await connection.ReadAsync(buffer, TestContext.CancellationToken);

        Assert.AreEqual(PeerWatchOutcome.PeerReset, outcome);
        Assert.AreEqual("QUIT\r\n", Encoding.ASCII.GetString(buffer, 0, count));
        await Assert.ThrowsExactlyAsync<IOException>(() => connection.ReadAsync(buffer, TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public async Task WatchForPeerCloseAsync_BufferFills_ReportsBufferFull_AndNoByteIsLost()
    {
        var script = new ScriptedStream();
        await using var connection = NewConnection(script);
        script.Send("0123456789");
        script.Finish();

        var outcome = await connection.WatchForPeerCloseAsync(4, TestContext.CancellationToken);

        Assert.AreEqual(PeerWatchOutcome.BufferFull, outcome);
        Assert.AreEqual("0123456789", await ReadAllAsync(connection, 16));
    }

    [TestMethod]
    public async Task WatchForPeerCloseAsync_MoreReadAheadThanTheLimit_ReportsBufferFullAtOnce()
    {
        var script = new ScriptedStream();
        await using var connection = NewConnection(script);
        script.Send("abcdef");
        Assert.AreEqual(PeerWatchOutcome.BufferFull, await connection.WatchForPeerCloseAsync(6, TestContext.CancellationToken));

        var outcome = await connection.WatchForPeerCloseAsync(3, TestContext.CancellationToken);
        script.Finish();

        Assert.AreEqual(PeerWatchOutcome.BufferFull, outcome);
        Assert.AreEqual("abcdef", await ReadAllAsync(connection, 16));
    }

    [TestMethod]
    public async Task WatchForPeerCloseAsync_ClientStaysAndTheWatchIsCancelled_LosesNoByteSentBeforeOrAfter()
    {
        var script = new ScriptedStream();
        await using var connection = NewConnection(script);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        script.Send("ab");

        var watch = connection.WatchForPeerCloseAsync(64, cancellation.Token).AsTask();
        await script.NextReadWaiting();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => watch);
        script.Send("cd");
        script.Finish();

        Assert.AreEqual("abcd", await ReadAllAsync(connection, 1));
    }

    [TestMethod]
    public async Task WatchForPeerCloseAsync_AfterAPeekThatFoundNothing_WaitsForThatReadAndKeepsItsByteFirst()
    {
        var script = new ScriptedStream();
        await using var connection = NewConnection(script);
        Assert.IsNull(await connection.PeekByteAsync(TimeSpan.Zero, TestContext.CancellationToken));
        script.Send("xyz");
        script.Finish();

        var outcome = await connection.WatchForPeerCloseAsync(64, TestContext.CancellationToken);

        Assert.AreEqual(PeerWatchOutcome.PeerClosed, outcome);
        Assert.AreEqual("xyz", await ReadAllAsync(connection, 16));
    }

    [TestMethod]
    public async Task PeekByteAsync_AfterAWatchReadAhead_ReturnsTheFirstByteAndKeepsTheRest()
    {
        var script = new ScriptedStream();
        await using var connection = NewConnection(script);
        script.Send("xyz");
        Assert.AreEqual(PeerWatchOutcome.BufferFull, await connection.WatchForPeerCloseAsync(3, TestContext.CancellationToken));
        script.Finish();

        Assert.AreEqual((byte)'x', await connection.PeekByteAsync(TimeSpan.Zero, TestContext.CancellationToken));
        Assert.AreEqual("xyz", await ReadAllAsync(connection, 16));
    }

    [TestMethod]
    public async Task WatchForPeerCloseAsync_ResetBeforeAnyByte_ReportsPeerReset_AndDisposeStillCloses()
    {
        var script = new ScriptedStream();
        var connection = NewConnection(script);
        script.Reset();

        Assert.AreEqual(PeerWatchOutcome.PeerReset, await connection.WatchForPeerCloseAsync(64, TestContext.CancellationToken));
        await connection.DisposeAsync();

        Assert.AreEqual(1, script.DisposeCount);
    }

    [TestMethod]
    public async Task WatchForPeerCloseAsync_NonPositiveLimit_ThrowsArgumentOutOfRangeException()
    {
        await using var connection = NewConnection(new ScriptedStream());

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => connection.WatchForPeerCloseAsync(0, TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public async Task WatchForPeerCloseAsync_AfterAbort_ThrowsIOException()
    {
        var connection = NewConnection(new ScriptedStream());
        connection.Abort();

        await Assert.ThrowsExactlyAsync<IOException>(
            () => connection.WatchForPeerCloseAsync(64, TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_AfterAWatchReadAheadTheClientHello_CompletesTheHandshake()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], new FixedTimeProvider(TestCertificates.Now));
        var (server, clientStream) = InMemoryDuplexStream.CreatePair();
        await using var connection = new StreamConnection(
            server, Local, Remote, new DuplexControl(server), ServerTlsHandshake.ForListener(settings, new ListenUrl("natss", "127.0.0.1", 4222)));
        await using var client = new SslStream(clientStream, leaveInnerStreamOpen: true);

        var clientHandshake = client.AuthenticateAsClientAsync(ClientOptions(), TestContext.CancellationToken);
        var outcome = await connection.WatchForPeerCloseAsync(5, TestContext.CancellationToken);
        var session = await connection.UpgradeToTlsAsync(TestContext.CancellationToken);
        await clientHandshake;
        await client.WriteAsync(Encoding.ASCII.GetBytes("PING\r\n"), TestContext.CancellationToken);
        var buffer = new byte[16];
        var count = await connection.ReadAsync(buffer, TestContext.CancellationToken);

        Assert.AreEqual(PeerWatchOutcome.BufferFull, outcome);
        Assert.AreSame(session, connection.TlsSession);
        Assert.AreEqual("PING\r\n", Encoding.ASCII.GetString(buffer, 0, count));
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_WhileAWatchWaits_ThrowsInvalidOperationException()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], new FixedTimeProvider(TestCertificates.Now));
        var script = new ScriptedStream();
        var connection = new StreamConnection(
            script, Local, Remote, new ScriptedControl(), ServerTlsHandshake.ForListener(settings, new ListenUrl("natss", "127.0.0.1", 4222)));
        var watch = connection.WatchForPeerCloseAsync(64, TestContext.CancellationToken).AsTask();
        await script.NextReadWaiting();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask());

        script.Finish();
        Assert.AreEqual(PeerWatchOutcome.PeerClosed, await watch);
        await connection.DisposeAsync();
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_APeeksReadFinishedWithBytesNobodyTook_HandsThemToTheHandshake()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], new FixedTimeProvider(TestCertificates.Now));
        var (server, clientStream) = InMemoryDuplexStream.CreatePair();
        await using var connection = new StreamConnection(
            server, Local, Remote, new DuplexControl(server), ServerTlsHandshake.ForListener(settings, new ListenUrl("natss", "127.0.0.1", 4222)));
        await using var client = new SslStream(clientStream, leaveInnerStreamOpen: true);
        Assert.IsTrue(connection.ReadAheadCompletion.IsCompleted);
        Assert.IsNull(await connection.PeekByteAsync(TimeSpan.Zero, TestContext.CancellationToken));

        var clientHandshake = client.AuthenticateAsClientAsync(ClientOptions(), TestContext.CancellationToken);
        // The peek's read takes the ClientHello's first byte; waiting for it here leaves that byte untaken.
        await connection.ReadAheadCompletion.WaitAsync(TestContext.CancellationToken);
        var session = await connection.UpgradeToTlsAsync(TestContext.CancellationToken);
        await clientHandshake;

        Assert.AreSame(session, connection.TlsSession);
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_AfterACancelledWatchReadTheWholeClientHello_CompletesTheHandshake()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = NewSettings(certificate);
        var (server, clientStream) = InMemoryDuplexStream.CreatePair();
        await using var connection = NewTlsConnection(server, new DuplexControl(server), settings);
        await using var client = new SslStream(clientStream, leaveInnerStreamOpen: true);
        var clientHandshake = client.AuthenticateAsClientAsync(ClientOptions(), TestContext.CancellationToken);
        await Bounded(server.BytesQueuedAsync(TestContext.CancellationToken));
        // The watch reads the queued ClientHello, then starts a second read, which is left waiting.
        await CancelWatchOnceItsReadWaitsAsync(connection, server);

        var session = await Bounded(connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask());
        await Bounded(clientHandshake);

        Assert.AreSame(session, connection.TlsSession);
        await SecuredConnectionAssert.ExchangesBytesBothWaysAsync(connection, client, TestContext.CancellationToken);
        clientStream.CompleteWrites();
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_AfterACancelledWatchReadPartOfTheClientHello_CompletesTheHandshake()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = NewSettings(certificate);
        // The test relays between two pipes, so it decides how much of the ClientHello the watch sees.
        var (server, relayToServer) = InMemoryDuplexStream.CreatePair();
        var (relayToClient, clientStream) = InMemoryDuplexStream.CreatePair();
        await using var connection = NewTlsConnection(server, new DuplexControl(server), settings);
        await using var client = new SslStream(clientStream, leaveInnerStreamOpen: true);
        var clientHandshake = client.AuthenticateAsClientAsync(ClientOptions(), TestContext.CancellationToken);
        var clientHello = await Bounded(ReadOneTlsRecordAsync(relayToClient));
        var half = clientHello.Length / 2;
        await relayToServer.WriteAsync(clientHello.AsMemory(0, half), TestContext.CancellationToken);
        await CancelWatchOnceItsReadWaitsAsync(connection, server);

        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        await relayToServer.WriteAsync(clientHello.AsMemory(half), TestContext.CancellationToken);
        var relays = Task.WhenAll(RelayAsync(relayToClient, relayToServer), RelayAsync(relayToServer, relayToClient));
        var session = await Bounded(upgrade);
        await Bounded(clientHandshake);

        Assert.AreSame(session, connection.TlsSession);
        await SecuredConnectionAssert.ExchangesBytesBothWaysAsync(connection, client, TestContext.CancellationToken);
        clientStream.CompleteWrites();
        await Bounded(connection.DisposeAsync().AsTask());
        await Bounded(relays);
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_AfterAWatchCancelledBeforeTheClientSentAnything_CompletesTheHandshake()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = NewSettings(certificate);
        var (server, clientStream) = InMemoryDuplexStream.CreatePair();
        await using var connection = NewTlsConnection(server, new DuplexControl(server), settings);
        await using var client = new SslStream(clientStream, leaveInnerStreamOpen: true);
        await CancelWatchOnceItsReadWaitsAsync(connection, server);

        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        var clientHandshake = client.AuthenticateAsClientAsync(ClientOptions(), TestContext.CancellationToken);
        var session = await Bounded(upgrade);
        await Bounded(clientHandshake);

        Assert.AreSame(session, connection.TlsSession);
        await SecuredConnectionAssert.ExchangesBytesBothWaysAsync(connection, client, TestContext.CancellationToken);
        clientStream.CompleteWrites();
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_CancelledWhileAwaitingTheWatchsRead_ThrowsOperationCanceledExceptionAndLeavesTheConnectionUnusable()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = NewSettings(certificate);
        var (server, _) = InMemoryDuplexStream.CreatePair();
        var control = new DuplexControl(server);
        var connection = NewTlsConnection(server, control, settings);
        await CancelWatchOnceItsReadWaitsAsync(connection, server);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var upgrade = connection.UpgradeToTlsAsync(cancellation.Token).AsTask();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => Bounded(upgrade));
        await Assert.ThrowsExactlyAsync<IOException>(
            () => connection.ReadAsync(new byte[1], TestContext.CancellationToken).AsTask());
        await Assert.ThrowsExactlyAsync<IOException>(
            () => connection.WriteAsync(new byte[1], TestContext.CancellationToken).AsTask());
        await Bounded(connection.DisposeAsync().AsTask());
        Assert.AreEqual(0, control.ShutdownSendCount);
        Assert.AreEqual(1, server.DisposeCount);
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_TheWatchsReadEndsAtAHalfClose_ThrowsTlsHandshakeException()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = NewSettings(certificate);
        var (server, clientStream) = InMemoryDuplexStream.CreatePair();
        await using var connection = NewTlsConnection(server, new DuplexControl(server), settings);
        await CancelWatchOnceItsReadWaitsAsync(connection, server);

        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        clientStream.CompleteWrites();

        await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => Bounded(upgrade));
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_TheWatchsReadIsReset_ThrowsTlsHandshakeException()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = NewSettings(certificate);
        var script = new ScriptedStream();
        await using var connection = NewTlsConnection(script, new ScriptedControl(), settings);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var watch = connection.WatchForPeerCloseAsync(64, cancellation.Token).AsTask();
        await Bounded(script.NextReadWaiting());
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Bounded(watch));

        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        script.Reset();

        await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => Bounded(upgrade));
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_AfterAWatchSawAReset_ThrowsTlsHandshakeException()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = NewSettings(certificate);
        var script = new ScriptedStream();
        await using var connection = NewTlsConnection(script, new ScriptedControl(), settings);
        script.Reset();
        Assert.AreEqual(PeerWatchOutcome.PeerReset, await connection.WatchForPeerCloseAsync(64, TestContext.CancellationToken));

        await Assert.ThrowsExactlyAsync<TlsHandshakeException>(
            () => Bounded(connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask()));
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_AbortedWhileAwaitingTheWatchsRead_ThrowsIOException()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = NewSettings(certificate);
        var (server, _) = InMemoryDuplexStream.CreatePair();
        await using var connection = NewTlsConnection(server, new DuplexControl(server), settings);
        await CancelWatchOnceItsReadWaitsAsync(connection, server);

        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        connection.Abort();

        await Assert.ThrowsAsync<IOException>(() => Bounded(upgrade));
    }

    [TestMethod]
    public async Task UpgradeToTlsAsync_AfterACancelledWatchReadPlaintext_HandsItToTheHandshakeAndFails()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = NewSettings(certificate);
        var (server, clientStream) = InMemoryDuplexStream.CreatePair();
        await using var connection = NewTlsConnection(server, new DuplexControl(server), settings);
        await clientStream.WriteAsync(Encoding.ASCII.GetBytes("PLAIN TEXT\r\n"), TestContext.CancellationToken);
        await CancelWatchOnceItsReadWaitsAsync(connection, server);

        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        clientStream.CompleteWrites();

        await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => Bounded(upgrade));
    }

    private static StreamConnection NewConnection(ScriptedStream script) => new(script, Local, Remote, new ScriptedControl());

    private static ServerTlsSettings NewSettings(X509Certificate2 certificate) =>
        new(certificate, [], [], new FixedTimeProvider(TestCertificates.Now));

    private static StreamConnection NewTlsConnection(Stream transport, IConnectionTransportControl control, ServerTlsSettings settings) =>
        new(transport, Local, Remote, control, ServerTlsHandshake.ForListener(settings, new ListenUrl("natss", "127.0.0.1", 4222)));

    // Watches until a transport read waits with nothing queued, then ends the watch, which leaves that read waiting.
    private async Task CancelWatchOnceItsReadWaitsAsync(StreamConnection connection, InMemoryDuplexStream server)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var watch = connection.WatchForPeerCloseAsync(64 * 1024, cancellation.Token).AsTask();
        await Bounded(server.ReadWaitingAsync(TestContext.CancellationToken));
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Bounded(watch));
    }

    // A TLS record is a five-byte header, whose last two bytes give the length, and that many bytes.
    private async Task<byte[]> ReadOneTlsRecordAsync(Stream source)
    {
        var header = new byte[5];
        await source.ReadExactlyAsync(header, TestContext.CancellationToken);
        var fragment = new byte[(header[3] << 8) | header[4]];
        await source.ReadExactlyAsync(fragment, TestContext.CancellationToken);

        return [.. header, .. fragment];
    }

    // Carries everything one pipe end receives to another, then passes the half-close on.
    private async Task RelayAsync(InMemoryDuplexStream source, InMemoryDuplexStream destination)
    {
        await source.CopyToAsync(destination, TestContext.CancellationToken);
        destination.CompleteWrites();
    }

    private Task Bounded(Task task) => task.WaitAsync(SecuredConnectionAssert.HangGuard, TestContext.CancellationToken);

    private Task<T> Bounded<T>(Task<T> task) => task.WaitAsync(SecuredConnectionAssert.HangGuard, TestContext.CancellationToken);

    // Reads until the connection returns 0, with a buffer of the given size, so partial reads are exercised.
    private async Task<string> ReadAllAsync(StreamConnection connection, int bufferSize)
    {
        var all = new StringBuilder();
        var buffer = new byte[bufferSize];

        while (true)
        {
            var count = await connection.ReadAsync(buffer, TestContext.CancellationToken);

            if (count == 0)
            {
                return all.ToString();
            }

            all.Append(Encoding.ASCII.GetString(buffer, 0, count));
        }
    }

    private static SslClientAuthenticationOptions ClientOptions() =>
        new()
        {
            TargetHost = "localhost",
            RemoteCertificateValidationCallback = (_, _, _, _) => true,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
        };

    private sealed class ScriptedControl : IConnectionTransportControl
    {
        public void ShutdownSend()
        {
        }

        public void ResetAndClose()
        {
        }
    }

    private sealed class DuplexControl(InMemoryDuplexStream stream) : IConnectionTransportControl
    {
        public int ShutdownSendCount { get; private set; }

        public void ShutdownSend()
        {
            ShutdownSendCount++;
            stream.CompleteWrites();
        }

        public void ResetAndClose() => stream.Dispose();
    }

    // A stream whose reads follow a script: bytes (handed out in as many reads as the caller's buffers need),
    // then a FIN (reads return 0 from then on) or a reset (reads throw IOException from then on).
    private sealed class ScriptedStream : Stream
    {
        private readonly Channel<(byte[] Bytes, bool Reset)> script = Channel.CreateUnbounded<(byte[], bool)>();
        private readonly SemaphoreSlim readWaiting = new(0);
        private byte[] unread = [];
        private int unreadOffset;
        private bool finished;
        private bool reset;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public int DisposeCount { get; private set; }

        public void Send(string text) => script.Writer.TryWrite((Encoding.ASCII.GetBytes(text), false));

        public void Finish() => script.Writer.TryWrite(([], false));

        public void Reset() => script.Writer.TryWrite(([], true));

        public Task NextReadWaiting() => readWaiting.WaitAsync();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (unreadOffset == unread.Length && !finished && !reset)
            {
                readWaiting.Release();

                var (bytes, resets) = await script.Reader.ReadAsync(cancellationToken);

                unread = bytes;
                unreadOffset = 0;
                reset = resets;
                finished = bytes.Length == 0 && !resets;
            }

            if (reset)
            {
                throw new IOException("The scripted peer reset the connection.");
            }

            var count = Math.Min(buffer.Length, unread.Length - unreadOffset);

            unread.AsMemory(unreadOffset, count).CopyTo(buffer);
            unreadOffset += count;

            return count;
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing) => DisposeCount++;
    }
}
