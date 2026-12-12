using System.Text.Json;

namespace Surl.Dpop;

/// <summary>The claims of a verified proof's payload that the checks use (RFC 9449 section 4.2).</summary>
internal sealed record DpopClaims(string Jti, string Method, string Uri, long IssuedAt, string? AccessTokenHash, string? Nonce)
{
    private const int MaximumJtiCharacters = 256;

    /// <summary>Reads the payload; the reason is <see cref="DpopProofReason.Valid" /> when every required claim is present and well formed.</summary>
    internal static (DpopProofReason Reason, DpopClaims? Claims) Read(byte[] payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);

            return document.RootElement.ValueKind == JsonValueKind.Object
                ? ReadObject(document.RootElement)
                : (DpopProofReason.ClaimMalformed, null);
        }
        catch (JsonException)
        {
            return (DpopProofReason.ClaimMalformed, null);
        }
    }

    private static (DpopProofReason Reason, DpopClaims? Claims) ReadObject(JsonElement root)
    {
        var jti = ReadString(root, "jti", required: true);
        var method = ReadString(root, "htm", required: true);
        var uri = ReadString(root, "htu", required: true);
        var issuedAt = ReadIssuedAt(root);
        var hash = ReadString(root, "ath", required: false);
        var nonce = ReadString(root, "nonce", required: false);

        var failure = new[] { jti.Failure, method.Failure, uri.Failure, issuedAt.Failure, hash.Failure, nonce.Failure }
            .FirstOrDefault(reason => reason != DpopProofReason.Valid);

        if (failure != DpopProofReason.Valid)
        {
            return (failure, null);
        }

        return jti.Value!.Length is < 1 or > MaximumJtiCharacters
            ? (DpopProofReason.ClaimMalformed, null)
            : (DpopProofReason.Valid, new DpopClaims(jti.Value!, method.Value!, uri.Value!, issuedAt.Value, hash.Value, nonce.Value));
    }

    private static (DpopProofReason Failure, string? Value) ReadString(JsonElement root, string name, bool required)
    {
        if (!root.TryGetProperty(name, out var member))
        {
            return (required ? DpopProofReason.ClaimMissing : DpopProofReason.Valid, null);
        }

        return member.ValueKind == JsonValueKind.String
            ? (DpopProofReason.Valid, member.GetString())
            : (DpopProofReason.ClaimMalformed, null);
    }

    private static (DpopProofReason Failure, long Value) ReadIssuedAt(JsonElement root)
    {
        if (!root.TryGetProperty("iat", out var member))
        {
            return (DpopProofReason.ClaimMissing, 0);
        }

        return member.ValueKind == JsonValueKind.Number && member.TryGetInt64(out var seconds)
            ? (DpopProofReason.Valid, seconds)
            : (DpopProofReason.ClaimMalformed, 0);
    }
}

