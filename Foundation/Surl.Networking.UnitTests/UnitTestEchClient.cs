using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.Curve25519;
using Surl.Cryptography.Hpke;
using Surl.Tls13;

namespace Surl.Networking;

/// <summary>
/// A scripted TLS 1.3 client that offers Encrypted Client Hello (RFC 9849), written from RFC 8446 sections 4.4 and 7.1
/// and RFC 9849 sections 5 and 6.1, with TLS_AES_128_GCM_SHA256. It offers a key share for every group it names -
/// x25519, secp256r1 and secp384r1 unless the test names fewer - and follows whichever the ServerHello picks. Its
/// ClientHelloOuter names public.test and seals a ClientHelloInner naming inner.test. Only the record protection is the
/// library's.
/// </summary>
internal sealed class UnitTestEchClient
{
    public const ushort Secp256r1 = 0x0017;
    public const ushort Secp384r1 = 0x0018;
    public const ushort X25519Group = 0x001D;

    private const int HashLength = 32;

    private readonly Stream transport;
    private readonly ushort[] groups;
    private readonly byte[] privateKey = RandomNumberGenerator.GetBytes(X25519.KeySize);
    private readonly ECDiffieHellman secp256r1 = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDiffieHellman secp384r1 = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP384);
    private readonly byte[] random = RandomNumberGenerator.GetBytes(32);
    private readonly EchCipherSuite suite;
    private TlsRecordProtector? write;
    private TlsRecordUnprotector? read;

    public UnitTestEchClient(Stream transport, EchConfig config, EchCipherSuite? suite = null, ushort[]? groups = null)
    {
        this.transport = transport;
        this.groups = groups ?? [X25519Group, Secp256r1, Secp384r1];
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

        var record = await ReadRecordAsync(cancellationToken);
        var serverHello = record[5..];
        var shared = SharedSecret(record);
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
        byte[] supported = [.. groups.SelectMany(UInt16Bytes)];
        byte[] shares = [.. groups.SelectMany(group => (byte[])[.. UInt16Bytes(group), .. Vector(PublicKey(group))])];

        return
        [
            (0x0000, [0, (byte)(name.Length + 3), 0, 0, (byte)name.Length, .. name]),
            (0x002B, [2, 3, 4]),
            (0x000A, Vector(supported)),
            (0x000D, [0, 4, 4, 3, 8, 4]),
            (0x0033, Vector(shares)),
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

    private static byte[] UInt16Bytes(ushort value) => [(byte)(value >> 8), (byte)value];

    // A TLS vector with a two-byte length.
    private static byte[] Vector(byte[] content) => [.. UInt16Bytes((ushort)content.Length), .. content];

    private static int ReadUInt16(byte[] bytes, int offset) => (bytes[offset] << 8) | bytes[offset + 1];

    private byte[] PublicKey(ushort group)
    {
        if (group == X25519Group)
        {
            var publicKey = new byte[X25519.KeySize];
            X25519.ComputePublicKey(privateKey, publicKey);

            return publicKey;
        }

        var point = NistKey(group).ExportParameters(false).Q;

        return [4, .. point.X!, .. point.Y!];
    }

    private ECDiffieHellman NistKey(ushort group) => group == Secp256r1 ? secp256r1 : secp384r1;

    // RFC 8446 section 4.2.8: the ServerHello's key_share names the group the server picked and carries its share.
    private byte[] SharedSecret(byte[] record)
    {
        var share = KeyShareOf(record);
        var group = share.Length > 4 ? (ushort)ReadUInt16(share, 0) : (ushort)0;
        CollectionAssert.Contains(groups, group, Unexpected(record));
        var peer = share[4..];
        if (group == X25519Group)
        {
            var shared = new byte[X25519.KeySize];
            X25519.ScalarMultiply(privateKey, peer, shared);

            return shared;
        }

        var key = NistKey(group);
        var half = (peer.Length - 1) / 2;
        using var peerKey = ECDiffieHellman.Create(new ECParameters
        {
            Curve = key.ExportParameters(false).Curve,
            Q = new ECPoint { X = peer[1..(1 + half)], Y = peer[(1 + half)..] },
        });

        return key.DeriveRawSecretAgreement(peerKey.PublicKey);
    }

    // The data of the key_share extension of a ServerHello record; fails, showing the record, when it is no such record.
    private static byte[] KeyShareOf(byte[] record)
    {
        // Record header (5), handshake header (4), version (2), random (32), then the session ID.
        const int SessionIdAt = 5 + 4 + 2 + 32;
        Assert.IsTrue(record[0] == 22 && record.Length > SessionIdAt && record[5] == 2, Unexpected(record));

        // Past the session ID: cipher suite (2), compression method (1), extensions length (2).
        var offset = SessionIdAt + 1 + record[SessionIdAt] + 5;
        while (offset + 4 <= record.Length)
        {
            var length = ReadUInt16(record, offset + 2);
            if (ReadUInt16(record, offset) == 0x0033)
            {
                return record[(offset + 4)..(offset + 4 + length)];
            }

            offset += 4 + length;
        }

        Assert.Fail(Unexpected(record));

        return [];
    }

    private static string Unexpected(byte[] record) =>
        $"Expected a ServerHello with a share for an offered group, but the server sent {Convert.ToHexString(record)}.";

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
