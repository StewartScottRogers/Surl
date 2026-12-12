using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.BlindRsa;

namespace Surl.PrivacyPass.UnitTests;

/// <summary>The issuer key of RFC 9578 Appendix A.2, and a second key to be the wrong one.</summary>
internal static class TestKeys
{
    private static readonly Lazy<BlindRsaPrivateKey> RfcKey = new(() => FromPem(Encoding.ASCII.GetString(Convert.FromHexString(RfcVectors.IssuanceVectors[0].PrivateKeyPemHex))));

    private static readonly Lazy<BlindRsaPrivateKey> OtherKey = new(() => BlindRsaKeyGenerator.Generate(new SeededRandomByteSource([1, 2, 3])));

    public static BlindRsaPrivateKey Rfc => RfcKey.Value;

    public static BlindRsaPrivateKey Other => OtherKey.Value;

    public static TokenKey RfcTokenKey => TokenKey.FromPublicKey(Rfc.PublicKey);

    public static BlindRsaPrivateKey FromPem(string pem)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(pem);
        var parameters = rsa.ExportParameters(true);
        return BlindRsaPrivateKey.FromPrimes(
            new BigInteger(parameters.P!, isUnsigned: true, isBigEndian: true),
            new BigInteger(parameters.Q!, isUnsigned: true, isBigEndian: true),
            new BigInteger(parameters.Exponent!, isUnsigned: true, isBigEndian: true));
    }
}
