using System.Text;

namespace Surl.Protocol.Http;

/// <summary>
/// Reads tus 1.0.0's <c>Upload-Metadata</c> value (Core Protocol, Creation): comma-separated pairs of a key and an optional
/// base64 value, separated by one space; keys are non-empty and unique.
/// </summary>
internal static class TusUploadMetadata
{
    private const int MaxFileNameBytes = 255;

    /// <summary>Reads every pair; false when the value is malformed.</summary>
    public static bool TryRead(string? text, out Dictionary<string, byte[]> values)
    {
        values = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        foreach (var pair in text.Split(','))
        {
            var parts = pair.Trim().Split(' ');
            if (parts.Length > 2 || parts[0].Length == 0 || !TryDecode(parts.Length == 2 ? parts[1] : string.Empty, out var bytes) || !values.TryAdd(parts[0], bytes))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The <c>filename</c> value when it is a plain file name: no separator, no <c>..</c>, no control character, 255 bytes at most.</summary>
    public static string? PlainFileNameOf(Dictionary<string, byte[]> values)
    {
        if (!values.TryGetValue("filename", out var bytes) || bytes.Length is 0 or > MaxFileNameBytes)
        {
            return null;
        }

        var name = Encoding.UTF8.GetString(bytes);

        return name.Contains("..", StringComparison.Ordinal) || name.Any(character => character is '/' or '\\' || char.IsControl(character))
            ? null
            : name;
    }

    private static bool TryDecode(string base64, out byte[] bytes)
    {
        var buffer = new byte[base64.Length];
        var isValid = Convert.TryFromBase64String(base64, buffer, out var written);
        bytes = buffer[..written];

        return isValid;
    }
}
