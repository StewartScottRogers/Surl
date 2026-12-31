using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.Curve25519;
using Surl.Cryptography.Hpke;
using Surl.Tls13;

namespace Surl.Networking;

/// <summary>
/// A scripted TLS 1.3 client that offers Encrypted Client Hello (RFC 9849), written from RFC 8446 sections 4.4 and 7.1
/// and RFC 9849 sections 5 and 6.1, with TLS_AES_128_GCM_SHA256 and x25519. Its ClientHelloOuter names public.test and
/// seals a ClientHelloInner naming inner.test. Only the record protection is the library's.
/// </summary>
internal sealed class UnitTestEchClient
{
    private const int HashLength = 32;

    private readonly Stream transport;
    private readonly byte[] privateKey = RandomNumberGenerator.GetBytes(X25519.KeySize);
    private readonly byte[] random = RandomNumberGenerator.GetBytes(32);
    private readonly EchCipherSuite suite;
    private TlsRecordProtector? write;
    private TlsRecordUnprotector? read;

    public UnitTestEchClient(Stream transport, EchConfig config, EchCipherSuite? suite = null)
    {
        this.transport = transport;
        this.suite = suite ?? new EchCipherSuite(1, 1);
        Inner = Message(Extensions("inner.test", (0xFE0D, [1])));
        Outer = Seal(config);
    }

    /// <summary>The ClientHelloOuter handshake message.</summary>
    public byte[] Outer { get; }

    /// <summary>The ClientHelloInner handshake message the server rebuilds.</summary>
    public byte[] Inner { get; }

    /// <summary>
    /// Runs the handshake, with <paramref name="transcriptHello"/> - <see cref="Inner"/> when the server is to accept the
    /// offer, <see cref="Outer"/> when it is to go on with the outer hello - as the ClientHello of the transcript.
    /// </summary>
    public async Task HandshakeAsync(byte[] transcriptHello, CancellationToken cancellationToken)
    {
        await transport.WriteAsync((byte[])[22, 3, 1, (byte)(Outer.Length >> 8), (byte)Outer.Length, .. Outer], cancellationToken);

        var serverHello = (await ReadRecordAsync(cancellationToken))[5..];
        var shared = new byte[X25519.KeySize];
        X25519.ScalarMultiply(privateKey, ServerShare(serverHello), shared);
        var zeros = new byte[HashLength];
        var emptyHash = SHA256.HashData([]);
        var early = HKDF.Extract(HashAlgorithmName.SHA256, zeros, zeros);
        var handshakeSecret = HKDF.Extract(HashAlgorithmName.SHA256, shared, ExpandLabel(early, "derived", emptyHash));
        byte[] transcript = [.. transcriptHello, .. serverHello];
        var helloHash = SHA256.HashData(transcript);
        var clientHandshake = ExpandLabel(handshakeSecret, "c hs traffic", helloHash);
        var serverHandshake = ExpandLabel(handshakeSecret, "s hs traffic", helloHash);
        read = new TlsRecordUnprotector(TlsCipherSuite.Aes128GcmSha256, serverHandshake);
        write = new TlsRecordProtector(TlsCipherSuite.Aes128GcmSha256, clientHandshake);

        var flight = await ReadServerFlightAsync(cancellationToken);
        var finishedStart = flight.Length - (4 + HashLength);
        var expected = Finished(serverHandshake, [.. transcript, .. flight[..finishedStart]]);
        CollectionAssert.AreEqual(expected, flight[finishedStart..], "The server's Finished does not verify.");

        transcript = [.. transcript, .. flight];
        var serverFinishedHash = SHA256.HashData(transcript);
        await transport.WriteAsync(write.Protect(TlsContentType.Handshake, Finished(clientHandshake, transcript)), cancellationToken);

        var master = HKDF.Extract(HashAlgorithmName.SHA256, zeros, ExpandLabel(handshakeSecret, "derived", emptyHash));
        read = new TlsRecordUnprotector(TlsCipherSuite.Aes128GcmSha256, ExpandLabel(master, "s ap traffic", serverFinishedHash));
        write = new TlsRecordProtector(TlsCipherSuite.Aes128GcmSha256, ExpandLabel(master, "c ap traffic", serverFinishedHash));
    }

    public Task SendAsync(string text, CancellationToken cancellationToken) =>
        transport.WriteAsync(write!.Protect(TlsContentType.ApplicationData, Encoding.ASCII.GetBytes(text)), cancellationToken).AsTask();

    public async Task<string> ReceiveAsync(CancellationToken cancellationToken)
    {
        var plaintext = read!.Unprotect(await ReadRecordAsync(cancellationToken));

        return Encoding.ASCII.GetString(plaintext.Content);
    }

