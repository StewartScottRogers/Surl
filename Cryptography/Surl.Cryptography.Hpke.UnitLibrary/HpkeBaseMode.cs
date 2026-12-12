using System.Security.Cryptography;
using System.Text;
using X25519Function = Surl.Cryptography.Curve25519.X25519;

namespace Surl.Cryptography.Hpke;

/// <summary>
/// RFC 9180 base mode (mode 0) with DHKEM(X25519, HKDF-SHA256) and HKDF-SHA256: the receiver's
/// <see cref="SetupBaseR" /> and the sender's <see cref="SetupBaseS" />.
/// </summary>
public static class HpkeBaseMode
{
    /// <summary>The size in bytes of an encapsulated key (<c>enc</c>), a public key and a private key.</summary>
    public const int KeySize = X25519Function.KeySize;

    private const int HashSize = 32;

    private const ushort KemId = 0x0020;

    private const ushort KdfId = 0x0001;

    private static readonly byte[] Version = Encoding.ASCII.GetBytes("HPKE-v1");

    /// <summary>Derives the X25519 public key of <paramref name="privateKey" /> (RFC 7748 section 6.1), the key a receiver publishes.</summary>
    /// <param name="privateKey">An X25519 private key, 32 bytes.</param>
    /// <returns>The public key, 32 bytes.</returns>
    /// <exception cref="ArgumentException">The key is not 32 bytes.</exception>
    public static byte[] ComputePublicKey(ReadOnlySpan<byte> privateKey)
    {
        byte[] publicKey = new byte[KeySize];
        X25519Function.ComputePublicKey(privateKey, publicKey);
        return publicKey;
    }

    /// <summary>The receiver's SetupBaseR (RFC 9180 section 5.1.1): decapsulates <paramref name="enc" /> and runs the key schedule.</summary>
    /// <param name="enc">The sender's encapsulated key, 32 bytes.</param>
    /// <param name="receiverPrivateKey">The receiver's X25519 private key, 32 bytes.</param>
    /// <param name="info">The application-supplied information, of any length.</param>
    /// <param name="aead">The AEAD to seal and open with.</param>
    /// <returns>The receiver's context.</returns>
    /// <exception cref="ArgumentException">A key is not 32 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="aead" /> is not implemented.</exception>
    /// <exception cref="CryptographicException"><paramref name="enc" /> is a low-order point, so the shared secret is all zero.</exception>
    public static HpkeContext SetupBaseR(
        ReadOnlySpan<byte> enc, ReadOnlySpan<byte> receiverPrivateKey, ReadOnlySpan<byte> info, HpkeAead aead)
    {
        _ = HpkeAeadCipher.KeySize(aead);
        byte[] receiverPublicKey = new byte[KeySize];
        X25519Function.ComputePublicKey(receiverPrivateKey, receiverPublicKey);
        byte[] diffieHellman = new byte[KeySize];
        X25519Function.ScalarMultiply(receiverPrivateKey, enc, diffieHellman);
        return ScheduleKeys(diffieHellman, [.. enc, .. receiverPublicKey], info, aead);
    }

