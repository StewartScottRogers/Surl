using System.Numerics;

namespace Surl.Cryptography.Voprf.UnitTests;

/// <summary>Hexadecimal helpers the tests share.</summary>
internal static class TestBytes
{
    internal static byte[] FromHex(string hex) => Convert.FromHexString(hex);

    internal static string ToHex(byte[] bytes) => Convert.ToHexStringLower(bytes);

    internal static BigInteger IntegerFromHex(string hex) => IntegerEncoding.ReadBigEndian(FromHex(hex));

    internal static IReadOnlyList<byte[]> ListFromHex(string[] hex) => [.. hex.Select(FromHex)];

    internal static byte[] Ascii(string text) => System.Text.Encoding.ASCII.GetBytes(text);
}
