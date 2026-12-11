using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Surl.Jose;

/// <summary>
/// base64url (RFC 4648 section 5) without padding, as RFC 7515 section 2 defines
/// <c>BASE64URL</c>.
/// </summary>
public static class Base64Url
{
    /// <summary>Encodes <paramref name="bytes" /> as unpadded base64url text.</summary>
    /// <param name="bytes">The bytes to encode.</param>
    /// <returns>The base64url text: letters, digits, <c>-</c> and <c>_</c>, never <c>=</c>.</returns>
    public static string Encode(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Decodes unpadded base64url text; refuses anything else instead of throwing.</summary>
    /// <param name="text">The text: letters, digits, <c>-</c> and <c>_</c> only, no padding or white space.</param>
    /// <param name="bytes">The decoded bytes, when the text was valid.</param>
    /// <returns><see langword="true" /> when <paramref name="text" /> was valid base64url.</returns>
    public static bool TryDecode([NotNullWhen(true)] string? text, [NotNullWhen(true)] out byte[]? bytes)
    {
        bytes = text is not null && IsBase64UrlAlphabet(text) && text.Length % 4 != 1 ? Decode(text) : null;

        return bytes is not null;
    }

    private static bool IsBase64UrlAlphabet(string text)
    {
        return text.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
    }

    private static byte[] Decode(string text)
    {
        var standard = text.Replace('-', '+').Replace('_', '/');
        var padded = standard.PadRight(standard.Length + ((4 - (standard.Length % 4)) % 4), '=');

        return Convert.FromBase64String(padded);
    }
}
