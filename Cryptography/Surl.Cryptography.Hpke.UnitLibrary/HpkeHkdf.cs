using System.Security.Cryptography;
using System.Text;

namespace Surl.Cryptography.Hpke;

/// <summary>LabeledExtract and LabeledExpand (RFC 9180 section 4) with one hash and one <c>suite_id</c>.</summary>
internal sealed class HpkeHkdf(HashAlgorithmName hash, int hashSize, byte[] suiteId)
{
    private static readonly byte[] Version = Encoding.ASCII.GetBytes("HPKE-v1");

    /// <summary>Nh: the size in bytes of the hash, and so of an extracted pseudorandom key.</summary>
    public int HashSize => hashSize;

    /// <summary>The HKDF of a key schedule, whose <c>suite_id</c> names the whole ciphersuite (section 5.1).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The KDF is not one this library implements.</exception>
    public static HpkeHkdf ForSuite(HpkeSuite suite)
    {
        (HashAlgorithmName hash, int size) = suite.Kdf switch
        {
            HpkeKdf.HkdfSha256 => (HashAlgorithmName.SHA256, 32),
            HpkeKdf.HkdfSha384 => (HashAlgorithmName.SHA384, 48),
            HpkeKdf.HkdfSha512 => (HashAlgorithmName.SHA512, 64),
            _ => throw new ArgumentOutOfRangeException(nameof(suite), suite.Kdf, "Not a KDF this library implements."),
        };
        byte[] id =
        [
            .. "HPKE"u8,
            (byte)((ushort)suite.Kem >> 8), (byte)suite.Kem,
            (byte)((ushort)suite.Kdf >> 8), (byte)suite.Kdf,
            (byte)((ushort)suite.Aead >> 8), (byte)suite.Aead,
        ];
        return new HpkeHkdf(hash, size, id);
    }

    public byte[] LabeledExtract(ReadOnlySpan<byte> salt, string label, ReadOnlySpan<byte> inputKeyMaterial)
    {
        byte[] labeledInput = [.. Version, .. suiteId, .. Encoding.ASCII.GetBytes(label), .. inputKeyMaterial];
        byte[] pseudorandomKey = new byte[hashSize];
        _ = HKDF.Extract(hash, labeledInput, salt, pseudorandomKey);
        return pseudorandomKey;
    }

    public byte[] LabeledExpand(byte[] pseudorandomKey, string label, ReadOnlySpan<byte> info, int length)
    {
        byte[] labeledInfo = [(byte)(length >> 8), (byte)length, .. Version, .. suiteId, .. Encoding.ASCII.GetBytes(label), .. info];
        return HKDF.Expand(hash, pseudorandomKey, length, labeledInfo);
    }
}
