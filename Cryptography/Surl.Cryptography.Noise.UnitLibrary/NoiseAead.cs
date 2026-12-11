using System.Buffers.Binary;
using System.Security.Cryptography;
using ChaCha20Cipher = Surl.Cryptography.ChaCha20.ChaCha20;
using Poly1305Authenticator = Surl.Cryptography.Poly1305.Poly1305;

namespace Surl.Cryptography.Noise;

/// <summary>
/// ChaCha20-Poly1305 as RFC 8439 section 2.8 composes it, with Noise's nonce: 32 zero bits then the 64-bit counter,
/// little-endian (Noise revision 34, section 12.3). The ciphertext is followed by the 16-byte tag.
/// </summary>
internal static class NoiseAead
{
    internal const int TagLength = 16;

    private const int NonceLength = 12;

    internal static byte[] Seal(ReadOnlySpan<byte> key, ulong counter, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> additionalData)
    {
        byte[] nonce = BuildNonce(counter);
        byte[] sealedMessage = new byte[plaintext.Length + TagLength];
        Span<byte> ciphertext = sealedMessage.AsSpan(0, plaintext.Length);
        ChaCha20Cipher.ApplyKeyStream(key, nonce, 1, plaintext, ciphertext);
        ComputeTag(key, nonce, additionalData, ciphertext, sealedMessage.AsSpan(plaintext.Length));
        return sealedMessage;
    }

    /// <summary>The plaintext, or <see langword="null"/> when the message is too short or the tag does not match.</summary>
    internal static byte[]? Open(ReadOnlySpan<byte> key, ulong counter, ReadOnlySpan<byte> sealedMessage, ReadOnlySpan<byte> additionalData)
    {
        if (sealedMessage.Length < TagLength)
        {
            return null;
        }

        byte[] nonce = BuildNonce(counter);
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

    private static byte[] BuildNonce(ulong counter)
    {
        byte[] nonce = new byte[NonceLength];
        BinaryPrimitives.WriteUInt64LittleEndian(nonce.AsSpan(4), counter);
        return nonce;
    }

    /// <summary>
    /// Tag over aad, padding to 16, ciphertext, padding to 16, then both lengths as 64-bit little-endian, under the
    /// one-time key that is the first 32 bytes of block 0 (RFC 8439 sections 2.6 and 2.8).
    /// </summary>
    private static void ComputeTag(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> additionalData, ReadOnlySpan<byte> ciphertext, Span<byte> tag)
    {
        Span<byte> block = stackalloc byte[ChaCha20Cipher.BlockSize];
        ChaCha20Cipher.ComputeBlock(key, nonce, 0, block);
        int aadPadded = PaddedLength(additionalData.Length);
        int cipherPadded = PaddedLength(ciphertext.Length);
        byte[] macData = new byte[aadPadded + cipherPadded + 16];
        additionalData.CopyTo(macData);
        ciphertext.CopyTo(macData.AsSpan(aadPadded));
        BinaryPrimitives.WriteUInt64LittleEndian(macData.AsSpan(aadPadded + cipherPadded), (ulong)additionalData.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(macData.AsSpan(aadPadded + cipherPadded + 8), (ulong)ciphertext.Length);
        Poly1305Authenticator.ComputeTag(block[..Poly1305Authenticator.KeySize], macData, tag);
        CryptographicOperations.ZeroMemory(block);
    }

    private static int PaddedLength(int length) => (length + 15) & ~15;
}
