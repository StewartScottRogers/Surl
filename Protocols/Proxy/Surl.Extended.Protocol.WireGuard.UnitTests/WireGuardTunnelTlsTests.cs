using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Networking;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// A secure scheme served inside the WireGuard tunnel (BL-2792, ADR-0219 decision 5): a TLS client over the library's own initiator
/// handshakes with a listener on the tunnel address, through the real <see cref="TlsStreamUpgrader"/> over loopback-free in-memory packets,
/// and fetches a page; every TLS record crosses the tunnel as TCP segments sealed in WireGuard transport messages.
/// </summary>
[TestClass]
public sealed class WireGuardTunnelTlsTests
{
    private static readonly IPAddress ClientAddress = IPAddress.Parse("10.77.0.2");
    private static readonly byte[] Request = "GET /secret HTTP/1.1\r\nHost: 10.77.0.1\r\n\r\n"u8.ToArray();
    private static readonly byte[] Reply = "HTTP/1.1 200 OK\r\nContent-Length: 6\r\n\r\nsecret"u8.ToArray();

    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();
    private readonly ManualTimeProvider clock = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(60000)]
    public async Task Https_ServedInsideTheTunnel_IsFetchedOverTlsAndTheConnectionHasItsSession()
    {
        using X509Certificate2 certificate = ThrowawayServerCertificate.Create(TimeProvider.System, ["10.77.0.1"]);
        using var settings = new ServerTlsSettings(certificate, [], [], TimeProvider.System);
        await using var tunnel = NewTunnel(new TlsStreamUpgrader(settings));
        var client = new TunnelClient(tunnel, 1, ClientAddress, clock, log, events);
        await client.HandshakeAsync();
        await using var listener = await tunnel.Listeners.StartConnectionListenerAsync(new ListenUrl("https", "10.77.0.1", 443), CancellationToken.None);
        var transport = new TunnelClientStream(client, 443);
        var serving = ServeAsync(listener);
        await transport.OpenAsync();

        await using var tls = new SslStream(transport, leaveInnerStreamOpen: true);
        await tls.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions
            {
                TargetHost = "10.77.0.1",
                ApplicationProtocols = [SslApplicationProtocol.Http11],
                RemoteCertificateValidationCallback = (_, _, _, _) => true,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            },
            TestContext.CancellationToken);
        await tls.WriteAsync(Request, TestContext.CancellationToken);
        byte[] received = await ReadToEndAsync(tls);

        CollectionAssert.AreEqual(Reply, received);
        Assert.AreEqual(certificate.Thumbprint, tls.RemoteCertificate!.GetCertHashString());
        TlsSession session = await serving;
        Assert.AreEqual("http/1.1", session.ApplicationProtocol);
        Assert.IsTrue(transport.BytesReceivedFromServer > Reply.Length, "the page crossed the tunnel as TLS records, not as plaintext");
        Assert.IsFalse(Encoding.ASCII.GetString(transport.AllReceivedFromServer()).Contains("secret", StringComparison.Ordinal));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Https_ListenedOnWithoutAnUpgrader_AnUpgradeIsNotSupported()
    {
        await using var tunnel = NewTunnel(null);
        var client = new TunnelClient(tunnel, 1, ClientAddress, clock, log, events);
        await client.HandshakeAsync();
        await using var listener = await tunnel.Listeners.StartConnectionListenerAsync(new ListenUrl("https", "10.77.0.1", 443), CancellationToken.None);
        var transport = new TunnelClientStream(client, 443);
        var accepting = listener.AcceptAsync(CancellationToken.None).AsTask();
        await transport.OpenAsync();
        var connection = await accepting;

        await Assert.ThrowsExactlyAsync<NotSupportedException>(async () => await connection.UpgradeToTlsAsync(CancellationToken.None));
    }

    private WireGuardTunnel NewTunnel(ITlsStreamUpgrader? upgrader) =>
        new(
            WireGuardTestKit.Key(7),
            [new WireGuardPeer(WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9)).StaticPublicKey, null, ClientAddress)],
            new FixedWireGuardRandom(5, 6, 7),
            IPAddress.Parse("10.77.0.1"),
            clock,
            new CountingIdentifierRandom(),
            tlsUpgrader: upgrader);

    /// <summary>The server's side: accepts, upgrades, reads the request in plaintext, answers, and closes.</summary>
    private async Task<TlsSession> ServeAsync(IConnectionListener listener)
    {
        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);
        TlsSession session = await connection.UpgradeToTlsAsync(TestContext.CancellationToken);
        Assert.AreSame(session, connection.TlsSession);
        var buffer = new byte[256];
        int count = 0;
        while (!Encoding.ASCII.GetString(buffer, 0, count).EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            int read = await connection.ReadAsync(buffer.AsMemory(count), TestContext.CancellationToken);
            Assert.IsGreaterThan(0, read);
            count += read;
        }

        CollectionAssert.AreEqual(Request, buffer[..count]);
        await connection.WriteAsync(Reply, TestContext.CancellationToken);
        await connection.CompleteWritesAsync(TestContext.CancellationToken);

        return session;
    }

    private async Task<byte[]> ReadToEndAsync(Stream stream)
    {
        using var all = new MemoryStream();
        var buffer = new byte[256];
        int read;
        while ((read = await stream.ReadAsync(buffer, TestContext.CancellationToken)) > 0)
        {
            all.Write(buffer, 0, read);
        }

        return all.ToArray();
    }

    /// <summary>
    /// A client TCP connection through the tunnel as a <see cref="Stream"/>: a lossless link, so segments arrive in order. It sends its SYN,
    /// writes data in segments, acknowledges what it takes in, and ends a read at the server's FIN.
    /// </summary>
    private sealed class TunnelClientStream(TunnelClient client, ushort port) : Stream
    {
        private const ushort ClientPort = 40000;
        private const int SegmentBytes = 1000;
        private readonly Queue<byte> pending = new();
        private readonly List<byte> everything = [];
        private uint clientNext = 1001;
        private uint serverNext;
        private bool finReceived;

        public int BytesReceivedFromServer => everything.Count;


        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public byte[] AllReceivedFromServer() => [.. everything];

        public async Task OpenAsync()
        {
            await client.SendTcpAsync(new TcpSegment(ClientPort, port, 1000, 0, TcpFlags.Syn, 65535, 1460, default));
            var synAck = client.TakeSegments().Single();
            serverNext = synAck.Sequence + 1;
            await client.SendTcpAsync(new TcpSegment(ClientPort, port, clientNext, serverNext, TcpFlags.Ack, 65535, null, default));
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (true)
            {
                if (pending.Count > 0)
                {
                    int count = Math.Min(buffer.Length, pending.Count);
                    for (int index = 0; index < count; index++)
                    {
                        buffer.Span[index] = pending.Dequeue();
                    }

                    return count;
                }

                if (finReceived)
                {
                    return 0;
                }

                await TakeFromTunnelAsync();
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
            }
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            for (int offset = 0; offset < buffer.Length; offset += SegmentBytes)
            {
                var chunk = buffer.Slice(offset, Math.Min(SegmentBytes, buffer.Length - offset));
                await client.SendTcpAsync(new TcpSegment(ClientPort, port, clientNext, serverNext, TcpFlags.Psh | TcpFlags.Ack, 65535, null, chunk));
                clientNext += (uint)chunk.Length;
            }
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        private async Task TakeFromTunnelAsync()
        {
            foreach (TcpSegment segment in client.TakeSegments())
            {
                if (segment.Sequence != serverNext)
                {
                    continue;
                }

                foreach (byte value in segment.Payload.Span)
                {
                    pending.Enqueue(value);
                    everything.Add(value);
                }

                serverNext += (uint)segment.Payload.Length;
                if (segment.Flags.HasFlag(TcpFlags.Fin))
                {
                    finReceived = true;
                    serverNext++;
                }

                if (segment.SequenceLength > 0)
                {
                    await client.SendTcpAsync(new TcpSegment(ClientPort, port, clientNext, serverNext, TcpFlags.Ack, 65535, null, default));
                }
            }
        }
    }
}
