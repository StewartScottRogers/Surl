using System.Numerics;
using System.Security.Cryptography;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// Makes the provider's signing key (ADR-0211, decision 8): an EC P-256 key whose private scalar is drawn from the
/// provider's random source, so a seeded source gives the same key and the same <c>kid</c> every run. Only the
/// public half is returned.
/// </summary>
internal static class OAuth2SigningKey
{
    private const int ScalarByteCount = 32;
    private const string AlgorithmName = "ES256";

    /// <summary>The order n of the P-256 group (FIPS 186-4 D.1.2.3); a private scalar lies in 1 to n-1.</summary>
    private static readonly BigInteger GroupOrder = BigInteger.Parse(
        "0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551",
        System.Globalization.NumberStyles.HexNumber,
        System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Makes the public JWK of the signing key: <c>use</c> <c>sig</c>, <c>alg</c> <c>ES256</c>, and the RFC 7638 thumbprint as <c>kid</c>.
    /// </summary>
    /// <param name="random">Where the private scalar is drawn from.</param>
    /// <returns>The public key.</returns>
    public static JsonWebKey CreatePublicKey(IProviderRandom random)
    {
        var drawn = new BigInteger(random.NextBytes(ProviderRandomKind.SigningKey, ScalarByteCount), isUnsigned: true, isBigEndian: true);
        var scalar = (drawn % (GroupOrder - 1)) + 1;
        var minimal = scalar.ToByteArray(isUnsigned: true, isBigEndian: true);
        var scalarBytes = new byte[ScalarByteCount];
        minimal.CopyTo(scalarBytes, ScalarByteCount - minimal.Length);
        using var publicOnly = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = P256PublicPoint.Compute(scalarBytes) });
        var withoutKeyId = JsonWebKey.FromEcdsa(publicOnly, algorithm: AlgorithmName, use: "sig");

        return JsonWebKey.FromEcdsa(publicOnly, withoutKeyId.Thumbprint(), AlgorithmName, "sig");
    }
}
