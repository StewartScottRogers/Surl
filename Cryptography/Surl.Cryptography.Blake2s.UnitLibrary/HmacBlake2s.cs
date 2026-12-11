namespace Surl.Cryptography.Blake2s;

/// <summary>HMAC (RFC 2104) over BLAKE2s-256, whose block size is 64 bytes: WireGuard's <c>HMAC</c>.</summary>
public static class HmacBlake2s
{
    /// <summary>The length of the result, in bytes.</summary>
    public const int Length = Blake2s.Hash256Length;

    private const int BlockLength = 64;

    /// <summary>HMAC-BLAKE2s-256 of <paramref name="data"/> under a key of any length.</summary>
    public static byte[] Compute(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        byte[] block = new byte[BlockLength];
        if (key.Length > BlockLength)
        {
            Blake2s.Hash256(key).CopyTo(block, 0);
        }
        else
        {
            key.CopyTo(block);
        }

        Blake2sHasher inner = new(Length, []);
        inner.Update(Xor(block, 0x36));
        inner.Update(data);

        Blake2sHasher outer = new(Length, []);
        outer.Update(Xor(block, 0x5C));
        outer.Update(inner.Finish());
        return outer.Finish();
    }

    private static byte[] Xor(byte[] block, byte pad)
    {
        byte[] padded = new byte[block.Length];
        for (int index = 0; index < block.Length; index++)
        {
            padded[index] = (byte)(block[index] ^ pad);
        }

        return padded;
    }
}
