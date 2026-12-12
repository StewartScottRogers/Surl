using System.Net.Security;
using System.Security.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>
/// The upgrade of a tunnel connection to TLS (BL-2792, ADR-0219 decision 5). The library never makes a TLS stream, so a stand-in upgrader
/// that XORs every byte with 0x5A plays the secured stream: what the connection reads and writes is plaintext, and what crosses the
/// tunnel is the XORed bytes. The real handshake over this connection is tested in the WireGuard library's tests.
/// </summary>
[TestClass]
public sealed class TunnelTcpTlsTests
{
    private const uint ClientNext = TcpHarness.ClientIsn + 1;
    private const uint ServerNext = TcpHarness.ServerIsn + 1;
    private const byte Mask = 0x5A;
    private static readonly byte[] CloseNotifyPlaintext = [0xC1];

    private static readonly TlsSession Session = new(SslProtocols.Tls13, TlsCipherSuite.TLS_AES_128_GCM_SHA256, "http/1.1", "localhost", null);

    private static byte[] Masked(params byte[] bytes) => [.. bytes.Select(value => (byte)(value ^ Mask))];

    private static async Task<(TcpHarness Harness, TunnelTcpListener Listener, IConnection Connection, MaskingUpgrader Upgrader)> OpenAsync(Func<Stream, Stream>? wrap = null, Exception? closeNotifyFailure = null)
    {
        var harness = new TcpHarness();
        var upgrader = new MaskingUpgrader(wrap, closeNotifyFailure);
        var listener = harness.Endpoint.ListenTcp(443, upgrader, new ListenUrl("https", "10.77.0.1", 443));
        var connection = await harness.ConnectAsync(listener);
        return (harness, listener, connection, upgrader);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task UpgradeToTls_ReturnsTheSessionAndSetsItOnTheConnection()
    {
        var (_, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        Assert.IsNull(connection.TlsSession);

        var session = await connection.UpgradeToTlsAsync(CancellationToken.None);

        Assert.AreSame(Session, session);
        Assert.AreSame(Session, connection.TlsSession);
        Assert.AreEqual("https", upgrader.ListenUrl!.Scheme);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task AfterTheUpgrade_ReadsAndWritesArePlaintextAndTheWireCarriesTheRecords()
    {
        var (harness, listener, connection, _) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);

        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Masked(1, 2, 3), destinationPort: 443);
        var buffer = new byte[8];
        var count = await connection.ReadAsync(buffer, CancellationToken.None);
        harness.TakeSent();
        await connection.WriteAsync(new byte[] { 9, 8, 7 }, CancellationToken.None);
        var written = harness.TakeSent().Single();

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, buffer[..count]);
        CollectionAssert.AreEqual(Masked(9, 8, 7), written.Payload);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task TheStreamTheUpgraderIsGiven_ReadsAndWritesTheConnectionsOwnBytes()
    {
        var (harness, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);
        var transport = upgrader.Transport!;

        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, [4, 5], destinationPort: 443);
        var buffer = new byte[4];
        var count = await transport.ReadAsync(buffer, CancellationToken.None);
        harness.TakeSent();
        await transport.WriteAsync(new byte[] { 6 }, CancellationToken.None);
        await transport.FlushAsync(CancellationToken.None);
        transport.Flush();

        CollectionAssert.AreEqual(new byte[] { 4, 5 }, buffer[..count]);
        CollectionAssert.AreEqual(new byte[] { 6 }, harness.TakeSent().Single().Payload);
        Assert.IsTrue(transport.CanRead);
        Assert.IsTrue(transport.CanWrite);
        Assert.IsFalse(transport.CanSeek);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task TheStreamTheUpgraderIsGiven_ZeroLengthRead_WaitsForDataTakesNothingAndReturnsZero()
    {
        var (harness, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);
        var transport = upgrader.Transport!;

        var waiting = transport.ReadAsync(Memory<byte>.Empty, CancellationToken.None).AsTask();
        Assert.IsFalse(waiting.IsCompleted);
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, [4, 5], destinationPort: 443);
        var zero = await waiting;
        var again = await transport.ReadAsync(Memory<byte>.Empty, CancellationToken.None);
        var buffer = new byte[4];
        var count = await transport.ReadAsync(buffer, CancellationToken.None);

        Assert.AreEqual(0, zero);
        Assert.AreEqual(0, again);
        Assert.AreEqual(2, count);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task TheStreamTheUpgraderIsGiven_ZeroLengthRead_ReturnsOnTheFin()
    {
        var (harness, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);
        var transport = upgrader.Transport!;
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext, destinationPort: 443);

        var zero = await transport.ReadAsync(Memory<byte>.Empty, CancellationToken.None);

        Assert.AreEqual(0, zero);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task TheStreamTheUpgraderIsGiven_RefusesWhatAStreamOfAConnectionCannotDo()
    {
        var (_, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);
        var transport = upgrader.Transport!;

        Assert.ThrowsExactly<NotSupportedException>(() => transport.Length);
        Assert.ThrowsExactly<NotSupportedException>(() => transport.Position);
        Assert.ThrowsExactly<NotSupportedException>(() => transport.Position = 1);
        Assert.ThrowsExactly<NotSupportedException>(() => transport.Read(new byte[1], 0, 1));
        Assert.ThrowsExactly<NotSupportedException>(() => transport.Write(new byte[1], 0, 1));
        Assert.ThrowsExactly<NotSupportedException>(() => transport.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => transport.SetLength(1));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task UpgradeToTls_Twice_IsRefused()
    {
        var (_, listener, connection, _) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await connection.UpgradeToTlsAsync(CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task UpgradeToTls_WithoutAnUpgraderOnTheListener_IsNotSupported()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(443);
        var connection = await harness.ConnectAsync(listener);

        await Assert.ThrowsExactlyAsync<NotSupportedException>(async () => await connection.UpgradeToTlsAsync(CancellationToken.None));
    }

    [TestMethod]
    public void ListenTcp_AnUpgraderWithoutAListenUrl_IsRefused()
    {
        var harness = new TcpHarness();

        Assert.ThrowsExactly<ArgumentNullException>(() => harness.Endpoint.ListenTcp(443, new MaskingUpgrader(null, null)));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task UpgradeToTls_AFailedHandshake_PropagatesAndLeavesTheConnectionToItsOwner()
    {
        var harness = new TcpHarness();
        var listener = harness.Endpoint.ListenTcp(443, new FailingUpgrader(), new ListenUrl("https", "10.77.0.1", 443));
        await using var _l = listener;
        var connection = await harness.ConnectAsync(listener);

        await Assert.ThrowsExactlyAsync<TlsHandshakeException>(async () => await connection.UpgradeToTlsAsync(CancellationToken.None));
        Assert.IsNull(connection.TlsSession);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task CompleteWrites_AfterTheUpgrade_SendsCloseNotifyOnceThenTheFin()
    {
        var (harness, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);

        await connection.CompleteWritesAsync(CancellationToken.None);
        await connection.CompleteWritesAsync(CancellationToken.None);
        var sent = harness.TakeSent();

        Assert.AreEqual(1, upgrader.CloseNotifies);
        CollectionAssert.AreEqual(Masked(CloseNotifyPlaintext), sent[0].Payload);
        Assert.IsTrue(sent.Any(segment => segment.Flags.HasFlag(TcpFlags.Fin)));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task DisposeAsync_AfterTheUpgrade_SendsCloseNotifyThenFinAndDisposesTheSecuredStream()
    {
        var (harness, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);

        await connection.DisposeAsync();
        var sent = harness.TakeSent();

        Assert.AreEqual(1, upgrader.CloseNotifies);
        CollectionAssert.AreEqual(Masked(CloseNotifyPlaintext), sent[0].Payload);
        Assert.IsTrue(sent.Any(segment => segment.Flags.HasFlag(TcpFlags.Fin)));
        Assert.IsTrue(upgrader.Secured!.IsDisposed);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task DisposeAsync_AfterCompleteWrites_SendsCloseNotifyNoSecondTime()
    {
        var (_, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);
        await connection.CompleteWritesAsync(CancellationToken.None);

        await connection.DisposeAsync();

        Assert.AreEqual(1, upgrader.CloseNotifies);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task DisposeAsync_AfterAnAbort_SendsNoCloseNotifyButStillDisposesTheSecuredStream()
    {
        var (_, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);
        connection.Abort();

        await connection.DisposeAsync();

        Assert.AreEqual(0, upgrader.CloseNotifies);
        Assert.IsTrue(upgrader.Secured!.IsDisposed);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task DisposeAsync_WhenCloseNotifyFailsOnAnIoError_StillClosesTheConnection()
    {
        var (harness, listener, connection, _) = await OpenAsync(closeNotifyFailure: new IOException("cut off"));
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);

        await connection.DisposeAsync();

        Assert.IsTrue(harness.TakeSent().Any(segment => segment.Flags.HasFlag(TcpFlags.Fin)));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task DisposeAsync_WhenTheSecuredStreamFailsToDispose_DoesNotThrow()
    {
        var (_, listener, connection, upgrader) = await OpenAsync();
        await using var _l = listener;
        await connection.UpgradeToTlsAsync(CancellationToken.None);
        upgrader.Secured!.DisposeFailure = new InvalidOperationException("writes were completed");

        await connection.DisposeAsync();

        Assert.IsTrue(upgrader.Secured.IsDisposed);
    }

    private sealed class MaskingStream(Stream inner) : Stream
    {
        internal bool IsDisposed { get; private set; }

        internal Exception? DisposeFailure { get; set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = await inner.ReadAsync(buffer, cancellationToken);
            for (var index = 0; index < count; index++)
            {
                buffer.Span[index] ^= Mask;
            }

            return count;
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.WriteAsync(buffer.ToArray().Select(value => (byte)(value ^ Mask)).ToArray(), cancellationToken);

        public override ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return DisposeFailure is null ? ValueTask.CompletedTask : ValueTask.FromException(DisposeFailure);
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class MaskingUpgrader(Func<Stream, Stream>? wrap, Exception? closeNotifyFailure) : ITlsStreamUpgrader
    {
        internal ListenUrl? ListenUrl { get; private set; }

        internal Stream? Transport { get; private set; }

        internal MaskingStream? Secured { get; private set; }

        internal int CloseNotifies { get; private set; }

        public Task<TlsUpgradeResult> UpgradeAsync(Stream transport, ListenUrl listenUrl, CancellationToken cancellationToken)
        {
            ListenUrl = listenUrl;
            Transport = transport;
            Secured = new MaskingStream((wrap ?? (stream => stream))(transport));
            return Task.FromResult(new TlsUpgradeResult(Secured, Session, async token =>
            {
                CloseNotifies++;
                if (closeNotifyFailure is not null)
                {
                    throw closeNotifyFailure;
                }

                await Secured.WriteAsync(CloseNotifyPlaintext, token);
            }));
        }
    }

    private sealed class FailingUpgrader : ITlsStreamUpgrader
    {
        public Task<TlsUpgradeResult> UpgradeAsync(Stream transport, ListenUrl listenUrl, CancellationToken cancellationToken) =>
            throw new TlsHandshakeException("The TLS handshake failed.", null);
    }
}
