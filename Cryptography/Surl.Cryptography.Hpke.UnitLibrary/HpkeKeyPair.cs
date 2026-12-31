using System.Security.Cryptography;
using X25519Function = Surl.Cryptography.Curve25519.X25519;
using X448Function = Surl.Cryptography.Curve448.X448;

namespace Surl.Cryptography.Hpke;

/// <summary>
/// A private key of one of the DHKEMs (RFC 9180 section 4.1) and the public key it derives, in the serialized forms of
/// section 7.1: a NIST private key is its big-endian scalar and a NIST public key the uncompressed point; an X25519 or
/// X448 key is RFC 7748's bytes. The public key is derived once, when the pair is made.
/// </summary>
public sealed class HpkeKeyPair
{
    private readonly byte[] privateKey;

    private readonly byte[] publicKey;

    /// <summary>Takes a private key and derives its public key.</summary>
    /// <param name="kem">The KEM the key belongs to.</param>
    /// <param name="privateKey">The private key, <see cref="PrivateKeySize" /> bytes; it is copied.</param>
    /// <exception cref="ArgumentOutOfRangeException">The KEM is not one this library implements.</exception>
    /// <exception cref="ArgumentException">
    /// The key is not of the KEM's size or, for a NIST curve, not a number from 1 to the curve's order minus 1.
    /// </exception>
    public HpkeKeyPair(HpkeKem kem, ReadOnlySpan<byte> privateKey)
    {
        int size = PrivateKeySize(kem);
        if (privateKey.Length != size)
        {
            throw new ArgumentException($"A private key of {kem} is {size} bytes.", nameof(privateKey));
        }

        Kem = kem;
        this.privateKey = privateKey.ToArray();
        publicKey = DerivePublicKey(kem, this.privateKey);
    }

    /// <summary>The KEM the key belongs to.</summary>
    public HpkeKem Kem { get; }

    /// <summary>The public key, <see cref="PublicKeySize" /> bytes.</summary>
    public ReadOnlyMemory<byte> PublicKey => publicKey;

    /// <summary>Nsk (RFC 9180 section 7.1): the size in bytes of a private key of <paramref name="kem" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The KEM is not one this library implements.</exception>
    public static int PrivateKeySize(HpkeKem kem) => kem switch
    {
        HpkeKem.DhKemX25519HkdfSha256 => X25519Function.KeySize,
        HpkeKem.DhKemX448HkdfSha512 => X448Function.KeySize,
        _ => HpkeNistCurve.Of(kem).Length,
    };

    /// <summary>Npk and Nenc (RFC 9180 section 7.1): the size in bytes of a public key, and of an <c>enc</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The KEM is not one this library implements.</exception>
    public static int PublicKeySize(HpkeKem kem) => kem switch
    {
        HpkeKem.DhKemX25519HkdfSha256 => X25519Function.KeySize,
        HpkeKem.DhKemX448HkdfSha512 => X448Function.KeySize,
        _ => HpkeNistCurve.Of(kem).PointLength,
    };

    /// <summary>
    /// The KEM's ExtractAndExpand (RFC 9180 section 4.1) of this key's Diffie-Hellman with <paramref name="peerPublicKey" />.
    /// </summary>
    /// <param name="peerPublicKey">The other side's public key.</param>
    /// <param name="kemContext">enc followed by the receiver's public key.</param>
    /// <exception cref="ArgumentException">An X25519 or X448 peer key is not of the KEM's size.</exception>
    /// <exception cref="CryptographicException">The peer key is not a point of the curve, or is one of low order.</exception>
    internal byte[] DeriveSharedSecret(ReadOnlySpan<byte> peerPublicKey, ReadOnlySpan<byte> kemContext)
    {
        byte[] diffieHellman = ComputeDiffieHellman(peerPublicKey);

        // Nsecret is the size of the KEM's own hash for every DHKEM of RFC 9180.
        (HashAlgorithmName hash, int size) = Kem switch
        {
            HpkeKem.DhKemP384HkdfSha384 => (HashAlgorithmName.SHA384, 48),
            HpkeKem.DhKemP521HkdfSha512 or HpkeKem.DhKemX448HkdfSha512 => (HashAlgorithmName.SHA512, 64),
            _ => (HashAlgorithmName.SHA256, 32),
        };
        HpkeHkdf hkdf = new(hash, size, [.. "KEM"u8, (byte)((ushort)Kem >> 8), (byte)Kem]);
        byte[] pseudorandomKey = hkdf.LabeledExtract([], "eae_prk", diffieHellman);
        CryptographicOperations.ZeroMemory(diffieHellman);
        return hkdf.LabeledExpand(pseudorandomKey, "shared_secret", kemContext, size);
    }

    private static byte[] DerivePublicKey(HpkeKem kem, byte[] privateKey)
    {
        byte[] derived = new byte[PublicKeySize(kem)];
        switch (kem)
        {
            case HpkeKem.DhKemX25519HkdfSha256:
                X25519Function.ComputePublicKey(privateKey, derived);
                return derived;
            case HpkeKem.DhKemX448HkdfSha512:
                X448Function.ComputePublicKey(privateKey, derived);
                return derived;
            default:
                return HpkeNistCurve.Of(kem).ComputePublicKey(privateKey);
        }
    }

    private byte[] ComputeDiffieHellman(ReadOnlySpan<byte> peerPublicKey) => Kem switch
    {
        HpkeKem.DhKemX25519HkdfSha256 or HpkeKem.DhKemX448HkdfSha512 => ComputeMontgomery(peerPublicKey),
        _ => HpkeNistCurve.Of(Kem).ComputeSharedX(privateKey, publicKey, peerPublicKey),
    };

    private byte[] ComputeMontgomery(ReadOnlySpan<byte> peerPublicKey)
    {
        byte[] shared = new byte[privateKey.Length];
        if (Kem == HpkeKem.DhKemX25519HkdfSha256)
        {
            X25519Function.ScalarMultiply(privateKey, peerPublicKey, shared);
        }
        else
        {
            X448Function.ScalarMultiply(privateKey, peerPublicKey, shared);
        }

        return CryptographicOperations.FixedTimeEquals(shared, new byte[shared.Length])
            ? throw new CryptographicException("The shared secret is all zero: the peer's key is a low-order point.")
            : shared;
    }
}
