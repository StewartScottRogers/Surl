using System.Security.Cryptography;
using System.Text;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// <see cref="OAuth2SigningKeyReader"/>: the PEM of <c>--oauth2-signing-key</c> becomes the key tokens are signed with
/// (ADR-0211 decision 4, BL-2637).
/// </summary>
[TestClass]
public sealed class OAuth2SigningKeyReaderTests
{
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("""{"sub":"alice"}""");

    [TestMethod]
    public void TryRead_ARsaKeyInPkcs8_SignsRs256AndPublishesItsPublicHalf()
    {
        using var rsa = RSA.Create(2048);

        var key = OAuth2SigningKeyReader.TryRead(rsa.ExportPkcs8PrivateKeyPem(), out var problem);

        Assert.IsNull(problem);
        AssertSignsAndPublishes(key!, "RS256");
        Assert.AreEqual(Base64Url.Encode(rsa.ExportParameters(false).Modulus!), Base64Url.Encode(key!.PublicKey.Modulus.Span));
    }

    [TestMethod]
    public void TryRead_ARsaKeyInThePkcs1Block_IsRead()
    {
        using var rsa = RSA.Create(2048);

        var key = OAuth2SigningKeyReader.TryRead(rsa.ExportRSAPrivateKeyPem(), out var problem);

        Assert.IsNull(problem);
        AssertSignsAndPublishes(key!, "RS256");
    }

    [TestMethod]
    public void TryRead_AnEcP256KeyInTheSec1AndPkcs8Blocks_SignsEs256()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var fromSec1 = OAuth2SigningKeyReader.TryRead(ecdsa.ExportECPrivateKeyPem(), out var sec1Problem);
        var fromPkcs8 = OAuth2SigningKeyReader.TryRead(ecdsa.ExportPkcs8PrivateKeyPem(), out var pkcs8Problem);

        Assert.IsNull(sec1Problem);
        Assert.IsNull(pkcs8Problem);
        AssertSignsAndPublishes(fromSec1!, "ES256");
        Assert.AreEqual(fromSec1!.PublicKey.KeyId, fromPkcs8!.PublicKey.KeyId);
    }

    [TestMethod]
    public void TryRead_AnRsaKeyUnder2048Bits_IsWeak()
    {
        using var rsa = RSA.Create(1024);

        var key = OAuth2SigningKeyReader.TryRead(rsa.ExportPkcs8PrivateKeyPem(), out var problem);

        Assert.IsNull(key);
        Assert.AreEqual(OAuth2SigningKeyReader.WeakRsaKey, problem);
    }

    [TestMethod]
    public void TryRead_AnEcKeyOnAnotherCurve_IsRefused()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP384);

        var key = OAuth2SigningKeyReader.TryRead(ecdsa.ExportPkcs8PrivateKeyPem(), out var problem);

        Assert.IsNull(key);
        Assert.AreEqual(OAuth2SigningKeyReader.UnsupportedCurve, problem);
    }

    [TestMethod]
    public void TryRead_APublicKeyOnly_IsNotAPrivateKey()
    {
        using var rsa = RSA.Create(2048);
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        Assert.IsNull(OAuth2SigningKeyReader.TryRead(rsa.ExportSubjectPublicKeyInfoPem(), out var rsaProblem));
        Assert.IsNull(OAuth2SigningKeyReader.TryRead(ecdsa.ExportSubjectPublicKeyInfoPem(), out var ecProblem));
        Assert.AreEqual(OAuth2SigningKeyReader.NotASupportedPrivateKey, rsaProblem);
        Assert.AreEqual(OAuth2SigningKeyReader.NotASupportedPrivateKey, ecProblem);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("not a pem at all")]
    [DataRow("-----BEGIN PRIVATE KEY-----\nAAAA\n-----END PRIVATE KEY-----\n")]
    public void TryRead_TextThatIsNoKey_IsNotAPrivateKeyAndNamesNoText(string text)
    {
        var key = OAuth2SigningKeyReader.TryRead(text, out var problem);

        Assert.IsNull(key);
        Assert.AreEqual(OAuth2SigningKeyReader.NotASupportedPrivateKey, problem);
    }

    [TestMethod]
    public void TryRead_NoText_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => OAuth2SigningKeyReader.TryRead(null!, out _));

    [TestMethod]
    public void AJwtIssuerGivenAKey_SignsWithItAndTheJwksPublishesIt()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var key = OAuth2SigningKeyReader.TryRead(ecdsa.ExportPkcs8PrivateKeyPem(), out _)!;
        var issuer = new OAuth2JwtIssuer(new ManualTimeProvider(CodeFlowHarness.Start), new FixedProviderRandom(), key);

        var token = issuer.IssueAccessToken("https://idp.example", "app", "alice", null, 60);

        Assert.AreEqual(key.PublicKey.KeyId, issuer.PublicKey.KeyId);
        Assert.IsTrue(Jws.Verify(token, key.PublicKey).IsValid);
    }

    private static void AssertSignsAndPublishes(OAuth2SigningKey key, string algorithm)
    {
        var token = key.Sign(Payload, "JWT");
        var verification = Jws.Verify(token, key.PublicKey);

        Assert.AreEqual(algorithm, key.PublicKey.Algorithm);
        Assert.AreEqual("sig", key.PublicKey.Use);
        Assert.AreEqual(key.PublicKey.Thumbprint(), key.PublicKey.KeyId);
        Assert.IsTrue(verification.IsValid);
        Assert.AreEqual(key.PublicKey.KeyId, verification.Header!.KeyId);
    }
}
