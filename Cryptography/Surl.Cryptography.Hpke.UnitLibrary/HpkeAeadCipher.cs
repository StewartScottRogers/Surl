using System.Buffers.Binary;
using System.Security.Cryptography;
using ChaCha20Cipher = Surl.Cryptography.ChaCha20.ChaCha20;
using Poly1305Authenticator = Surl.Cryptography.Poly1305.Poly1305;

namespace Surl.Cryptography.Hpke;

/// <summary>Seals and opens with the AEAD an <see cref="HpkeAead" /> names; ciphertext is the encryption followed by the 16-byte tag.</summary>
internal static class HpkeAeadCipher
{
    internal const int TagSize = 16;

    internal const int NonceSize = 12;

    internal static int KeySize(HpkeAead aead) => aead switch
    {
        HpkeAead.Aes128Gcm => 16,
        HpkeAead.ChaCha20Poly1305 => 32,
        _ => throw new ArgumentOutOfRangeException(nameof(aead), aead, "Not an AEAD this library implements."),
    };

    internal static byte[] Seal(HpkeAead aead, byte[] key, byte[] nonce, ReadOnlySpan<byte> aad, ReadOnlySpan<byte> plaintext)
    {
        byte[] sealedBytes = new byte[plaintext.Length + TagSize];
        Span<byte> ciphertext = sealedBytes.AsSpan(0, plaintext.Length);
        Span<byte> tag = sealedBytes.AsSpan(plaintext.Length);
        if (aead == HpkeAead.Aes128Gcm)
        {
            using AesGcm aes = new(key, TagSize);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, aad);
        }
        else
        {
            ChaCha20Cipher.ApplyKeyStream(key, nonce, 1, plaintext, ciphertext);
            ComputeChaChaTag(key, nonce, aad, ciphertext, tag);
        }

        return sealedBytes;
    }

    internal static HpkeOpenResult Open(
        HpkeAead aead, byte[] key, byte[] nonce, ReadOnlySpan<byte> aad, ReadOnlySpan<byte> sealedBytes, out byte[] plaintext)
    {
        plaintext = [];
        if (sealedBytes.Length < TagSize)
        {
            return HpkeOpenResult.CiphertextTooShort;
        }

        ReadOnlySpan<byte> ciphertext = sealedBytes[..^TagSize];
        ReadOnlySpan<byte> tag = sealedBytes[^TagSize..];
        byte[] opened = new byte[ciphertext.Length];
        if (aead == HpkeAead.Aes128Gcm)
        {
            using AesGcm aes = new(key, TagSize);
            try
            {
                aes.Decrypt(nonce, ciphertext, tag, opened, aad);
            }
            catch (AuthenticationTagMismatchException)
            {
                return HpkeOpenResult.AuthenticationFailed;
            }
        }
        else
        {
            Span<byte> expectedTag = stackalloc byte[TagSize];
            ComputeChaChaTag(key, nonce, aad, ciphertext, expectedTag);
            if (!CryptographicOperations.FixedTimeEquals(expectedTag, tag))
            {
                return HpkeOpenResult.AuthenticationFailed;
            }

            ChaCha20Cipher.ApplyKeyStream(key, nonce, 1, ciphertext, opened);
        }

        plaintext = opened;
        return HpkeOpenResult.Opened;
    }

    /// <summary>RFC 8439 section 2.8: the Poly1305 key is the first 32 bytes of block 0.</summary>
    private static void ComputeChaChaTag(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> aad, ReadOnlySpan<byte> ciphertext, Span<byte> tag)
    {
        Span<byte> block = stackalloc byte[ChaCha20Cipher.BlockSize];
        ChaCha20Cipher.ComputeBlock(key, nonce, 0, block);
        int aadPadded = PaddedLength(aad.Length);
        int ciphertextPadded = PaddedLength(ciphertext.Length);
        byte[] macData = new byte[aadPadded + ciphertextPadded + 16];
        aad.CopyTo(macData);
        ciphertext.CopyTo(macData.AsSpan(aadPadded));
        BinaryPrimitives.WriteUInt64LittleEndian(macData.AsSpan(aadPadded + ciphertextPadded), (ulong)aad.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(macData.AsSpan(aadPadded + ciphertextPadded + 8), (ulong)ciphertext.Length);
        Poly1305Authenticator.ComputeTag(block[..Poly1305Authenticator.KeySize], macData, tag);
        CryptographicOperations.ZeroMemory(block);
    }

    private static int PaddedLength(int length) => (length + 15) / 16 * 16;
}
