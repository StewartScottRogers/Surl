using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.BlindRsa;

/// <summary>EMSA-PSS (RFC 8017 section 9.1) with SHA-384 and MGF1 with SHA-384, as every RFC 9474 variant uses.</summary>
internal static class PssEncoding
{
    /// <summary>The length of a SHA-384 hash in bytes.</summary>
    public const int HashLength = 48;

    private const byte TrailerByte = 0xbc;

    /// <summary>EMSA-PSS-ENCODE (RFC 8017 section 9.1.1).</summary>
    /// <param name="message">The message to encode.</param>
    /// <param name="encodedBits">The maximal bit length of the encoded message (<c>emBits</c>): the modulus bit length minus one.</param>
    /// <param name="salt">The salt, of the variant's salt length.</param>
    /// <returns>The encoded message, <c>emLen</c> bytes.</returns>
    public static byte[] Encode(ReadOnlySpan<byte> message, int encodedBits, ReadOnlySpan<byte> salt)
    {
        var encodedLength = (encodedBits + 7) / 8;
        var hash = HashWithSalt(SHA384.HashData(message), salt);
        var encoded = new byte[encodedLength];
        var dataBlock = encoded.AsSpan(0, encodedLength - HashLength - 1);
        dataBlock[dataBlock.Length - salt.Length - 1] = 0x01;
        salt.CopyTo(dataBlock[(dataBlock.Length - salt.Length)..]);
        MaskDataBlock(dataBlock, hash, (encodedLength * 8) - encodedBits);
        hash.CopyTo(encoded.AsSpan(dataBlock.Length));
        encoded[^1] = TrailerByte;
        return encoded;
    }

    /// <summary>
    /// The decoding and check of EMSA-PSS-VERIFY (RFC 8017 section 9.1.2) on an encoded message given as the integer RSAVP1 produced.
    /// The step that requires the leftmost bits to be zero is the check that the integer is no longer than <paramref name="encodedBits" /> bits.
    /// </summary>
    /// <param name="message">The message that was signed.</param>
    /// <param name="encodedMessage">The integer the signature's public-key operation gave.</param>
    /// <param name="encodedBits">The modulus bit length minus one.</param>
    /// <param name="saltLength">The variant's salt length.</param>
    /// <returns>True when the encoded message is a valid encoding of <paramref name="message" />.</returns>
    public static bool Matches(ReadOnlySpan<byte> message, BigInteger encodedMessage, int encodedBits, int saltLength)
    {
        if (encodedMessage.GetBitLength() > encodedBits)
        {
            return false;
        }

        var encodedLength = (encodedBits + 7) / 8;
        var encoded = ModularArithmetic.ToBytes(encodedMessage, encodedLength);
        if (encoded[^1] != TrailerByte)
        {
            return false;
        }

        var dataBlock = encoded.AsSpan(0, encodedLength - HashLength - 1).ToArray();
        var hash = encoded.AsSpan(dataBlock.Length, HashLength);
        MaskDataBlock(dataBlock, hash, (encodedLength * 8) - encodedBits);
        var paddingLength = dataBlock.Length - saltLength - 1;
        if (dataBlock.AsSpan(0, paddingLength).IndexOfAnyExcept((byte)0) >= 0 || dataBlock[paddingLength] != 0x01)
        {
            return false;
        }

        var expected = HashWithSalt(SHA384.HashData(message), dataBlock.AsSpan(paddingLength + 1));
        return CryptographicOperations.FixedTimeEquals(expected, hash);
    }

    /// <summary>XORs the MGF1 mask of <paramref name="seed" /> into <paramref name="dataBlock" /> and clears its leftmost <paramref name="clearedBits" /> bits (RFC 8017 section 9.1.1 steps 9 to 11).</summary>
    /// <param name="dataBlock">The data block, masked or unmasked; changed in place.</param>
    /// <param name="seed">The hash <c>H</c> of the encoded message.</param>
    /// <param name="clearedBits">The number of leftmost bits to clear: <c>8 * emLen - emBits</c>.</param>
    internal static void MaskDataBlock(Span<byte> dataBlock, ReadOnlySpan<byte> seed, int clearedBits)
    {
        var mask = GenerateMask(seed, dataBlock.Length);
        for (var index = 0; index < dataBlock.Length; index++)
        {
            dataBlock[index] ^= mask[index];
        }

        dataBlock[0] &= (byte)(0xFF >> clearedBits);
    }

    /// <summary><c>H = Hash(0x00 * 8 || mHash || salt)</c>, the hash RFC 8017 section 9.1.1 step 6 calls <c>M'</c>.</summary>
    /// <param name="messageHash">The SHA-384 hash of the message.</param>
    /// <param name="salt">The salt.</param>
    /// <returns>The 48-byte hash.</returns>
    internal static byte[] HashWithSalt(ReadOnlySpan<byte> messageHash, ReadOnlySpan<byte> salt)
    {
        var padded = new byte[8 + messageHash.Length + salt.Length];
        messageHash.CopyTo(padded.AsSpan(8));
        salt.CopyTo(padded.AsSpan(8 + messageHash.Length));
        return SHA384.HashData(padded);
    }

    /// <summary>MGF1 (RFC 8017 appendix B.2.1) with SHA-384.</summary>
    /// <param name="seed">The mask seed.</param>
    /// <param name="length">The mask length in bytes.</param>
    /// <returns>The mask.</returns>
    internal static byte[] GenerateMask(ReadOnlySpan<byte> seed, int length)
    {
        var mask = new byte[((length + HashLength - 1) / HashLength) * HashLength];
        var input = new byte[seed.Length + sizeof(uint)];
        seed.CopyTo(input);
        for (var counter = 0; counter * HashLength < length; counter++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(input.AsSpan(seed.Length), (uint)counter);
            SHA384.HashData(input, mask.AsSpan(counter * HashLength));
        }

        return mask.AsSpan(0, length).ToArray();
    }
}
