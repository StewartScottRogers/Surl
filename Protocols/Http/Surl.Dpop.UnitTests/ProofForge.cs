using System.Security.Cryptography;
using System.Text;
using Surl.Jose;

namespace Surl.Dpop.UnitTests;

/// <summary>Builds DPoP proofs from RFC 9449 section 4.2's claims with the BCL's keys, never from a client's output.</summary>
internal static class ProofForge
{
    public static string EcJwk(ECDsa key)
    {
        return JsonWebKey.FromEcdsa(key).ToJson();
    }

    public static string RsaJwk(RSA key)
    {
        return JsonWebKey.FromRsa(key).ToJson();
    }

    public static string Header(string alg, string? jwkJson, string typ = "dpop+jwt", string extra = "")
    {
        var jwk = jwkJson is null ? string.Empty : ",\"jwk\":" + jwkJson;

        return "{\"typ\":\"" + typ + "\",\"alg\":\"" + alg + "\"" + jwk + extra + "}";
    }

    public static string SignEs256(ECDsa key, string headerJson, string payloadJson)
    {
        return Build(headerJson, payloadJson, input => key.SignData(input, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    public static string SignRsa(RSA key, string headerJson, string payloadJson, RSASignaturePadding padding)
    {
        return Build(headerJson, payloadJson, input => key.SignData(input, HashAlgorithmName.SHA256, padding));
    }

    public static string Build(string headerJson, string payloadJson, Func<byte[], byte[]> sign)
    {
        var signingInput = Base64Url.Encode(Encoding.UTF8.GetBytes(headerJson)) + "." + Base64Url.Encode(Encoding.UTF8.GetBytes(payloadJson));

        return signingInput + "." + Base64Url.Encode(sign(Encoding.ASCII.GetBytes(signingInput)));
    }

    public static string Ec(ECDsa key, string payloadJson, string typ = "dpop+jwt", string? headerExtra = null)
    {
        return SignEs256(key, Header("ES256", EcJwk(key), typ, headerExtra ?? string.Empty), payloadJson);
    }
}