    // Skips the compatibility change_cipher_spec.
    private async Task<byte[]> ReadRecordAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var header = new byte[5];
            await transport.ReadExactlyAsync(header, cancellationToken);
            var record = new byte[5 + ((header[3] << 8) | header[4])];
            header.CopyTo(record, 0);
            await transport.ReadExactlyAsync(record.AsMemory(5), cancellationToken);
            if (record[0] != 20)
            {
                return record;
            }
        }
    }

    // The messages from EncryptedExtensions up to and including Finished (type 20).
    private async Task<byte[]> ReadServerFlightAsync(CancellationToken cancellationToken)
    {
        var flight = new List<byte>();
        var offset = 0;
        while (true)
        {
            flight.AddRange(read!.Unprotect(await ReadRecordAsync(cancellationToken)).Content);
            while (offset + 4 <= flight.Count)
            {
                var type = flight[offset];
                offset += 4 + ((flight[offset + 1] << 16) | (flight[offset + 2] << 8) | flight[offset + 3]);
                if (type == 20 && offset <= flight.Count)
                {
                    return [.. flight];
                }
            }
        }
    }

    private byte[] Seal(EchConfig config)
    {
        // RFC 9849 section 5.1: the encoded inner hello is the body without the handshake header, then padding.
        byte[] encoded = [.. Inner[4..], .. new byte[9]];
        var kem = (HpkeKem)config.Contents!.KemId;
        var ephemeral = RandomNumberGenerator.GetBytes(HpkeKeyPair.PrivateKeySize(kem));
        // A NIST scalar with a clear top bit is below the curve's order; a P-521 one needs its whole top byte clear.
        ephemeral[0] = kem == HpkeKem.DhKemP521HkdfSha512 ? (byte)0 : (byte)(ephemeral[0] & 0x7F);
        var context = HpkeBaseMode.SetupBaseS(
            new HpkeSuite(kem, (HpkeKdf)suite.KdfId, (HpkeAead)suite.AeadId),
            config.Contents!.PublicKey.Span,
            [.. "tls ech\0"u8, .. config.Encoded.Span],
            ephemeral,
            out var enc);
        var aad = OuterMessage(config, enc, new byte[encoded.Length + 16])[4..];

        return OuterMessage(config, enc, context.Seal(aad, encoded));
    }

    private byte[] OuterMessage(EchConfig config, byte[] enc, byte[] payload)
    {
        byte[] ech =
        [
            0, (byte)(suite.KdfId >> 8), (byte)suite.KdfId, (byte)(suite.AeadId >> 8), (byte)suite.AeadId, config.Contents!.ConfigId,
            (byte)(enc.Length >> 8), (byte)enc.Length, .. enc,
            (byte)(payload.Length >> 8), (byte)payload.Length, .. payload,
        ];

        return Message(Extensions("public.test", (0xFE0D, ech)));
    }

    private (ushort Type, byte[] Data)[] Extensions(string serverName, (ushort, byte[]) encryptedClientHello)
    {
        var name = Encoding.ASCII.GetBytes(serverName);
        var publicKey = new byte[X25519.KeySize];
        X25519.ComputePublicKey(privateKey, publicKey);

        return
        [
            (0x0000, [0, (byte)(name.Length + 3), 0, 0, (byte)name.Length, .. name]),
            (0x002B, [2, 3, 4]),
            (0x000A, [0, 2, 0, 0x1D]),
            (0x000D, [0, 4, 4, 3, 8, 4]),
            (0x0033, [0, 36, 0, 0x1D, 0, 32, .. publicKey]),
            encryptedClientHello,
        ];
    }

    private byte[] Message((ushort Type, byte[] Data)[] extensions)
    {
        byte[] block =
        [
            .. extensions.SelectMany(extension => (byte[])
                [(byte)(extension.Type >> 8), (byte)extension.Type, (byte)(extension.Data.Length >> 8), (byte)extension.Data.Length, .. extension.Data]),
        ];
        byte[] body = [3, 3, .. random, 0, 0, 2, 0x13, 0x01, 1, 0, (byte)(block.Length >> 8), (byte)block.Length, .. block];

        return [1, 0, (byte)(body.Length >> 8), (byte)body.Length, .. body];
    }

    private static byte[] ServerShare(byte[] serverHello)
    {
        var start = serverHello.AsSpan().IndexOf(new byte[] { 0x00, 0x33, 0x00, 0x24, 0x00, 0x1D, 0x00, 0x20 });
        Assert.IsGreaterThan(0, start);

        return serverHello[(start + 8)..(start + 8 + X25519.KeySize)];
    }

    private static byte[] Finished(byte[] trafficSecret, byte[] transcript) =>
        [
            20, 0, 0, HashLength,
            .. CryptographicOperations.HmacData(HashAlgorithmName.SHA256, ExpandLabel(trafficSecret, "finished", []), SHA256.HashData(transcript)),
        ];

    private static byte[] ExpandLabel(byte[] secret, string label, byte[] context)
    {
        var fullLabel = Encoding.ASCII.GetBytes("tls13 " + label);
        byte[] info = [0, HashLength, (byte)fullLabel.Length, .. fullLabel, (byte)context.Length, .. context];

        return HKDF.Expand(HashAlgorithmName.SHA256, secret, HashLength, info);
    }
}
