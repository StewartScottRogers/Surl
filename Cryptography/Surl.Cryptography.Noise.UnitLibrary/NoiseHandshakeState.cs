using System.Text;
using Surl.Cryptography.Blake2s;
using Surl.Cryptography.Curve25519;
using Blake2sHash = Surl.Cryptography.Blake2s.Blake2s;

namespace Surl.Cryptography.Noise;

/// <summary>
/// The chaining key <c>C</c> and hash <c>H</c> of WireGuard's handshake (whitepaper section 5.4.2), with the few operations
/// both sides apply to them in the same order.
/// </summary>
internal sealed class NoiseHandshakeState
{
    internal const string Construction = "Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s";

    internal const string Identifier = "WireGuard v1 zx2c4 Jason@zx2c4.com";

    internal const int KeyLength = 32;

    private byte[] chainingKey;
    private byte[] hash;

    private NoiseHandshakeState(byte[] chainingKey, byte[] hash)
    {
        this.chainingKey = chainingKey;
        this.hash = hash;
    }

    internal byte[] ChainingKey => chainingKey;

    internal byte[] Hash => hash;

    /// <summary>
    /// <c>Ci = HASH(Construction)</c>, <c>Hi = HASH(Ci || Identifier)</c>, <c>Hi = HASH(Hi || Spub_r)</c>: the state both
    /// sides start from, as the responder's static public key is known to the initiator.
    /// </summary>
    internal static NoiseHandshakeState Begin(ReadOnlySpan<byte> responderStaticPublicKey)
    {
        byte[] chaining = Blake2sHash.Hash256(Encoding.ASCII.GetBytes(Construction));
        byte[] hashed = Blake2sHash.Hash256(Concatenate(chaining, Encoding.ASCII.GetBytes(Identifier)));
        NoiseHandshakeState state = new(chaining, hashed);
        state.MixHash(responderStaticPublicKey);
        return state;
    }

    /// <summary><c>H = HASH(H || data)</c>.</summary>
    internal void MixHash(ReadOnlySpan<byte> data) => hash = Blake2sHash.Hash256(Concatenate(hash, data));

    /// <summary><c>C = KDF1(C, input)</c>.</summary>
    internal void MixChainingKey(ReadOnlySpan<byte> input) => chainingKey = WireGuardKdf.Kdf1(chainingKey, input);

    /// <summary><c>(C, k) = KDF2(C, input)</c>; returns <c>k</c>.</summary>
    internal byte[] MixKey(ReadOnlySpan<byte> input)
    {
        (chainingKey, byte[] key) = WireGuardKdf.Kdf2(chainingKey, input);
        return key;
    }

    /// <summary><c>(C, tau, k) = KDF3(C, Q)</c>, then <c>H = HASH(H || tau)</c>; returns <c>k</c>.</summary>
    internal byte[] MixPresharedKey(ReadOnlySpan<byte> presharedKey)
    {
        (byte[] chaining, byte[] tau, byte[] key) = WireGuardKdf.Kdf3(chainingKey, presharedKey);
        chainingKey = chaining;
        MixHash(tau);
        return key;
    }

    /// <summary><c>AEAD(k, 0, plaintext, H)</c>, then <c>H = HASH(H || ciphertext)</c>.</summary>
    internal byte[] EncryptAndHash(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plaintext)
    {
        byte[] ciphertext = NoiseAead.Seal(key, 0, plaintext, hash);
        MixHash(ciphertext);
        return ciphertext;
    }

    /// <summary>The plaintext, with <c>H = HASH(H || ciphertext)</c>; <see langword="null"/> and no change to <c>H</c> when it does not authenticate.</summary>
    internal byte[]? DecryptAndHash(ReadOnlySpan<byte> key, ReadOnlySpan<byte> ciphertext)
    {
        byte[]? plaintext = NoiseAead.Open(key, 0, ciphertext, hash);
        if (plaintext is not null)
        {
            MixHash(ciphertext);
        }

        return plaintext;
    }

    /// <summary><c>(T1, T2) = KDF2(C, empty)</c>: the initiator sends with the first and receives with the second.</summary>
    internal (byte[] First, byte[] Second) SplitTransportKeys() => WireGuardKdf.Kdf2(chainingKey, []);

    /// <summary>X25519 of <paramref name="privateKey"/> and <paramref name="publicKey"/>.</summary>
    internal static byte[] DiffieHellman(ReadOnlySpan<byte> privateKey, ReadOnlySpan<byte> publicKey)
    {
        byte[] shared = new byte[KeyLength];
        X25519.ScalarMultiply(privateKey, publicKey, shared);
        return shared;
    }

    /// <summary>True when the Diffie-Hellman result is all zeros, which a low-order public key produces; WireGuard refuses it.</summary>
    internal static bool IsDegenerate(byte[] sharedSecret) => sharedSecret.AsSpan().IndexOfAnyExcept((byte)0) < 0;

    internal static byte[] ComputePublicKey(ReadOnlySpan<byte> privateKey)
    {
        byte[] publicKey = new byte[KeyLength];
        X25519.ComputePublicKey(privateKey, publicKey);
        return publicKey;
    }

    internal static byte[] Concatenate(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        byte[] joined = new byte[first.Length + second.Length];
        first.CopyTo(joined);
        second.CopyTo(joined.AsSpan(first.Length));
        return joined;
    }

    internal static void RequireKeyLength(ReadOnlySpan<byte> key, string parameterName)
    {
        if (key.Length != KeyLength)
        {
            throw new ArgumentException($"A key is {KeyLength} bytes; this is {key.Length}.", parameterName);
        }
    }
}
