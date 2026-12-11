using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Surl.Jose;

/// <summary>
/// A JSON Web Key holding a public key (RFC 7517): RSA of 2048 bits or more, or EC on P-256.
/// A key is made only by <see cref="FromRsa" />, <see cref="FromEcdsa" /> or <see cref="TryParse" />, so
/// every instance is a well-formed key: an RSA modulus of 2048 bits or more with odd modulus and exponent, or a point on P-256. A private member (<c>d</c>) in parsed
/// text is ignored and never kept.
/// </summary>
public sealed class JsonWebKey
{
    private const int MinimumRsaModulusBytes = 256;
    private const int P256CoordinateBytes = 32;
    private const string RsaName = "RSA";
    private const string EcName = "EC";
    private const string P256Name = "P-256";

    private static readonly HashSet<string?> P256CurveNames = ["1.2.840.10045.3.1.7", "nistP256", "ECDSA_P256"];

    private readonly byte[] _modulus;
    private readonly byte[] _exponent;
    private readonly byte[] _x;
    private readonly byte[] _y;

    private JsonWebKey(
        JwkKeyType keyType,
        byte[] modulus,
        byte[] exponent,
        byte[] x,
        byte[] y,
        string? keyId,
        string? use,
        string? algorithm)
    {
        KeyType = keyType;
        _modulus = modulus;
        _exponent = exponent;
        _x = x;
        _y = y;
        KeyId = keyId;
        Use = use;
        Algorithm = algorithm;
    }

    /// <summary>The kind of key.</summary>
    public JwkKeyType KeyType { get; }

    /// <summary>The <c>kid</c> member, or <see langword="null" />.</summary>
    public string? KeyId { get; }

    /// <summary>The <c>use</c> member (<c>sig</c> or <c>enc</c>), or <see langword="null" />.</summary>
    public string? Use { get; }

    /// <summary>The <c>alg</c> member, or <see langword="null" />.</summary>
    public string? Algorithm { get; }

    /// <summary>The RSA modulus <c>n</c>, big-endian with no leading zero; empty for an EC key.</summary>
    public ReadOnlyMemory<byte> Modulus => _modulus;

    /// <summary>The RSA public exponent <c>e</c>; empty for an EC key.</summary>
    public ReadOnlyMemory<byte> Exponent => _exponent;

    /// <summary>The EC point's <c>x</c> coordinate, 32 bytes; empty for an RSA key.</summary>
    public ReadOnlyMemory<byte> X => _x;

    /// <summary>The EC point's <c>y</c> coordinate, 32 bytes; empty for an RSA key.</summary>
    public ReadOnlyMemory<byte> Y => _y;

    /// <summary>Makes the public JWK of an RSA key.</summary>
    /// <param name="rsa">The key, public or private; only its public half is read.</param>
    /// <param name="keyId">The <c>kid</c>, or <see langword="null" />.</param>
    /// <param name="algorithm">The <c>alg</c>, or <see langword="null" />.</param>
    /// <param name="use">The <c>use</c>, or <see langword="null" />.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException">The modulus is under 2048 bits.</exception>
    public static JsonWebKey FromRsa(RSA rsa, string? keyId = null, string? algorithm = null, string? use = null)
    {
        var parameters = rsa.ExportParameters(false);

        return parameters.Modulus!.Length < MinimumRsaModulusBytes
            ? throw new ArgumentException("An RSA JWK needs a modulus of 2048 bits or more.", nameof(rsa))
            : new JsonWebKey(JwkKeyType.Rsa, parameters.Modulus, parameters.Exponent!, [], [], keyId, use, algorithm);
    }

    /// <summary>Makes the public JWK of an EC P-256 key.</summary>
    /// <param name="ecdsa">The key, public or private; only its public half is read.</param>
    /// <param name="keyId">The <c>kid</c>, or <see langword="null" />.</param>
    /// <param name="algorithm">The <c>alg</c>, or <see langword="null" />.</param>
    /// <param name="use">The <c>use</c>, or <see langword="null" />.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException">The key is on another curve than P-256.</exception>
    public static JsonWebKey FromEcdsa(ECDsa ecdsa, string? keyId = null, string? algorithm = null, string? use = null)
    {
        var parameters = ecdsa.ExportParameters(false);
        var oid = parameters.Curve.Oid;
        var isP256 = P256CurveNames.Contains(oid.Value) | P256CurveNames.Contains(oid.FriendlyName);

        return isP256
            ? new JsonWebKey(JwkKeyType.EcP256, [], [], parameters.Q.X!, parameters.Q.Y!, keyId, use, algorithm)
            : throw new ArgumentException("An EC JWK here is on P-256 only.", nameof(ecdsa));
    }

