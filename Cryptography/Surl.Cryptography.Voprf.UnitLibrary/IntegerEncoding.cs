using System.Numerics;

namespace Surl.Cryptography.Voprf;

/// <summary><c>OS2IP</c> and <c>I2OSP</c> of RFC 8017 as the RFCs use them: big-endian, unsigned.</summary>
internal static class IntegerEncoding
{
    internal static BigInteger ReadBigEndian(ReadOnlySpan<byte> bytes) => new(bytes, isUnsigned: true, isBigEndian: true);

    /// <summary>Writes the value left-padded with zeros to fill <paramref name="destination" />; the value must fit.</summary>
    internal static void WriteBigEndian(BigInteger value, Span<byte> destination)
    {
        var bytes = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        if (bytes.Length > destination.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "the integer does not fit the destination");
        }

        destination.Clear();
        bytes.CopyTo(destination[(destination.Length - bytes.Length)..]);
    }

    internal static byte[] ToFixedLength(BigInteger value, int length)
    {
        var bytes = new byte[length];
        WriteBigEndian(value, bytes);
        return bytes;
    }
}
