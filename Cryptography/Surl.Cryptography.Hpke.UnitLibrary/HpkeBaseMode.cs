using System.Security.Cryptography;
using X25519Function = Surl.Cryptography.Curve25519.X25519;

namespace Surl.Cryptography.Hpke;

/// <summary>
/// RFC 9180 base mode (mode 0): the receiver's SetupBaseR and the sender's SetupBaseS, for any
/// <see cref="HpkeSuite" />. The overloads that take no KEM or KDF use DHKEM(X25519, HKDF-SHA256) and HKDF-SHA256.
/// </summary>
public static class HpkeBaseMode
{
    /// <summary>The size in bytes of an X25519 encapsulated key (<c>enc</c>), public key and private key.</summary>
    public const int KeySize = X25519Function.KeySize;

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

    /// <summary>SetupBaseR with DHKEM(X25519, HKDF-SHA256) and HKDF-SHA256.</summary>
    /// <param name="enc">The sender's encapsulated key, 32 bytes.</param>
    /// <param name="receiverPrivateKey">The receiver's X25519 private key, 32 bytes.</param>
    /// <param name="info">The application-supplied information, of any length.</param>
    /// <param name="aead">The AEAD to seal and open with.</param>
    /// <returns>The receiver's context.</returns>
    /// <exception cref="ArgumentException">A key is not 32 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="aead" /> is not implemented.</exception>
    /// <exception cref="CryptographicException"><paramref name="enc" /> is a low-order point, so the shared secret is all zero.</exception>
    public static HpkeContext SetupBaseR(
        ReadOnlySpan<byte> enc, ReadOnlySpan<byte> receiverPrivateKey, ReadOnlySpan<byte> info, HpkeAead aead) =>
        SetupBaseR(
            new HpkeKeyPair(HpkeKem.DhKemX25519HkdfSha256, receiverPrivateKey), HpkeKdf.HkdfSha256, aead, enc, info);

    /// <summary>The receiver's SetupBaseR (RFC 9180 section 5.1.1): decapsulates <paramref name="enc" /> and runs the key schedule.</summary>
    /// <param name="receiverKey">The receiver's key pair; its KEM is the ciphersuite's.</param>
    /// <param name="kdf">The KDF of the key schedule.</param>
    /// <param name="aead">The AEAD to seal and open with.</param>
    /// <param name="enc">The sender's encapsulated key.</param>
    /// <param name="info">The application-supplied information, of any length.</param>
    /// <returns>The receiver's context.</returns>
    /// <exception cref="ArgumentException">An X25519 or X448 <paramref name="enc" /> is not of the KEM's size.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The KDF or the AEAD is not implemented.</exception>
    /// <exception cref="CryptographicException"><paramref name="enc" /> is not a point the KEM accepts.</exception>
    public static HpkeContext SetupBaseR(
        HpkeKeyPair receiverKey, HpkeKdf kdf, HpkeAead aead, ReadOnlySpan<byte> enc, ReadOnlySpan<byte> info)
    {
        ArgumentNullException.ThrowIfNull(receiverKey);
        HpkeSuite suite = new(receiverKey.Kem, kdf, aead);
        _ = HpkeAeadCipher.KeySize(aead);
        byte[] sharedSecret = receiverKey.DeriveSharedSecret(enc, [.. enc, .. receiverKey.PublicKey.Span]);
        return ScheduleKeys(suite, sharedSecret, info);
    }

    /// <summary>SetupBaseS with DHKEM(X25519, HKDF-SHA256) and HKDF-SHA256.</summary>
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
        out byte[] enc) =>
        SetupBaseS(
            new HpkeSuite(HpkeKem.DhKemX25519HkdfSha256, HpkeKdf.HkdfSha256, aead),
            receiverPublicKey,
            info,
            ephemeralPrivateKey,
            out enc);

    /// <summary>
    /// The sender's SetupBaseS (RFC 9180 section 5.1.1) with a caller-supplied ephemeral key, so a test is deterministic and
    /// a caller draws the key from its own random source.
    /// </summary>
    /// <param name="suite">The ciphersuite.</param>
    /// <param name="receiverPublicKey">The receiver's public key.</param>
    /// <param name="info">The application-supplied information, of any length.</param>
    /// <param name="ephemeralPrivateKey">A fresh random private key of the suite's KEM, used once.</param>
    /// <param name="enc">Receives the encapsulated key to send to the receiver.</param>
    /// <returns>The sender's context.</returns>
    /// <exception cref="ArgumentException">A key is not of the KEM's size or, for a NIST curve, not a scalar of it.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The KEM, the KDF or the AEAD is not implemented.</exception>
    /// <exception cref="CryptographicException"><paramref name="receiverPublicKey" /> is not a point the KEM accepts.</exception>
    public static HpkeContext SetupBaseS(
        HpkeSuite suite,
        ReadOnlySpan<byte> receiverPublicKey,
        ReadOnlySpan<byte> info,
        ReadOnlySpan<byte> ephemeralPrivateKey,
        out byte[] enc)
    {
        ArgumentNullException.ThrowIfNull(suite);
        _ = HpkeAeadCipher.KeySize(suite.Aead);
        HpkeKeyPair ephemeralKey = new(suite.Kem, ephemeralPrivateKey);
        enc = ephemeralKey.PublicKey.ToArray();
        byte[] sharedSecret = ephemeralKey.DeriveSharedSecret(receiverPublicKey, [.. enc, .. receiverPublicKey]);
        return ScheduleKeys(suite, sharedSecret, info);
    }

    private static HpkeContext ScheduleKeys(HpkeSuite suite, byte[] sharedSecret, ReadOnlySpan<byte> info)
    {
        HpkeHkdf hkdf = HpkeHkdf.ForSuite(suite);
        byte[] pskIdHash = hkdf.LabeledExtract([], "psk_id_hash", []);
        byte[] infoHash = hkdf.LabeledExtract([], "info_hash", info);
        byte[] keyScheduleContext = [0, .. pskIdHash, .. infoHash];
        byte[] secret = hkdf.LabeledExtract(sharedSecret, "secret", []);
        byte[] key = hkdf.LabeledExpand(secret, "key", keyScheduleContext, HpkeAeadCipher.KeySize(suite.Aead));
        byte[] baseNonce = hkdf.LabeledExpand(secret, "base_nonce", keyScheduleContext, HpkeAeadCipher.NonceSize);
        byte[] exporterSecret = hkdf.LabeledExpand(secret, "exp", keyScheduleContext, hkdf.HashSize);
        return new HpkeContext(suite.Aead, hkdf, key, baseNonce, exporterSecret);
    }
}
