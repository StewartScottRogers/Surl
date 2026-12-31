using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Cryptography.Curve25519;
using Surl.Cryptography.Curve448;
using Surl.Cryptography.MlKem;
using Surl.Cryptography.Sm2;

namespace Surl.Tls13;

/// <summary>
/// The client side of a TLS 1.3 handshake, written in the test project from RFC 8446 sections
/// 4.4 and 7.1 and sharing no code with the server's key schedule, transcript or messages. It
/// holds one key share's private key, checks the server's flight - the ServerHello, the
/// CertificateVerify signature with the certificate's public key, and the server's Finished -
/// derives every secret on its own, and writes the client's Finished.
/// </summary>
internal sealed class UnitTestTlsClient
{
    private readonly Func<byte[], byte[]> agree;

    private UnitTestTlsClient(ushort group, byte[] publicShare, Func<byte[], byte[]> agree)
    {
        Group = group;
        PublicShare = publicShare;
        this.agree = agree;
    }

    /// <summary>The group of the client's key share.</summary>
    public ushort Group { get; }

    /// <summary>The client's key_exchange value.</summary>
    public byte[] PublicShare { get; }

    /// <summary>The server's key_exchange value from the last ServerHello this client verified.</summary>
    public byte[] ServerShare { get; private set; } = [];

    /// <summary>A client with an x448 share (RFC 7748 section 6.2).</summary>
    public static UnitTestTlsClient WithX448Share()
    {
        var privateKey = RandomNumberGenerator.GetBytes(X448.KeySize);
        var publicKey = new byte[X448.KeySize];
        X448.ComputePublicKey(privateKey, publicKey);
        return new UnitTestTlsClient(0x001E, publicKey, serverShare =>
        {
            var shared = new byte[X448.KeySize];
            X448.ScalarMultiply(privateKey, serverShare, shared);
            return shared;
        });
    }

    /// <summary>A client with a curveSM2 share (RFC 8998): an uncompressed point, and the x-coordinate of the product as the secret.</summary>
    public static UnitTestTlsClient WithCurveSm2Share()
    {
        var privateKey = RandomNumberGenerator.GetBytes(CurveSm2.PrivateKeySize);
        var publicKey = new byte[CurveSm2.PublicKeySize];
        CurveSm2.ComputePublicKey(privateKey, publicKey);
        return new UnitTestTlsClient(0x0029, publicKey, serverShare =>
        {
            var shared = new byte[CurveSm2.SharedSecretSize];
            Assert.IsTrue(CurveSm2.TryComputeSharedSecret(privateKey, serverShare, shared));
            return shared;
        });
    }

    public static UnitTestTlsClient WithX25519Share() => WithX25519PrivateKey(RandomNumberGenerator.GetBytes(X25519.KeySize));

