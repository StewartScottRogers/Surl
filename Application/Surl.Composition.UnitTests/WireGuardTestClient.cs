using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Surl.Cryptography.Blake2s;
using Surl.Cryptography.ChaCha20;
using Surl.Cryptography.Noise;
using Surl.Cryptography.Poly1305;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Composition;

/// <summary>A datagram flow a test feeds by hand and reads the peer's sends from.</summary>
internal sealed class ChannelDatagramFlow(byte[] firstDatagram) : IDatagramFlow
{
    private readonly Channel<byte[]> toPeer = Channel.CreateUnbounded<byte[]>();
    private readonly Channel<byte[]> fromPeer = Channel.CreateUnbounded<byte[]>();

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 51820);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 40000);

    public ReadOnlyMemory<byte> FirstDatagram { get; } = firstDatagram;

    public void Deliver(byte[] datagram) => toPeer.Writer.TryWrite(datagram);

    public ValueTask<byte[]> NextSentAsync(CancellationToken cancellationToken) => fromPeer.Reader.ReadAsync(cancellationToken);

    public async ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken) => await toPeer.Reader.ReadAsync(cancellationToken);

    public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken)
    {
        fromPeer.Writer.TryWrite(datagram.ToArray());

        return ValueTask.CompletedTask;
    }

    public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// A WireGuard client written from the whitepaper for the composition's tests: it handshakes through the library's initiator, seals IPv4 packets into
/// type 4 messages (RFC 8439 section 2.8, written again here) and speaks just enough TCP to send one request and read the reply.
/// </summary>
internal sealed class WireGuardTestClient
{
    public static readonly IPAddress ClientAddress = IPAddress.Parse("10.77.0.2");
    public static readonly IPAddress PeerAddress = IPAddress.Parse("10.77.0.1");

    private const ushort ClientPort = 40000;
    private readonly NoiseIkPsk2Initiator initiator;
    private readonly byte[] peerPublicKey;
    private readonly ChannelDatagramFlow flow;
    private NoiseTransportKeys? keys;
    private uint peerIndex;
    private ulong counter;

    public WireGuardTestClient(byte[] privateKey, byte[] peerPublicKey)
    {
        initiator = new NoiseIkPsk2Initiator(new FillingNoiseRandom(), privateKey, peerPublicKey, new byte[32]);
        this.peerPublicKey = peerPublicKey;
        flow = new ChannelDatagramFlow(Initiation());
    }

    public static byte[] PublicKeyOf(byte[] privateKey) =>
        new NoiseIkPsk2Initiator(new FillingNoiseRandom(), privateKey, new byte[32], new byte[32]).StaticPublicKey;

    public ChannelDatagramFlow Flow => flow;

    /// <summary>Reads the peer's type 2 response and keeps the transport keys.</summary>
    public async Task FinishHandshakeAsync(CancellationToken cancellationToken)
    {
        var response = await flow.NextSentAsync(cancellationToken);
        keys = initiator.ReadResponse(response.AsSpan(12, 48)).TransportKeys ?? throw new AssertFailedException("The response was not authentic.");
        peerIndex = BinaryPrimitives.ReadUInt32LittleEndian(response.AsSpan(4));
    }

    /// <summary>Opens a TCP connection to the peer's <paramref name="port"/>, sends <paramref name="request"/> and returns what the peer sent back until it holds <paramref name="expected"/>.</summary>
    public async Task<string> RequestAsync(ushort port, string request, string expected, CancellationToken cancellationToken)
    {
        SendTcp(new TcpSegment(ClientPort, port, 1000, 0, TcpFlags.Syn, 65535, 1460, default));
        var synAck = await NextSegmentAsync(cancellationToken);
        SendTcp(new TcpSegment(ClientPort, port, 1001, synAck.Sequence + 1, TcpFlags.Ack, 65535, null, default));
        SendTcp(new TcpSegment(ClientPort, port, 1001, synAck.Sequence + 1, TcpFlags.Psh | TcpFlags.Ack, 65535, null, Encoding.ASCII.GetBytes(request)));
        var received = new StringBuilder();
        while (!received.ToString().Contains(expected, StringComparison.Ordinal))
        {
            var segment = await NextSegmentAsync(cancellationToken);
            received.Append(Encoding.ASCII.GetString(segment.Payload.Span));
        }

        return received.ToString();
    }

    private byte[] Initiation()
    {
        var message = new byte[148];
        message[0] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(4), 0x01020304);
        initiator.WriteInitiation(Tai64N.Encode(DateTimeOffset.UtcNow)).Message.CopyTo(message, 8);
        var mac1Key = Blake2s.Hash256([.. Encoding.ASCII.GetBytes("mac1----"), .. peerPublicKey]);
        Blake2s.Mac128(mac1Key, message.AsSpan(0, 116)).CopyTo(message, 116);

        return message;
    }

    private void SendTcp(TcpSegment segment)
    {
        var packet = Ipv4PacketWriter.Write(new Ipv4Packet(
            ClientAddress, PeerAddress, Ipv4Protocols.Tcp, (ushort)counter, 64, TcpSegmentWriter.Write(segment, ClientAddress, PeerAddress)));
        var padded = new byte[(packet.Length + 15) / 16 * 16];
        packet.CopyTo(padded, 0);
        var header = new byte[16];
        header[0] = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), peerIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), counter);
        flow.Deliver([.. header, .. Aead(keys!.SendKey, counter++, padded, open: false)!]);
    }

    private async Task<TcpSegment> NextSegmentAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var message = await flow.NextSentAsync(cancellationToken);
            var padded = Aead(keys!.ReceiveKey, BinaryPrimitives.ReadUInt64LittleEndian(message.AsSpan(8)), message[16..], open: true)
                ?? throw new AssertFailedException("A transport message was not authentic.");
            if (padded.Length == 0)
            {
                continue;
            }

            var ip = Ipv4PacketReader.Read(padded[..BinaryPrimitives.ReadUInt16BigEndian(padded.AsSpan(2))]).Packet!;

            return TcpSegmentReader.Read(ip.Payload.Span, ip.Source, ip.Destination).Segment!;
        }
    }

    private static byte[]? Aead(byte[] key, ulong sequence, byte[] input, bool open)
    {
        var nonce = new byte[12];
        BinaryPrimitives.WriteUInt64LittleEndian(nonce.AsSpan(4), sequence);
        var text = open ? input[..^16] : input;
        var block = new byte[64];
        ChaCha20.ComputeBlock(key, nonce, 0, block);
        var lengths = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(lengths.AsSpan(8), (ulong)text.Length);

        var output = new byte[text.Length];
        if (open)
        {
            var expected = Tag(block, text, lengths);
            if (!CryptographicOperations.FixedTimeEquals(expected, input[^16..]))
            {
                return null;
            }

            ChaCha20.ApplyKeyStream(key, nonce, 1, text, output);

            return output;
        }

        ChaCha20.ApplyKeyStream(key, nonce, 1, text, output);

        return [.. output, .. Tag(block, output, lengths)];
    }

    private static byte[] Tag(byte[] block, byte[] ciphertext, byte[] lengths) =>
        Poly1305.ComputeTag(block.AsSpan(0, 32), [.. ciphertext, .. new byte[(16 - ciphertext.Length % 16) % 16], .. lengths]);

    private sealed class FillingNoiseRandom : INoiseRandom
    {
        private byte next = 100;

        public void Fill(Span<byte> destination) => destination.Fill(next++);
    }
}
