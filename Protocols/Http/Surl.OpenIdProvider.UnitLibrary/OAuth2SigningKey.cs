using System.Numerics;
using System.Security.Cryptography;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// The provider's signing key (ADR-0211, decision 8): by default an EC P-256 key whose private scalar is drawn from the
/// provider's random source, so a seeded source gives the same key and the same <c>kid</c> every run, made on first use;
/// or a key a test supplied (<see cref="OAuth2SigningKeyReader"/>, <c>--oauth2-signing-key</c>), RS256 for an RSA key and
/// ES256 for an EC P-256 one. It publishes its public half and signs; the private half never leaves the object.
/// </summary>
public sealed class OAuth2SigningKey
{
    private const int ScalarByteCount = 32;

    /// <summary>The order n of the P-256 group (FIPS 186-4 D.1.2.3); a private scalar lies in 1 to n-1.</summary>
    private static readonly BigInteger GroupOrder = BigInteger.Parse(
        "0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551",
        System.Globalization.NumberStyles.HexNumber,
        System.Globalization.CultureInfo.InvariantCulture);

    private readonly Lazy<(JwsAlgorithm Algorithm, AsymmetricAlgorithm Private, JsonWebKey Public)> made;

    /// <summary>Makes a key that draws its private scalar from <paramref name="random"/> when first used.</summary>
    /// <param name="random">Where the private scalar is drawn from.</param>
    public OAuth2SigningKey(IProviderRandom random) => made = new(() => Make(random));

    /// <summary>Wraps a key a test supplied.</summary>
    /// <param name="algorithm">RS256 for an <see cref="RSA"/> key, ES256 for an <see cref="ECDsa"/> P-256 key.</param>
    /// <param name="privateKey">The private key.</param>
    internal OAuth2SigningKey(JwsAlgorithm algorithm, AsymmetricAlgorithm privateKey) =>
        made = new(() => (algorithm, privateKey, WithThumbprint(algorithm, privateKey)));

    /// <summary>
    /// The public JWK of the signing key: <c>use</c> <c>sig</c>, <c>alg</c> its algorithm, and the RFC 7638 thumbprint as <c>kid</c>.
    /// </summary>
    public JsonWebKey PublicKey => made.Value.Public;

    /// <summary>
    /// Signs a payload as a compact JWS whose <c>kid</c> is the key's thumbprint.
    /// </summary>
    /// <param name="payload">The payload bytes.</param>
    /// <param name="type">The <c>typ</c> header, such as <c>at+jwt</c> or <c>JWT</c>.</param>
    /// <returns>The compact JWS.</returns>
    public string Sign(ReadOnlySpan<byte> payload, string type) =>
        Jws.Sign(made.Value.Algorithm, payload, made.Value.Private, made.Value.Public.KeyId, type);

    private static (JwsAlgorithm Algorithm, AsymmetricAlgorithm Private, JsonWebKey Public) Make(IProviderRandom random)
    {
        var drawn = new BigInteger(random.NextBytes(ProviderRandomKind.SigningKey, ScalarByteCount), isUnsigned: true, isBigEndian: true);
        var scalar = (drawn % (GroupOrder - 1)) + 1;
        var minimal = scalar.ToByteArray(isUnsigned: true, isBigEndian: true);
        var scalarBytes = new byte[ScalarByteCount];
        minimal.CopyTo(scalarBytes, ScalarByteCount - minimal.Length);
        var key = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = P256PublicPoint.Compute(scalarBytes), D = scalarBytes });

        return (JwsAlgorithm.Es256, key, WithThumbprint(JwsAlgorithm.Es256, key));
    }

    private static JsonWebKey WithThumbprint(JwsAlgorithm algorithm, AsymmetricAlgorithm key)
    {
        var name = algorithm.NameOf();
        JsonWebKey Publish(string? keyId) => key is ECDsa ecdsa
            ? JsonWebKey.FromEcdsa(ecdsa, keyId, name, "sig")
            : JsonWebKey.FromRsa((RSA)key, keyId, name, "sig");

        return Publish(Publish(null).Thumbprint());
    }
}
