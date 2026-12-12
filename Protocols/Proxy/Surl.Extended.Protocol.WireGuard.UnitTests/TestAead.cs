using System.Buffers.Binary;
using System.Security.Cryptography;
using Surl.Cryptography.ChaCha20;
using Surl.Cryptography.Poly1305;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The client's side of the AEADs, written again from RFC 8439 section 2.8 and draft-irtf-cfrg-xchacha so the tests do not check the
/// peer's own code with itself: the transport data's nonce is 32 zero bits then the counter; the cookie reply is XChaCha20.
/// </summary>
internal static class TestAead
{
    public static byte[] SealCounter(byte[] key, ulong counter, byte[] plaintext)
    {
        byte[] nonce = new byte[12];
        BinaryPrimitives.WriteUInt64LittleEndian(nonce.AsSpan(4), counter);

        return Seal(key, nonce, plaintext, []);
    }

    public static byte[]? OpenCounter(byte[] key, ulong counter, byte[] sealedMessage)
    {
        byte[] nonce = new byte[12];
        BinaryPrimitives.WriteUInt64LittleEndian(nonce.AsSpan(4), counter);

        return Open(key, nonce, sealedMessage, []);
    }

    public static byte[]? OpenExtended(byte[] key, byte[] nonce24, byte[] sealedMessage, byte[] additionalData)
    {
        byte[] subkey = new byte[32];
        ChaCha20.ComputeHChaCha20(key, nonce24.AsSpan(0, 16), subkey);
        byte[] nonce = new byte[12];
        nonce24.AsSpan(16, 8).CopyTo(nonce.AsSpan(4));

        return Open(subkey, nonce, sealedMessage, additionalData);
    }

    private static byte[] Seal(byte[] key, byte[] nonce, byte[] plaintext, byte[] additionalData)
    {
        byte[] ciphertext = new byte[plaintext.Length];
        ChaCha20.ApplyKeyStream(key, nonce, 1, plaintext, ciphertext);

        return [.. ciphertext, .. Tag(key, nonce, additionalData, ciphertext)];
    }

    private static byte[]? Open(byte[] key, byte[] nonce, byte[] sealedMessage, byte[] additionalData)
    {
        byte[] ciphertext = sealedMessage[..^16];
        if (!CryptographicOperations.FixedTimeEquals(Tag(key, nonce, additionalData, ciphertext), sealedMessage[^16..]))
        {
            return null;
        }

        byte[] plaintext = new byte[ciphertext.Length];
        ChaCha20.ApplyKeyStream(key, nonce, 1, ciphertext, plaintext);

        return plaintext;
    }

    private static byte[] Tag(byte[] key, byte[] nonce, byte[] additionalData, byte[] ciphertext)
    {
        byte[] block = new byte[64];
        ChaCha20.ComputeBlock(key, nonce, 0, block);
        byte[] lengths = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(lengths, (ulong)additionalData.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(lengths.AsSpan(8), (ulong)ciphertext.Length);
        byte[] macData = [.. additionalData, .. new byte[(16 - additionalData.Length % 16) % 16], .. ciphertext, .. new byte[(16 - ciphertext.Length % 16) % 16], .. lengths];

        return Poly1305.ComputeTag(block.AsSpan(0, 32), macData);
    }
}
