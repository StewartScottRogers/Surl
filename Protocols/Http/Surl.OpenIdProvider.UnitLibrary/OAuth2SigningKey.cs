using System.Numerics;
using System.Security.Cryptography;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// The provider's signing key (ADR-0211, decision 8): an EC P-256 key whose private scalar is drawn from the
/// provider's random source, so a seeded source gives the same key and the same <c>kid</c> every run. It is made
/// on first use. It publishes its public half and signs; the private half never leaves the object.
/// </summary>
/// <param name="random">Where the private scalar is drawn from.</param>
internal sealed class OAuth2SigningKey(IProviderRandom random)
{
    private const int ScalarByteCount = 32;
    private const string AlgorithmName = "ES256";

    /// <summary>The order n of the P-256 group (FIPS 186-4 D.1.2.3); a private scalar lies in 1 to n-1.</summary>
    private static readonly BigInteger GroupOrder = BigInteger.Parse(
        "0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551",
        System.Globalization.NumberStyles.HexNumber,
        System.Globalization.CultureInfo.InvariantCulture);

    private readonly Lazy<(ECDsa Private, JsonWebKey Public)> made = new(() => Make(random));

    /// <summary>
    /// The public JWK of the signing key: <c>use</c> <c>sig</c>, <c>alg</c> <c>ES256</c>, and the RFC 7638 thumbprint as <c>kid</c>.
    /// </summary>
    public JsonWebKey PublicKey => made.Value.Public;

    /// <summary>
    /// Signs a payload as a compact JWS whose <c>kid</c> is the key's thumbprint.
    /// </summary>
    /// <param name="payload">The payload bytes.</param>
    /// <param name="type">The <c>typ</c> header, such as <c>at+jwt</c> or <c>JWT</c>.</param>
    /// <returns>The compact JWS.</returns>
    public string Sign(ReadOnlySpan<byte> payload, string type) =>
        Jws.Sign(JwsAlgorithm.Es256, payload, made.Value.Private, made.Value.Public.KeyId, type);

    private static (ECDsa Private, JsonWebKey Public) Make(IProviderRandom random)
    {
        var drawn = new BigInteger(random.NextBytes(ProviderRandomKind.SigningKey, ScalarByteCount), isUnsigned: true, isBigEndian: true);
        var scalar = (drawn % (GroupOrder - 1)) + 1;
        var minimal = scalar.ToByteArray(isUnsigned: true, isBigEndian: true);
        var scalarBytes = new byte[ScalarByteCount];
        minimal.CopyTo(scalarBytes, ScalarByteCount - minimal.Length);
        var key = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = P256PublicPoint.Compute(scalarBytes), D = scalarBytes });
        var withoutKeyId = JsonWebKey.FromEcdsa(key, algorithm: AlgorithmName, use: "sig");

        return (key, JsonWebKey.FromEcdsa(key, withoutKeyId.Thumbprint(), AlgorithmName, "sig"));
    }
}
