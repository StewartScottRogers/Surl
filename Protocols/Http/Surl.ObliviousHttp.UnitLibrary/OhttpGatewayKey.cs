using System.Buffers.Binary;
using System.Security.Cryptography;
using Surl.Cryptography.Hpke;

namespace Surl.ObliviousHttp;

/// <summary>
/// An Oblivious Gateway Resource's key (RFC 9458 section 3): one X25519 key with a key identifier, advertised with HKDF-SHA256 and
/// both AEADs (AES-128-GCM and ChaCha20-Poly1305), the shape of RFC 9458 Appendix A. It writes the key configuration and opens
/// encapsulated requests; nothing here is static or shared, so any number of keys live side by side.
/// </summary>
public sealed class OhttpGatewayKey
{
    /// <summary>The most bytes of encapsulated request <see cref="OpenRequest" /> accepts unless told otherwise: 1 MiB (ADR-0215 decision 3).</summary>
    public const int DefaultMaxEncapsulatedBytes = 1024 * 1024;

    /// <summary>The HPKE KDF identifier of HKDF-SHA256.</summary>
    public const ushort KdfId = 0x0001;

    private const int HeaderSize = 7;

    private static readonly byte[] InfoPrefix = [.. "message/bhttp request"u8, 0];

    private readonly byte[] privateKey;

    /// <summary>Makes a key from its private bytes.</summary>
    /// <param name="keyId">The 8-bit key identifier.</param>
    /// <param name="privateKey">An X25519 private key, 32 bytes.</param>
    /// <exception cref="ArgumentException">The key is not 32 bytes.</exception>
    public OhttpGatewayKey(byte keyId, ReadOnlySpan<byte> privateKey)
    {
        this.privateKey = privateKey.ToArray();
        KeyId = keyId;
        PublicKey = HpkeBaseMode.ComputePublicKey(this.privateKey);
        Configuration = new OhttpKeyConfiguration(
            keyId,
            OhttpKeyConfigurationCodec.X25519KemId,
            PublicKey,
            [new OhttpSymmetricSuite(KdfId, (ushort)HpkeAead.Aes128Gcm), new OhttpSymmetricSuite(KdfId, (ushort)HpkeAead.ChaCha20Poly1305)]);
    }

    /// <summary>The 8-bit key identifier.</summary>
    public byte KeyId { get; }

    /// <summary>The X25519 public key, 32 bytes.</summary>
    public byte[] PublicKey { get; }

    /// <summary>The key configuration the gateway advertises.</summary>
    public OhttpKeyConfiguration Configuration { get; }

    /// <summary>Makes a key from <paramref name="random" />, so a seeded source gives the same key every run.</summary>
    /// <param name="keyId">The 8-bit key identifier.</param>
    /// <param name="random">Supplies 32 bytes from <see cref="IOhttpRandom.KeyLabel" />.</param>
    /// <returns>The key.</returns>
    public static OhttpGatewayKey Create(byte keyId, IOhttpRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        byte[] privateKeyBytes = new byte[HpkeBaseMode.KeySize];
        random.NextBytes(IOhttpRandom.KeyLabel, privateKeyBytes);
        return new OhttpGatewayKey(keyId, privateKeyBytes);
    }

    /// <summary>Writes the key configuration as an <c>application/ohttp-keys</c> body (RFC 9458 section 3.2).</summary>
    /// <returns>The body: the one configuration behind its 2-byte length.</returns>
    public byte[] WriteKeyCollection() => OhttpKeyConfigurationCodec.WriteCollection([Configuration]);

    /// <summary>Opens a <c>message/ohttp-req</c> body and decodes the Binary HTTP request inside it (RFC 9458 section 4.3).</summary>
    /// <param name="encapsulatedRequest">The body.</param>
    /// <param name="maxEncapsulatedBytes">The most bytes of body to accept.</param>
    /// <param name="binaryHttpLimits">The limits for the decoded message, or <see langword="null"/> for the defaults.</param>
    /// <returns>The named outcome, and the request and response sealer when it opened. Never throws for a peer's bytes.</returns>
    public OhttpOpenedRequest OpenRequest(
        ReadOnlySpan<byte> encapsulatedRequest,
        int maxEncapsulatedBytes = DefaultMaxEncapsulatedBytes,
        BinaryHttpLimits? binaryHttpLimits = null)
    {
        OhttpOpenOutcome early = CheckHeader(encapsulatedRequest, maxEncapsulatedBytes);
        if (early != OhttpOpenOutcome.Opened)
        {
            return Failed(early);
        }

        HpkeAead aead = (HpkeAead)BinaryPrimitives.ReadUInt16BigEndian(encapsulatedRequest[5..]);
        byte[] enc = encapsulatedRequest.Slice(HeaderSize, HpkeBaseMode.KeySize).ToArray();
        byte[] info = [.. InfoPrefix, .. encapsulatedRequest[..HeaderSize]];
        HpkeContext context;
        try
        {
            context = HpkeBaseMode.SetupBaseR(enc, privateKey, info, aead);
        }
        catch (CryptographicException)
        {
            return Failed(OhttpOpenOutcome.OpenFailed);
        }

        if (context.TryOpen([], encapsulatedRequest[(HeaderSize + HpkeBaseMode.KeySize)..], out byte[] plaintext) != HpkeOpenResult.Opened)
        {
            return Failed(OhttpOpenOutcome.OpenFailed);
        }

        BinaryHttpDecoding<BinaryHttpRequest> decoding = BinaryHttpReader.ReadRequest(plaintext, binaryHttpLimits);
        OhttpResponseSealer sealer = new(context, enc, aead);
        if (decoding.IsWellFormed)
        {
            return new OhttpOpenedRequest(OhttpOpenOutcome.Opened, plaintext, decoding.Message, sealer);
        }

        // The encapsulation is removed, so RFC 9458 section 5.2 has the error sent in an Encapsulated Response: the sealer goes with the failure.
        OhttpOpenOutcome outcome = decoding.Malformation == BinaryHttpMalformation.TooLarge ? OhttpOpenOutcome.TooLarge : OhttpOpenOutcome.MalformedBinaryHttp;
        return new OhttpOpenedRequest(outcome, [], null, sealer);
    }

    private static OhttpOpenedRequest Failed(OhttpOpenOutcome outcome) => new(outcome, [], null, null);

    /// <summary>Checks the size, the key identifier and the suite; <see cref="OhttpOpenOutcome.Opened" /> means all are acceptable.</summary>
    private OhttpOpenOutcome CheckHeader(ReadOnlySpan<byte> message, int maxEncapsulatedBytes)
    {
        if (message.Length > maxEncapsulatedBytes)
        {
            return OhttpOpenOutcome.TooLarge;
        }

        if (message.Length < HeaderSize + HpkeBaseMode.KeySize)
        {
            return OhttpOpenOutcome.TruncatedMessage;
        }

        if (message[0] != KeyId)
        {
            return OhttpOpenOutcome.UnknownKeyId;
        }

        OhttpSymmetricSuite requested = new(
            BinaryPrimitives.ReadUInt16BigEndian(message[3..]), BinaryPrimitives.ReadUInt16BigEndian(message[5..]));
        bool listed = BinaryPrimitives.ReadUInt16BigEndian(message[1..]) == Configuration.KemId && Configuration.Suites.Contains(requested);
        return listed ? OhttpOpenOutcome.Opened : OhttpOpenOutcome.UnsupportedSuite;
    }
}
