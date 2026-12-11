using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Surl.Jose;

/// <summary>
/// JWS compact serialization (RFC 7515 section 7.1): signs with RS256, PS256 and ES256, and
/// verifies without ever throwing on a token a peer sent, answering a <see cref="JwsOutcome" />.
/// ES256 signatures are the fixed-length R then S of RFC 7518 section 3.4, not DER.
/// </summary>
public static class Jws
{
    /// <summary>Signs <paramref name="payload" /> and returns the compact serialization <c>header.payload.signature</c>.</summary>
    /// <param name="algorithm">The algorithm; <paramref name="key" /> must be an <see cref="RSA" /> for RS256 and PS256, an <see cref="ECDsa" /> on P-256 for ES256.</param>
    /// <param name="payload">The payload bytes.</param>
    /// <param name="key">The private key.</param>
    /// <param name="keyId">The <c>kid</c> header, or <see langword="null" /> for none.</param>
    /// <param name="type">The <c>typ</c> header (<c>JWT</c>, <c>dpop+jwt</c>), or <see langword="null" /> for none.</param>
    /// <returns>The compact JWS.</returns>
    /// <exception cref="ArgumentException">The key is not of the kind <paramref name="algorithm" /> needs: a programming error, not a peer's.</exception>
    public static string Sign(
        JwsAlgorithm algorithm,
        ReadOnlySpan<byte> payload,
        AsymmetricAlgorithm key,
        string? keyId = null,
        string? type = null)
    {
        var header = WriteHeader(algorithm, keyId, type);
        var signingInput = Base64Url.Encode(header) + "." + Base64Url.Encode(payload);
        var signature = SignData(algorithm, key, Encoding.ASCII.GetBytes(signingInput));

        return signingInput + "." + Base64Url.Encode(signature);
    }

    /// <summary>Reads the protected header of a compact JWS without checking its signature, for choosing a key by <c>kid</c>.</summary>
    /// <param name="compact">The compact JWS.</param>
    /// <returns>The header, or <see langword="null" /> when the token is malformed.</returns>
    public static JwsHeader? ReadHeader(string? compact)
    {
        return Split(compact)?.Header;
    }

    /// <summary>Verifies a compact JWS against a public key.</summary>
    /// <param name="compact">The compact JWS a peer sent.</param>
    /// <param name="key">The public key to verify with; its kind must match the token's <c>alg</c>.</param>
    /// <returns>The outcome; the payload is returned only for <see cref="JwsOutcome.Valid" />.</returns>
    public static JwsVerification Verify(string? compact, JsonWebKey key)
    {
        var parts = Split(compact);

        return parts is null
            ? Refuse(JwsOutcome.Malformed, null)
            : Decide(parts, key);
    }

    private static JwsVerification Decide(CompactParts parts, JsonWebKey key)
    {
        var header = parts.Header;
        var outcome = DecideBeforeSignature(header, key, out var algorithm);

        if (outcome is not null)
        {
            return Refuse(outcome.Value, header);
        }

        var valid = SignatureVerifies(algorithm, key, parts.SigningInput, parts.Signature);

        return valid
            ? new JwsVerification(JwsOutcome.Valid, header, parts.Payload)
            : Refuse(JwsOutcome.BadSignature, header);
    }

    private static JwsOutcome? DecideBeforeSignature(JwsHeader header, JsonWebKey key, out JwsAlgorithm algorithm)
    {
        var supported = JwsAlgorithms.TryParse(header.Algorithm, out algorithm);

        if (header.Algorithm == JwsAlgorithms.NoneName)
        {
            return JwsOutcome.AlgorithmNone;
        }

        if (!supported)
        {
            return JwsOutcome.UnsupportedAlgorithm;
        }

        if (header.HasCriticalMembers)
        {
            return JwsOutcome.UnsupportedCriticalHeader;
        }

        return algorithm.KeyTypeOf() == key.KeyType ? null : JwsOutcome.AlgorithmDoesNotMatchKey;
    }

    private static JwsVerification Refuse(JwsOutcome outcome, JwsHeader? header)
    {
        return new JwsVerification(outcome, header, []);
    }

    private static CompactParts? Split(string? compact)
    {
        var parts = compact?.Split('.');

        return parts is { Length: 3 }
            && Base64Url.TryDecode(parts[0], out var headerBytes)
            && Base64Url.TryDecode(parts[1], out var payload)
            && Base64Url.TryDecode(parts[2], out var signature)
            && ParseHeader(headerBytes) is { } header
                ? new CompactParts(header, payload, signature, Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]))
                : null;
    }

    private static JwsHeader? ParseHeader(byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var algorithm = root.ValueKind == JsonValueKind.Object ? JsonMembers.String(root, "alg") : null;

            return algorithm is null
                ? null
                : new JwsHeader(algorithm, JsonMembers.String(root, "kid"), JsonMembers.String(root, "typ"), root.TryGetProperty("crit", out _));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static byte[] WriteHeader(JwsAlgorithm algorithm, string? keyId, string? type)
    {
        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(stream, HeaderWriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("alg", algorithm.NameOf());
            WriteOptionalString(writer, "kid", keyId);
            WriteOptionalString(writer, "typ", type);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    private static void WriteOptionalString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    private static byte[] SignData(JwsAlgorithm algorithm, AsymmetricAlgorithm key, byte[] signingInput)
    {
        if (key is RSA rsa && algorithm != JwsAlgorithm.Es256)
        {
            return rsa.SignData(signingInput, HashAlgorithmName.SHA256, RsaPadding(algorithm));
        }

        if (key is ECDsa ecdsa && algorithm == JwsAlgorithm.Es256)
        {
            return ecdsa.SignData(signingInput, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        throw new ArgumentException($"A {algorithm.NameOf()} signature needs a {algorithm.KeyTypeOf()} key.", nameof(key));
    }

    private static RSASignaturePadding RsaPadding(JwsAlgorithm algorithm)
    {
        return algorithm == JwsAlgorithm.Ps256 ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1;
    }
    private static bool SignatureVerifies(JwsAlgorithm algorithm, JsonWebKey key, byte[] signingInput, byte[] signature)
    {
        if (algorithm == JwsAlgorithm.Es256)
        {
            using var ecdsa = key.CreateEcdsa();

            return ecdsa.VerifyData(signingInput, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        using var rsa = key.CreateRsa();
        var padding = algorithm == JwsAlgorithm.Ps256 ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1;

        return rsa.VerifyData(signingInput, signature, HashAlgorithmName.SHA256, padding);
    }

    private static readonly JsonWriterOptions HeaderWriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record CompactParts(JwsHeader Header, byte[] Payload, byte[] Signature, byte[] SigningInput);
}
