using System.Buffers.Text;

namespace Surl.PrivacyPass;

/// <summary>
/// The base64url of RFC 4648 section 5 as RFC 9577 and RFC 9578 use it: written with padding, read with or without it, every
/// length bounded before anything is allocated.
/// </summary>
internal static class Base64UrlPadded
{
    private const char Padding = '=';

    /// <summary>Writes <paramref name="bytes" /> as base64url with <c>=</c> padding.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The padded text.</returns>
    public static string Encode(ReadOnlySpan<byte> bytes)
    {
        var text = Base64Url.EncodeToString(bytes);
        return text.PadRight((text.Length + 3) / 4 * 4, Padding);
    }

    /// <summary>Reads base64url text, padded or not, that decodes to at most <paramref name="maximumBytes" /> bytes.</summary>
    /// <param name="text">The text.</param>
    /// <param name="maximumBytes">The most bytes it may decode to.</param>
    /// <param name="bytes">The decoded bytes, or an empty array.</param>
    /// <returns>True when the text is base64url with correct padding, and no longer than the bound allows.</returns>
    public static bool TryDecode(ReadOnlySpan<char> text, int maximumBytes, out byte[] bytes)
    {
        bytes = [];
        var unpadded = text.TrimEnd(Padding);
        var paddingLength = text.Length - unpadded.Length;
        var paddingIsRight = paddingLength == 0 || (paddingLength <= 2 && text.Length % 4 == 0);
        if (!paddingIsRight || Base64Url.GetMaxDecodedLength(unpadded.Length) > maximumBytes + 2)
        {
            return false;
        }

        var buffer = new byte[Base64Url.GetMaxDecodedLength(unpadded.Length)];
        int written;
        try
        {
            written = Base64Url.DecodeFromChars(unpadded, buffer);
        }
        catch (FormatException)
        {
            return false;
        }

        if (written > maximumBytes)
        {
            return false;
        }

        bytes = buffer[..written];
        return true;
    }
}