    /// <summary>
    /// A client with an X25519MLKEM768 share (draft-ietf-tls-ecdhe-mlkem): an ML-KEM-768
    /// encapsulation key then an x25519 key. It splits the server's share into the ciphertext and
    /// the x25519 key, and its shared secret is ML-KEM's then x25519's.
    /// </summary>
    public static UnitTestTlsClient WithX25519MlKem768Share()
    {
        var encapsulationKey = new byte[MlKem768.EncapsulationKeySize];
        var decapsulationKey = new byte[MlKem768.DecapsulationKeySize];
        MlKem768.GenerateKey(RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32), encapsulationKey, decapsulationKey);
        var x25519 = WithX25519PrivateKey(RandomNumberGenerator.GetBytes(X25519.KeySize));
        return new UnitTestTlsClient(0x11EC, [.. encapsulationKey, .. x25519.PublicShare], serverShare =>
        {
            Assert.HasCount(MlKem768.CiphertextSize + X25519.KeySize, serverShare);
            var mlKemSecret = new byte[MlKem768.SharedSecretSize];
            Assert.IsTrue(MlKem768.TryDecapsulate(decapsulationKey, serverShare.AsSpan(0, MlKem768.CiphertextSize), mlKemSecret));
            return [.. mlKemSecret, .. x25519.agree(serverShare[MlKem768.CiphertextSize..])];
        });
    }

    /// <summary>
    /// A client with an ffdhe2048 or ffdhe3072 share (RFC 7919 appendix A, RFC 8446 section
    /// 4.2.8.1): Y = 2^x mod p, and the secret Z = Y_server^x mod p, both padded to the length of p.
    /// </summary>
    public static UnitTestTlsClient WithFiniteFieldShare(ushort group)
    {
        var prime = UnitTestFiniteFieldPrimes.Of(group);
        var length = (int)((prime.GetBitLength() + 7) / 8);
        var exponent = new BigInteger(RandomNumberGenerator.GetBytes(40), isUnsigned: true);
        return new UnitTestTlsClient(group, Padded(BigInteger.ModPow(2, exponent, prime), length), serverShare =>
        {
            Assert.HasCount(length, serverShare);
            return Padded(BigInteger.ModPow(new BigInteger(serverShare, isUnsigned: true, isBigEndian: true), exponent, prime), length);
        });
    }

    /// <summary>
    /// A client with a SecP256r1MLKEM768 (<c>0x11EB</c>) or SecP384r1MLKEM1024 (<c>0x11ED</c>) share
    /// (draft-ietf-tls-ecdhe-mlkem): the uncompressed point then the ML-KEM encapsulation key. It
    /// splits the server's share into the point and the ciphertext, and its shared secret is the
    /// ECDH secret then ML-KEM's.
    /// </summary>
    public static UnitTestTlsClient WithClassicalFirstHybridShare(ushort group)
    {
        var classical = group switch
        {
            0x11EB => WithEllipticCurveShare(0x0017),
            0x11EE => WithCurveSm2Share(),
            _ => WithEllipticCurveShare(0x0018),
        };
        var (encapsulationKey, decapsulate) = group == 0x11ED ? MlKem1024Key() : MlKem768Key();
        return new UnitTestTlsClient(group, [.. classical.PublicShare, .. encapsulationKey], serverShare =>
        {
            var split = classical.PublicShare.Length;
            return [.. classical.agree(serverShare[..split]), .. decapsulate(serverShare[split..])];
        });
    }

    private static (byte[] EncapsulationKey, Func<byte[], byte[]> Decapsulate) MlKem768Key()
    {
        var encapsulationKey = new byte[MlKem768.EncapsulationKeySize];
        var decapsulationKey = new byte[MlKem768.DecapsulationKeySize];
        MlKem768.GenerateKey(RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32), encapsulationKey, decapsulationKey);
        return (encapsulationKey, ciphertext =>
        {
            var secret = new byte[MlKem768.SharedSecretSize];
            Assert.IsTrue(MlKem768.TryDecapsulate(decapsulationKey, ciphertext, secret));
            return secret;
        }
        );
    }

    private static (byte[] EncapsulationKey, Func<byte[], byte[]> Decapsulate) MlKem1024Key()
    {
        var encapsulationKey = new byte[MlKem1024.EncapsulationKeySize];
        var decapsulationKey = new byte[MlKem1024.DecapsulationKeySize];
        MlKem1024.GenerateKey(RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32), encapsulationKey, decapsulationKey);
        return (encapsulationKey, ciphertext =>
        {
            var secret = new byte[MlKem1024.SharedSecretSize];
            Assert.IsTrue(MlKem1024.TryDecapsulate(decapsulationKey, ciphertext, secret));
            return secret;
        }
        );
    }

    private static byte[] Padded(BigInteger value, int length)
    {
        var bytes = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        return [.. new byte[length - bytes.Length], .. bytes];
    }

    /// <summary>The client of RFC 8448 section 3, with that trace's x25519 private key.</summary>
    public static UnitTestTlsClient WithRfc8448ClientShare() => WithX25519PrivateKey(Rfc8448.ClientEphemeralPrivateKey);

    public static UnitTestTlsClient WithEllipticCurveShare(ushort group) => WithEllipticCurveShare(group, CurveOf(group));

    public static ECCurve CurveOf(ushort group) => group switch
    {
        0x0017 => ECCurve.NamedCurves.nistP256,
        0x0018 => ECCurve.NamedCurves.nistP384,
        _ => ECCurve.NamedCurves.nistP521,
    };

    private static UnitTestTlsClient WithX25519PrivateKey(byte[] privateKey)
    {
        var publicKey = new byte[X25519.KeySize];
        X25519.ComputePublicKey(privateKey, publicKey);
        return new UnitTestTlsClient(0x001D, publicKey, serverShare =>
        {
            var shared = new byte[X25519.KeySize];
            X25519.ScalarMultiply(privateKey, serverShare, shared);
            return shared;
        });
    }

    public static UnitTestTlsClient WithEllipticCurveShare(ushort group, ECCurve curve)
    {
        var key = ECDiffieHellman.Create(curve);
        var point = key.ExportParameters(false).Q;
        return new UnitTestTlsClient(group, [0x04, .. point.X!, .. point.Y!], serverShare =>
        {
            var length = (serverShare.Length - 1) / 2;
            using var peer = ECDiffieHellman.Create(new ECParameters
            {
                Curve = curve,
                Q = new ECPoint { X = serverShare[1..(1 + length)], Y = serverShare[(1 + length)..] },
            });
            return key.DeriveRawSecretAgreement(peer.PublicKey);
        });
    }

    /// <summary>Replaces <paramref name="share"/>'s bytes in a recorded ClientHello with this client's public share, which is as long.</summary>
    public byte[] WithShareReplaced(byte[] clientHello, ReadOnlySpan<byte> share)
    {
        Assert.HasCount(share.Length, PublicShare);
        var copy = clientHello.ToArray();
        var index = copy.AsSpan().IndexOf(share);
        Assert.IsGreaterThanOrEqualTo(0, index);
        PublicShare.CopyTo(copy, index);
        return copy;
    }

    /// <summary>
    /// Checks the server's flight against the transcript so far - the ClientHello, or after a
    /// HelloRetryRequest the message_hash, the HelloRetryRequest and the second ClientHello - and
    /// returns what the client derived.
    /// </summary>
    public UnitTestVerifiedFlight VerifyServerFlight(IReadOnlyList<byte[]> transcriptBeforeServerHello, byte[] initial, byte[] handshake)
    {
        var (suite, group, serverShare) = ReadServerHello(initial);
        Assert.AreEqual(Group, group, "The ServerHello's key share is not for the client's group.");
        var hash = suite == 0x1302 ? HashAlgorithmName.SHA384 : HashAlgorithmName.SHA256;
        var hashLength = suite == 0x1302 ? 48 : 32;
        var transcript = new List<byte>(transcriptBeforeServerHello.SelectMany(message => message));
        transcript.AddRange(initial);
        ServerShare = serverShare;
        var sharedSecret = agree(serverShare);

        var early = HKDF.Extract(hash, new byte[hashLength], new byte[hashLength]);
        var emptyHash = CryptographicOperations.HashData(hash, []);
        var handshakeSecret = HKDF.Extract(hash, sharedSecret, ExpandLabel(hash, early, "derived", emptyHash, hashLength));
        var helloHash = CryptographicOperations.HashData(hash, [.. transcript]);
        var clientHandshake = ExpandLabel(hash, handshakeSecret, "c hs traffic", helloHash, hashLength);
        var serverHandshake = ExpandLabel(hash, handshakeSecret, "s hs traffic", helloHash, hashLength);

        var messages = SplitMessages(handshake);
        var certificateRequest = messages[1][0] == 13 ? messages[1] : null;
        if (certificateRequest is not null)
        {
            messages.RemoveAt(1);
        }

        CollectionAssert.AreEqual(new byte[] { 8, 11, 15, 20 }, messages.Select(message => message[0]).ToArray());
        transcript.AddRange(messages[0]);
        transcript.AddRange(certificateRequest ?? []);
        transcript.AddRange(messages[1]);
        VerifyCertificateVerify(messages[1], messages[2], CryptographicOperations.HashData(hash, [.. transcript]));
        transcript.AddRange(messages[2]);
        var expectedServerVerifyData = Hmac(hash, ExpandLabel(hash, serverHandshake, "finished", [], hashLength), CryptographicOperations.HashData(hash, [.. transcript]));
        CollectionAssert.AreEqual(expectedServerVerifyData, messages[3][4..], "The server's Finished does not verify.");
        transcript.AddRange(messages[3]);

        var serverFinishedHash = CryptographicOperations.HashData(hash, [.. transcript]);
        var master = HKDF.Extract(hash, new byte[hashLength], ExpandLabel(hash, handshakeSecret, "derived", emptyHash, hashLength));
        var clientVerifyData = Hmac(hash, ExpandLabel(hash, clientHandshake, "finished", [], hashLength), CryptographicOperations.HashData(hash, [.. transcript]));
        return new UnitTestVerifiedFlight(
            suite,
            messages[0],
            certificateRequest,
            messages[1],
            messages[2],
            new TlsTrafficSecrets(clientHandshake, serverHandshake),
            new TlsTrafficSecrets(
                ExpandLabel(hash, master, "c ap traffic", serverFinishedHash, hashLength),
                ExpandLabel(hash, master, "s ap traffic", serverFinishedHash, hashLength)),
            [20, 0, 0, (byte)hashLength, .. clientVerifyData],
            hash,
            [.. transcript]);
    }

    /// <summary>
    /// The accept_confirmation of RFC 9849 section 7.2, computed from the ClientHelloInner and the
    /// ServerHello: the last 8 bytes of the server random are zeroed, and the secret is extracted
    /// from the inner random.
    /// </summary>
    public static byte[] EchAcceptConfirmation(HashAlgorithmName hash, byte[] clientHelloInner, byte[] serverHello) =>
        EchAcceptConfirmation(hash, clientHelloInner, [clientHelloInner], serverHello);

    /// <summary>
    /// The same after a HelloRetryRequest: the transcript before the ServerHello is the message_hash
    /// of ClientHelloInner1, the HelloRetryRequest and ClientHelloInner2.
    /// </summary>
    public static byte[] EchAcceptConfirmation(
        HashAlgorithmName hash, byte[] clientHelloInner1, IReadOnlyList<byte[]> transcriptBeforeServerHello, byte[] serverHello)
    {
        var confirmationHello = serverHello.ToArray();
        confirmationHello.AsSpan(30, 8).Clear();
        return EchConfirmation(
            hash, clientHelloInner1, "ech accept confirmation", [.. transcriptBeforeServerHello.SelectMany(message => message), .. confirmationHello]);
    }

    /// <summary>
    /// The hrr_accept_confirmation of RFC 9849 section 7.2.1, over the message_hash of
    /// ClientHelloInner1 and the HelloRetryRequest with its confirmation, its last 8 bytes, zeroed.
    /// </summary>
    public static byte[] EchHelloRetryRequestConfirmation(HashAlgorithmName hash, byte[] clientHelloInner1, byte[] helloRetryRequest) =>
        EchConfirmation(
            hash,
            clientHelloInner1,
            "hrr ech accept confirmation",
            [.. MessageHash(hash, clientHelloInner1), .. helloRetryRequest[..^8], .. new byte[8]]);

    private static byte[] EchConfirmation(HashAlgorithmName hash, byte[] clientHelloInner1, string label, byte[] transcript)
    {
        var transcriptHash = CryptographicOperations.HashData(hash, transcript);
        var secret = HKDF.Extract(hash, clientHelloInner1[6..38], new byte[transcriptHash.Length]);
        return ExpandLabel(hash, secret, label, transcriptHash, 8);
    }

    /// <summary>The message_hash message that replaces ClientHello1 in the transcript (RFC 8446 section 4.4.1).</summary>
    public static byte[] MessageHash(HashAlgorithmName hash, byte[] clientHello1)
    {
        var digest = CryptographicOperations.HashData(hash, clientHello1);
        return [254, 0, 0, (byte)digest.Length, .. digest];
    }

    private static (ushort Suite, ushort Group, byte[] Share) ReadServerHello(byte[] message)
    {
        Assert.AreEqual(2, message[0], "The Initial bytes are not a ServerHello.");
        var body = message.AsSpan(4);
        var sessionIdLength = body[34];
        var afterSessionId = body[(35 + sessionIdLength)..];
        var suite = BinaryPrimitives.ReadUInt16BigEndian(afterSessionId);
        var extensions = afterSessionId[5..];
        while (!extensions.IsEmpty)
        {
            var type = BinaryPrimitives.ReadUInt16BigEndian(extensions);
            var length = BinaryPrimitives.ReadUInt16BigEndian(extensions[2..]);
            if (type == 0x0033)
            {
                var data = extensions.Slice(4, length);
                return (suite, BinaryPrimitives.ReadUInt16BigEndian(data), data[4..].ToArray());
            }

            extensions = extensions[(4 + length)..];
        }

        Assert.Fail("The ServerHello has no key_share.");
        return default;
    }

    private static void VerifyCertificateVerify(byte[] certificateMessage, byte[] certificateVerify, byte[] transcriptHash)
    {
        var contextLength = certificateMessage[4];
        var entryStart = 4 + 1 + contextLength + 3;
        var derLength = (certificateMessage[entryStart] << 16) | (certificateMessage[entryStart + 1] << 8) | certificateMessage[entryStart + 2];
        using var certificate = X509CertificateLoader.LoadCertificate(certificateMessage.AsSpan(entryStart + 3, derLength));
        var scheme = BinaryPrimitives.ReadUInt16BigEndian(certificateVerify.AsSpan(4));
        var signature = certificateVerify[8..];
        byte[] content = [.. Enumerable.Repeat((byte)0x20, 64), .. Encoding.ASCII.GetBytes("TLS 1.3, server CertificateVerify"), 0, .. transcriptHash];
        var verified = scheme switch
        {
            0x0804 => certificate.GetRSAPublicKey()!.VerifyData(content, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss),
            0x0403 => VerifyEcdsa(certificate, content, signature, HashAlgorithmName.SHA256),
            0x0503 => VerifyEcdsa(certificate, content, signature, HashAlgorithmName.SHA384),
            0x0603 => VerifyEcdsa(certificate, content, signature, HashAlgorithmName.SHA512),
            _ => false,
        };
        Assert.IsTrue(verified, $"The CertificateVerify signature (scheme 0x{scheme:X4}) does not verify with the certificate's public key.");
    }

    private static bool VerifyEcdsa(X509Certificate2 certificate, byte[] content, byte[] signature, HashAlgorithmName hash) =>
        certificate.GetECDsaPublicKey()!.VerifyData(content, signature, hash, DSASignatureFormat.Rfc3279DerSequence);

    private static List<byte[]> SplitMessages(byte[] bytes)
    {
        var messages = new List<byte[]>();
        var offset = 0;
        while (offset < bytes.Length)
        {
            var length = (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
            messages.Add(bytes[offset..(offset + 4 + length)]);
            offset += 4 + length;
        }

        return messages;
    }

    internal static byte[] ExpandLabel(HashAlgorithmName hash, byte[] secret, string label, byte[] context, int length)
    {
        var fullLabel = Encoding.ASCII.GetBytes("tls13 " + label);
        byte[] info = [(byte)(length >> 8), (byte)length, (byte)fullLabel.Length, .. fullLabel, (byte)context.Length, .. context];
        return HKDF.Expand(hash, secret, length, info);
    }

    internal static byte[] Hmac(HashAlgorithmName hash, byte[] key, byte[] data) => CryptographicOperations.HmacData(hash, key, data);
}
