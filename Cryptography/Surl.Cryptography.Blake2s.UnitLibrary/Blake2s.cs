namespace Surl.Cryptography.Blake2s;

/// <summary>One-shot BLAKE2s (RFC 7693), with the names WireGuard's whitepaper gives it.</summary>
public static class Blake2s
{
    /// <summary>The length of WireGuard's <c>MAC</c>, in bytes.</summary>
    public const int MacLength = 16;

    /// <summary>The length of <see cref="Hash256"/>, in bytes.</summary>
    public const int Hash256Length = 32;

    /// <summary>BLAKE2s of <paramref name="data"/>, <paramref name="hashLength"/> bytes long, keyed when <paramref name="key"/> is not empty.</summary>
    public static byte[] Hash(int hashLength, ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        Blake2sHasher hasher = new(hashLength, key);
        hasher.Update(data);
        return hasher.Finish();
    }

    /// <summary>BLAKE2s-256 of <paramref name="data"/>: WireGuard's <c>HASH</c>.</summary>
    public static byte[] Hash256(ReadOnlySpan<byte> data) => Hash(Hash256Length, [], data);

    /// <summary>Keyed BLAKE2s-128 of <paramref name="data"/>: WireGuard's <c>MAC</c>.</summary>
    public static byte[] Mac128(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data) => Hash(MacLength, key, data);
}
