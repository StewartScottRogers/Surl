using System.Text.Json;

namespace Surl.PrivacyPass;

/// <summary>The issuer directory object of RFC 9578 section 4: <c>issuer-request-uri</c> and the <c>token-keys</c> list. Written with <c>Utf8JsonWriter</c> and read with <c>JsonDocument</c>, so no reflection.</summary>
/// <param name="IssuerRequestUri">The issuer request URL, absolute or relative to the directory.</param>
/// <param name="TokenKeys">The keys in order of preference.</param>
public sealed record IssuerDirectory(string IssuerRequestUri, IReadOnlyList<IssuerDirectoryKey> TokenKeys)
{
    /// <summary>The media type of the directory resource.</summary>
    public const string MediaType = "application/private-token-issuer-directory";

    /// <summary>The well-known path of the directory.</summary>
    public const string WellKnownPath = "/.well-known/private-token-issuer-directory";

    /// <summary>The longest directory read, in bytes.</summary>
    public const int MaximumLength = 65_536;

    /// <summary>The most keys read.</summary>
    public const int MaximumKeys = 16;

    private const int MaximumKeyBytes = 1024;

    /// <summary>Writes a directory of type 2 keys (<c>token-key</c> is base64url with padding).</summary>
    /// <param name="issuerRequestUri">The issuer request URL.</param>
    /// <param name="tokenKeys">The keys.</param>
    /// <returns>The JSON, UTF-8.</returns>
    public static byte[] Write(string issuerRequestUri, IEnumerable<TokenKey> tokenKeys) => Write(issuerRequestUri, tokenKeys, []);

    /// <summary>Writes a directory of type 2 keys then type 1 keys (<c>token-key</c> is base64url with padding).</summary>
    /// <param name="issuerRequestUri">The issuer request URL.</param>
    /// <param name="tokenKeys">The type 2 keys.</param>
    /// <param name="voprfTokenKeys">The type 1 keys.</param>
    /// <returns>The JSON, UTF-8.</returns>
    public static byte[] Write(string issuerRequestUri, IEnumerable<TokenKey> tokenKeys, IEnumerable<VoprfTokenKey> voprfTokenKeys)
    {
        ArgumentNullException.ThrowIfNull(issuerRequestUri);
        ArgumentNullException.ThrowIfNull(tokenKeys);
        ArgumentNullException.ThrowIfNull(voprfTokenKeys);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("issuer-request-uri", issuerRequestUri);
            writer.WriteStartArray("token-keys");
            foreach (var key in tokenKeys)
            {
                WriteKey(writer, BlindRsaTokenFormat.TokenType, key.EncodeBase64Url());
            }

            foreach (var key in voprfTokenKeys)
            {
                WriteKey(writer, VoprfTokenFormat.TokenType, key.EncodeBase64Url());
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>Reads a directory; unknown members are ignored.</summary>
    /// <param name="json">The UTF-8 JSON.</param>
    /// <param name="directory">The directory, or null.</param>
    /// <returns>True when it has a string <c>issuer-request-uri</c> and a bounded <c>token-keys</c> array of well-formed entries.</returns>
    public static bool TryRead(ReadOnlySpan<byte> json, out IssuerDirectory? directory)
    {
        directory = null;
        if (json.Length > MaximumLength)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
            directory = ReadRoot(document.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }

        return directory is not null;
    }

    private static void WriteKey(Utf8JsonWriter writer, int tokenType, string tokenKey)
    {
        writer.WriteStartObject();
        writer.WriteNumber("token-type", tokenType);
        writer.WriteString("token-key", tokenKey);
        writer.WriteEndObject();
    }

    private static IssuerDirectory? ReadRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("issuer-request-uri", out var uri) || uri.ValueKind != JsonValueKind.String
            || !root.TryGetProperty("token-keys", out var keys) || keys.ValueKind != JsonValueKind.Array
            || keys.GetArrayLength() > MaximumKeys)
        {
            return null;
        }

        var tokenKeys = new List<IssuerDirectoryKey>();
        foreach (var entry in keys.EnumerateArray())
        {
            var key = ReadKey(entry);
            if (key is null)
            {
                return null;
            }

            tokenKeys.Add(key);
        }

        return new IssuerDirectory(uri.GetString()!, tokenKeys);
    }

    private static IssuerDirectoryKey? ReadKey(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object
            || !TryGetInteger(entry, "token-type", out var tokenType)
            || tokenType is < 0 or > int.MaxValue
            || !entry.TryGetProperty("token-key", out var key) || key.ValueKind != JsonValueKind.String
            || !Base64UrlPadded.TryDecode(key.GetString(), MaximumKeyBytes, out var keyBytes))
        {
            return null;
        }

        return new IssuerDirectoryKey((int)tokenType, keyBytes, TryGetInteger(entry, "not-before", out var notBefore) ? notBefore : null);
    }

    private static bool TryGetInteger(JsonElement entry, string name, out long value)
    {
        value = 0;
        return entry.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out value);
    }
}
