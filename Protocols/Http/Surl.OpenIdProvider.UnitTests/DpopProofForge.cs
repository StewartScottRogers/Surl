using System.Security.Cryptography;
using System.Text;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// Builds the DPoP proofs of RFC 9449 section 4.2 from the BCL's keys, as a client would, never from a client's output.
/// </summary>
internal static class DpopProofForge
{
    public static string Thumbprint(ECDsa key) => JsonWebKey.FromEcdsa(key).Thumbprint();

    public static string Proof(ECDsa key, string htu, long issuedAt, string jti, string htm = "POST", string? nonce = null)
    {
        var header = "{\"typ\":\"dpop+jwt\",\"alg\":\"ES256\",\"jwk\":" + JsonWebKey.FromEcdsa(key).ToJson() + "}";
        var payload = "{\"jti\":\"" + jti + "\",\"htm\":\"" + htm + "\",\"htu\":\"" + htu + "\",\"iat\":" + issuedAt
            + (nonce is null ? string.Empty : ",\"nonce\":\"" + nonce + "\"") + "}";
        var input = Base64Url.Encode(Encoding.UTF8.GetBytes(header)) + "." + Base64Url.Encode(Encoding.UTF8.GetBytes(payload));
        var signature = key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return input + "." + Base64Url.Encode(signature);
    }
}
