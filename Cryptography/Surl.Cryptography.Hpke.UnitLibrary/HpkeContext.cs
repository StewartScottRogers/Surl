using System.Buffers.Binary;

namespace Surl.Cryptography.Hpke;

/// <summary>
/// An HPKE encryption context (RFC 9180 section 5.2): the AEAD key, the base nonce, the exporter secret and the
/// sequence number. A context seals or opens in one direction at a time; the sequence number advances after each
/// successful <see cref="Seal" /> or <see cref="TryOpen" />.
/// </summary>
public sealed class HpkeContext
{
    /// <summary>
    /// The largest <c>L</c> <see cref="Export" /> accepts from an HKDF-SHA256 context: 255 times the hash size (RFC 9180
    /// section 5.3). A context of a longer hash accepts 255 times that hash size.
    /// </summary>
    public const int MaxExportLength = 255 * 32;

    /// <summary>The sequence number a context refuses to use: 2^96 - 1, the largest a 12-byte nonce holds (RFC 9180 section 5.2).</summary>
    internal static readonly UInt128 SequenceLimit = (UInt128.One << (8 * HpkeAeadCipher.NonceSize)) - 1;

    private readonly HpkeAead aead;

    private readonly HpkeHkdf hkdf;

    private readonly byte[] key;

    private readonly byte[] baseNonce;

    private readonly byte[] exporterSecret;

    internal HpkeContext(HpkeAead aead, HpkeHkdf hkdf, byte[] key, byte[] baseNonce, byte[] exporterSecret)
    {
        this.aead = aead;
        this.hkdf = hkdf;
        this.key = key;
        this.baseNonce = baseNonce;
        this.exporterSecret = exporterSecret;
    }

    /// <summary>The AEAD key (tests compare it with RFC 9180's <c>key</c>).</summary>
    internal byte[] Key => key;

    /// <summary>The base nonce (tests compare it with RFC 9180's <c>base_nonce</c>).</summary>
    internal byte[] BaseNonce => baseNonce;

    /// <summary>The exporter secret (tests compare it with RFC 9180's <c>exporter_secret</c>).</summary>
    internal byte[] ExporterSecret => exporterSecret;

    /// <summary>The sequence number of the next seal or open. Settable so a test can reach RFC 9180's listed sequence numbers.</summary>
    internal UInt128 Sequence { get; set; }

    /// <summary>Encrypts <paramref name="plaintext" /> with the next nonce.</summary>
    /// <param name="aad">The additional authenticated data.</param>
    /// <param name="plaintext">The plaintext.</param>
    /// <returns>The ciphertext followed by the 16-byte tag.</returns>
    /// <exception cref="InvalidOperationException">The sequence number reached 2^96 - 1.</exception>
    public byte[] Seal(ReadOnlySpan<byte> aad, ReadOnlySpan<byte> plaintext)
    {
        byte[] sealedBytes = HpkeAeadCipher.Seal(aead, key, ComputeNonce(), aad, plaintext);
        Sequence++;
        return sealedBytes;
    }

    /// <summary>Decrypts <paramref name="ciphertext" /> with the next nonce; a refusal leaves the sequence number where it was.</summary>
    /// <param name="aad">The additional authenticated data.</param>
    /// <param name="ciphertext">The ciphertext followed by the 16-byte tag.</param>
    /// <param name="plaintext">Receives the plaintext when the result is <see cref="HpkeOpenResult.Opened" />, else empty.</param>
    /// <returns>What was found.</returns>
    /// <exception cref="InvalidOperationException">The sequence number reached 2^96 - 1.</exception>
    public HpkeOpenResult TryOpen(ReadOnlySpan<byte> aad, ReadOnlySpan<byte> ciphertext, out byte[] plaintext)
    {
        HpkeOpenResult result = HpkeAeadCipher.Open(aead, key, ComputeNonce(), aad, ciphertext, out plaintext);
        if (result == HpkeOpenResult.Opened)
        {
            Sequence++;
        }

        return result;
    }

    /// <summary>The secret exporter interface (RFC 9180 section 5.3).</summary>
    /// <param name="exporterContext">The application-supplied context, of any length.</param>
    /// <param name="length">How many bytes to export, 1 to 255 times the KDF's hash size.</param>
    /// <returns>The exported secret.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length" /> is outside that range.</exception>
    public byte[] Export(ReadOnlySpan<byte> exporterContext, int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, 255 * hkdf.HashSize);
        return hkdf.LabeledExpand(exporterSecret, "sec", exporterContext, length);
    }

    /// <summary>The base nonce exclusive-ored with the sequence number, big endian (RFC 9180 section 5.2).</summary>
    private byte[] ComputeNonce()
    {
        if (Sequence >= SequenceLimit)
        {
            throw new InvalidOperationException("The HPKE sequence number would overflow its nonce; set up a new context.");
        }

        Span<byte> sequenceBytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt128BigEndian(sequenceBytes, Sequence);
        byte[] nonce = (byte[])baseNonce.Clone();
        for (int index = 0; index < nonce.Length; index++)
        {
            nonce[index] ^= sequenceBytes[16 - nonce.Length + index];
        }

        return nonce;
    }
}
