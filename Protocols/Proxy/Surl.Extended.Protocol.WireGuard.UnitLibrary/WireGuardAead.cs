using System.Buffers.Binary;
using System.Security.Cryptography;
using ChaCha20Cipher = Surl.Cryptography.ChaCha20.ChaCha20;
using Poly1305Authenticator = Surl.Cryptography.Poly1305.Poly1305;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The two AEADs of whitepaper section 5.4: ChaCha20-Poly1305 as RFC 8439 section 2.8 composes it, with the transport data's nonce
/// (32 zero bits then the 64-bit counter, little-endian), and XChaCha20-Poly1305 of the cookie reply
/// (<c>draft-irtf-cfrg-xchacha</c>: HChaCha20 over the first 16 nonce bytes gives the key, and the nonce is 4 zero bytes then the last 8).
/// The sealed form is the ciphertext followed by the 16-byte tag.
/// </summary>
internal static class WireGuardAead
{
    public const int TagLength = Poly1305Authenticator.TagSize;

    /// <summary>The length of the nonce XChaCha20 takes.</summary>
    public const int ExtendedNonceLength = 24;

    private const int NonceLength = ChaCha20Cipher.NonceSize;

    /// <summary>Seals <paramref name="plaintext"/> under <paramref name="key"/> with the counter nonce of a transport data message.</summary>
    public static byte[] Seal(ReadOnlySpan<byte> key, ulong counter, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> additionalData) =>
        Seal(key, CounterNonce(counter), plaintext, additionalData);

    /// <summary>The plaintext, or <see langword="null"/> when the message is too short or its tag does not match.</summary>
    public static byte[]? Open(ReadOnlySpan<byte> key, ulong counter, ReadOnlySpan<byte> sealedMessage, ReadOnlySpan<byte> additionalData) =>
        Open(key, CounterNonce(counter), sealedMessage, additionalData);

    /// <summary>Seals <paramref name="plaintext"/> with XChaCha20-Poly1305 under a 24-byte <paramref name="nonce"/>.</summary>
    public static byte[] SealExtended(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> additionalData)
    {
        Span<byte> subkey = stackalloc byte[ChaCha20Cipher.KeySize];
        ChaCha20Cipher.ComputeHChaCha20(key, nonce[..ChaCha20Cipher.HChaCha20NonceSize], subkey);
        Span<byte> innerNonce = stackalloc byte[NonceLength];
        innerNonce.Clear();
        nonce[ChaCha20Cipher.HChaCha20NonceSize..].CopyTo(innerNonce[(NonceLength - ExtendedNonceLength + ChaCha20Cipher.HChaCha20NonceSize)..]);
        try
        {
            return Seal(subkey, innerNonce, plaintext, additionalData);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(subkey);
        }
    }

    private static byte[] CounterNonce(ulong counter)
    {
        byte[] nonce = new byte[NonceLength];
        BinaryPrimitives.WriteUInt64LittleEndian(nonce.AsSpan(4), counter);

        return nonce;
    }

    /// <summary>Seals under an explicit 12-byte nonce (RFC 8439 section 2.8).</summary>
    internal static byte[] Seal(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> additionalData)
    {
        byte[] sealedMessage = new byte[plaintext.Length + TagLength];
        Span<byte> ciphertext = sealedMessage.AsSpan(0, plaintext.Length);
        ChaCha20Cipher.ApplyKeyStream(key, nonce, 1, plaintext, ciphertext);
        ComputeTag(key, nonce, additionalData, ciphertext, sealedMessage.AsSpan(plaintext.Length));

        return sealedMessage;
    }

    /// <summary>Opens under an explicit 12-byte nonce (RFC 8439 section 2.8).</summary>
    internal static byte[]? Open(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> sealedMessage, ReadOnlySpan<byte> additionalData)
    {
        if (sealedMessage.Length < TagLength)
        {
            return null;
        }

        ReadOnlySpan<byte> ciphertext = sealedMessage[..^TagLength];
        Span<byte> expectedTag = stackalloc byte[TagLength];
        ComputeTag(key, nonce, additionalData, ciphertext, expectedTag);
        if (!CryptographicOperations.FixedTimeEquals(expectedTag, sealedMessage[^TagLength..]))
        {
            return null;
        }

        byte[] plaintext = new byte[ciphertext.Length];
        ChaCha20Cipher.ApplyKeyStream(key, nonce, 1, ciphertext, plaintext);

        return plaintext;
    }

    /// <summary>
    /// The tag over the associated data, padding to 16, the ciphertext, padding to 16, then both lengths as 64-bit little-endian,
    /// under the one-time key that is the first 32 bytes of block 0 (RFC 8439 sections 2.6 and 2.8).
    /// </summary>
    private static void ComputeTag(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> additionalData, ReadOnlySpan<byte> ciphertext, Span<byte> tag)
    {
        Span<byte> block = stackalloc byte[ChaCha20Cipher.BlockSize];
        ChaCha20Cipher.ComputeBlock(key, nonce, 0, block);
        int additionalPadded = PaddedLength(additionalData.Length);
        int cipherPadded = PaddedLength(ciphertext.Length);
        byte[] macData = new byte[additionalPadded + cipherPadded + 16];
        additionalData.CopyTo(macData);
        ciphertext.CopyTo(macData.AsSpan(additionalPadded));
        BinaryPrimitives.WriteUInt64LittleEndian(macData.AsSpan(additionalPadded + cipherPadded), (ulong)additionalData.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(macData.AsSpan(additionalPadded + cipherPadded + 8), (ulong)ciphertext.Length);
        Poly1305Authenticator.ComputeTag(block[..Poly1305Authenticator.KeySize], macData, tag);
        CryptographicOperations.ZeroMemory(block);
    }

    private static int PaddedLength(int length) => (length + 15) & ~15;
}
