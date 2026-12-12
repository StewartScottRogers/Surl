using System.Text.Json;
using Surl.Jose;

namespace Surl.Dpop;

/// <summary>Checks 1, 2, 4, 5, 6 and 7 of RFC 9449 section 4.3: one well-formed JWS, its typ and alg, its public jwk and its signature.</summary>
internal static class DpopProofReader
{
    internal const int MaximumProofCharacters = 4096;
    private const int MinimumRsaModulusBytes = 256;
    private const string ProofType = "dpop+jwt";

    private static readonly string[] PrivateKeyMembers = ["d", "p", "q", "dp", "dq", "qi", "oth", "k"];

    internal static DpopProofReading Read(IReadOnlyList<string> fields, DpopProofPolicy policy)
    {
        var failure = CheckFieldAndHeader(fields, policy, out var header);

        if (failure is not null)
        {
            return Refuse(failure.Value);
        }

        var proof = fields[0];
        var keyReading = ReadKey(proof);

        if (keyReading.Reason != DpopProofReason.Valid)
        {
            return keyReading;
        }

        JwsAlgorithms.TryParse(header!.Algorithm, out var algorithm);

        if (algorithm.KeyTypeOf() != keyReading.Key!.KeyType)
        {
            return Refuse(DpopProofReason.JwkWrongKind);
        }

        var verification = Jws.Verify(proof, keyReading.Key);

        return verification.IsValid
            ? new DpopProofReading(DpopProofReason.Valid, keyReading.Key, verification.Payload)
            : Refuse(DpopProofReason.BadSignature);
    }

    private static DpopProofReason? CheckFieldAndHeader(IReadOnlyList<string> fields, DpopProofPolicy policy, out JwsHeader? header)
    {
        header = null;

        if (fields.Count == 0)
        {
            return DpopProofReason.ProofMissing;
        }

        if (fields.Count > 1)
        {
            return DpopProofReason.ProofRepeated;
        }

        if (fields[0].Length > MaximumProofCharacters)
        {
            return DpopProofReason.ProofTooLarge;
        }

        header = Jws.ReadHeader(fields[0]);

        return header is null || header.HasCriticalMembers
            ? DpopProofReason.ProofMalformed
            : CheckTypeAndAlgorithm(header, policy);
    }

    private static DpopProofReason? CheckTypeAndAlgorithm(JwsHeader header, DpopProofPolicy policy)
    {
        if (header.Type != ProofType)
        {
            return DpopProofReason.WrongType;
        }

        return policy.Allows(header.Algorithm) ? null : DpopProofReason.AlgorithmNotAllowed;
    }

    private static DpopProofReading ReadKey(string proof)
    {
        Base64Url.TryDecode(proof.Split('.')[0], out var headerBytes);
        using var document = JsonDocument.Parse(headerBytes!);

        if (!document.RootElement.TryGetProperty("jwk", out var jwk))
        {
            return Refuse(DpopProofReason.JwkMissing);
        }

        var failure = CheckJwk(jwk);

        if (failure is not null)
        {
            return Refuse(failure.Value);
        }

        return JsonWebKey.TryParse(jwk.GetRawText(), out var key)
            ? new DpopProofReading(DpopProofReason.Valid, key, [])
            : Refuse(DpopProofReason.JwkMalformed);
    }

    private static DpopProofReason? CheckJwk(JsonElement jwk)
    {
        if (jwk.ValueKind != JsonValueKind.Object)
        {
            return DpopProofReason.JwkMalformed;
        }

        if (PrivateKeyMembers.Any(name => jwk.TryGetProperty(name, out _)))
        {
            return DpopProofReason.PrivateKey;
        }

        return IsShortRsaModulus(jwk) ? DpopProofReason.WeakKey : null;
    }

    private static bool IsShortRsaModulus(JsonElement jwk)
    {
        return jwk.TryGetProperty("kty", out var keyType)
            && keyType.ValueKind == JsonValueKind.String
            && keyType.GetString() == "RSA"
            && jwk.TryGetProperty("n", out var modulus)
            && modulus.ValueKind == JsonValueKind.String
            && Base64Url.TryDecode(modulus.GetString(), out var bytes)
            && bytes.Length < MinimumRsaModulusBytes;
    }

    private static DpopProofReading Refuse(DpopProofReason reason)
    {
        return new DpopProofReading(reason, null, []);
    }
}