    /// <summary>Reads a JWK from JSON text without throwing.</summary>
    /// <param name="json">The JSON text of one JWK.</param>
    /// <param name="key">The key, when the text is a usable RSA (2048 bits or more) or EC P-256 public key.</param>
    /// <returns><see langword="true" /> when <paramref name="key" /> was made.</returns>
    public static bool TryParse(string? json, [NotNullWhen(true)] out JsonWebKey? key)
    {
        key = json is null ? null : ParseOrNull(json);

        return key is not null;
    }

    /// <summary>Makes a new <see cref="RSA" /> holding this public key; the caller disposes it. Call it on an RSA key only.</summary>
    /// <returns>The RSA public key.</returns>
    /// <exception cref="InvalidOperationException">This is not an RSA key.</exception>
    public RSA CreateRsa()
    {
        var rsa = RSA.Create();
        rsa.ImportParameters(new RSAParameters { Modulus = _modulus, Exponent = _exponent });

        return rsa;
    }

    /// <summary>Makes a new <see cref="ECDsa" /> holding this public key; the caller disposes it. Call it on an EC key only.</summary>
    /// <returns>The EC P-256 public key.</returns>
    public ECDsa CreateEcdsa()
    {
        return ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = _x, Y = _y },
        });
    }

    /// <summary>Writes this key as the JSON object RFC 7517 section 4 describes.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            WriteKeyMembers(writer);
            WriteOptionalString(writer, "use", Use);
            WriteOptionalString(writer, "alg", Algorithm);
            WriteOptionalString(writer, "kid", KeyId);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Computes the RFC 7638 JWK thumbprint: the base64url SHA-256 of the required members in lexicographic order.</summary>
    /// <returns>The thumbprint, which is also a good <c>kid</c>.</returns>
    public string Thumbprint()
    {
        var canonical = KeyType == JwkKeyType.Rsa
            ? $$"""{"e":"{{Base64Url.Encode(_exponent)}}","kty":"RSA","n":"{{Base64Url.Encode(_modulus)}}"}"""
            : $$"""{"crv":"P-256","kty":"EC","x":"{{Base64Url.Encode(_x)}}","y":"{{Base64Url.Encode(_y)}}"}""";

        return Base64Url.Encode(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static JsonWebKey? ParseOrNull(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var key = root.ValueKind == JsonValueKind.Object ? FromObject(root) : null;

            return key;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonWebKey? FromObject(JsonElement root)
    {
        return JsonMembers.String(root, "kty") switch
        {
            RsaName => FromRsaObject(root),
            EcName => FromEcObject(root),
            _ => null,
        };
    }

    private static JsonWebKey? FromRsaObject(JsonElement root)
    {
        var modulus = JsonMembers.Base64UrlBytes(root, "n");
        var exponent = JsonMembers.Base64UrlBytes(root, "e");
        var usable = modulus is { Length: >= MinimumRsaModulusBytes } && modulus[0] != 0 && (modulus[^1] & 1) == 1 && exponent is { Length: > 0 } && (exponent[^1] & 1) == 1;

        return usable
            ? new JsonWebKey(JwkKeyType.Rsa, modulus!, exponent!, [], [], JsonMembers.String(root, "kid"), JsonMembers.String(root, "use"), JsonMembers.String(root, "alg"))
            : null;
    }

    private static JsonWebKey? FromEcObject(JsonElement root)
    {
        var x = JsonMembers.Base64UrlBytes(root, "x");
        var y = JsonMembers.Base64UrlBytes(root, "y");
        var usable = JsonMembers.String(root, "crv") == P256Name
            && x is { Length: P256CoordinateBytes }
            && y is { Length: P256CoordinateBytes }
            && P256PublicPoint.IsOnCurve(x, y);

        return usable
            ? new JsonWebKey(JwkKeyType.EcP256, [], [], x!, y!, JsonMembers.String(root, "kid"), JsonMembers.String(root, "use"), JsonMembers.String(root, "alg"))
            : null;
    }

    private void WriteKeyMembers(Utf8JsonWriter writer)
    {
        if (KeyType == JwkKeyType.Rsa)
        {
            writer.WriteString("kty", RsaName);
            writer.WriteString("n", Base64Url.Encode(_modulus));
            writer.WriteString("e", Base64Url.Encode(_exponent));
        }
        else
        {
            writer.WriteString("kty", EcName);
            writer.WriteString("crv", P256Name);
            writer.WriteString("x", Base64Url.Encode(_x));
            writer.WriteString("y", Base64Url.Encode(_y));
        }
    }

    private static void WriteOptionalString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }
}