    /// <summary>
    /// The sender's SetupBaseS (RFC 9180 section 5.1.1) with a caller-supplied ephemeral key, so a test is deterministic and
    /// a caller draws the key from its own random source.
    /// </summary>
    /// <param name="receiverPublicKey">The receiver's X25519 public key, 32 bytes.</param>
    /// <param name="info">The application-supplied information, of any length.</param>
    /// <param name="aead">The AEAD to seal and open with.</param>
    /// <param name="ephemeralPrivateKey">A fresh random X25519 private key, 32 bytes, used once.</param>
    /// <param name="enc">Receives the encapsulated key to send to the receiver, 32 bytes.</param>
    /// <returns>The sender's context.</returns>
    /// <exception cref="ArgumentException">A key is not 32 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="aead" /> is not implemented.</exception>
    /// <exception cref="CryptographicException"><paramref name="receiverPublicKey" /> is a low-order point.</exception>
    public static HpkeContext SetupBaseS(
        ReadOnlySpan<byte> receiverPublicKey,
        ReadOnlySpan<byte> info,
        HpkeAead aead,
        ReadOnlySpan<byte> ephemeralPrivateKey,
        out byte[] enc)
    {
        _ = HpkeAeadCipher.KeySize(aead);
        enc = new byte[KeySize];
        X25519Function.ComputePublicKey(ephemeralPrivateKey, enc);
        byte[] diffieHellman = new byte[KeySize];
        X25519Function.ScalarMultiply(ephemeralPrivateKey, receiverPublicKey, diffieHellman);
        return ScheduleKeys(diffieHellman, [.. enc, .. receiverPublicKey], info, aead);
    }

    /// <summary>LabeledExpand (RFC 9180 section 4) under <paramref name="suiteId" />.</summary>
    internal static byte[] LabeledExpand(byte[] suiteId, byte[] pseudorandomKey, string label, ReadOnlySpan<byte> info, int length)
    {
        byte[] labeledInfo = [(byte)(length >> 8), (byte)length, .. Version, .. suiteId, .. Encoding.ASCII.GetBytes(label), .. info];
        return HKDF.Expand(HashAlgorithmName.SHA256, pseudorandomKey, length, labeledInfo);
    }

    internal static byte[] HpkeSuiteId(HpkeAead aead) =>
        [.. "HPKE"u8, (byte)(KemId >> 8), (byte)KemId, (byte)(KdfId >> 8), (byte)KdfId, (byte)((ushort)aead >> 8), (byte)aead];

    private static byte[] LabeledExtract(byte[] suiteId, ReadOnlySpan<byte> salt, string label, ReadOnlySpan<byte> inputKeyMaterial)
    {
        byte[] labeledInput = [.. Version, .. suiteId, .. Encoding.ASCII.GetBytes(label), .. inputKeyMaterial];
        byte[] pseudorandomKey = new byte[HashSize];
        _ = HKDF.Extract(HashAlgorithmName.SHA256, labeledInput, salt, pseudorandomKey);
        return pseudorandomKey;
    }

    private static HpkeContext ScheduleKeys(byte[] diffieHellman, byte[] kemContext, ReadOnlySpan<byte> info, HpkeAead aead)
    {
        if (CryptographicOperations.FixedTimeEquals(diffieHellman, new byte[KeySize]))
        {
            throw new CryptographicException("The X25519 shared secret is all zero: the peer's key is a low-order point.");
        }

        byte[] kemSuiteId = [.. "KEM"u8, (byte)(KemId >> 8), (byte)KemId];
        byte[] kemPseudorandomKey = LabeledExtract(kemSuiteId, [], "eae_prk", diffieHellman);
        byte[] sharedSecret = LabeledExpand(kemSuiteId, kemPseudorandomKey, "shared_secret", kemContext, HashSize);

        byte[] suiteId = HpkeSuiteId(aead);
        byte[] pskIdHash = LabeledExtract(suiteId, [], "psk_id_hash", []);
        byte[] infoHash = LabeledExtract(suiteId, [], "info_hash", info);
        byte[] keyScheduleContext = [0, .. pskIdHash, .. infoHash];
        byte[] secret = LabeledExtract(suiteId, sharedSecret, "secret", []);
        byte[] key = LabeledExpand(suiteId, secret, "key", keyScheduleContext, HpkeAeadCipher.KeySize(aead));
        byte[] baseNonce = LabeledExpand(suiteId, secret, "base_nonce", keyScheduleContext, HpkeAeadCipher.NonceSize);
        byte[] exporterSecret = LabeledExpand(suiteId, secret, "exp", keyScheduleContext, HashSize);
        return new HpkeContext(aead, key, baseNonce, exporterSecret);
    }
}
