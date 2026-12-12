namespace Surl.ObliviousHttp.UnitTests;

internal static class Hex
{
    /// <summary>The bytes of hexadecimal digits; spaces only separate them for the reader of the test.</summary>
    public static byte[] Bytes(string digits) => Convert.FromHexString(digits.Replace(" ", string.Empty));
}
