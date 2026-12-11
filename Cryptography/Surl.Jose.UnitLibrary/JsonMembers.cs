using System.Text.Json;

namespace Surl.Jose;

/// <summary>Reads members of a parsed JSON object that must be strings; anything else reads as absent.</summary>
internal static class JsonMembers
{
    internal static string? String(JsonElement jsonObject, string name)
    {
        return jsonObject.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.String
            ? member.GetString()
            : null;
    }

    internal static byte[]? Base64UrlBytes(JsonElement jsonObject, string name)
    {
        return Base64Url.TryDecode(String(jsonObject, name), out var bytes) ? bytes : null;
    }
}
