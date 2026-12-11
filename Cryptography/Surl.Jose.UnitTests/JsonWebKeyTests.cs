using System.Security.Cryptography;
using System.Text;

namespace Surl.Jose.UnitTests;

[TestClass]
public sealed class JsonWebKeyTests
{
    [TestMethod]
    public void Thumbprint_Rfc7638Section31Key_ReproducesTheRfcValue()
    {
        var json = "{\"kty\":\"RSA\",\"n\":\"" + Rfc7515Examples.Rfc7638RsaModulus + "\",\"e\":\"AQAB\",\"alg\":\"RS256\",\"kid\":\"2011-04-29\"}";

        Assert.IsTrue(JsonWebKey.TryParse(json, out var key));

        Assert.AreEqual(Rfc7515Examples.Rfc7638Thumbprint, key.Thumbprint());
        Assert.AreEqual("RS256", key.Algorithm);
        Assert.AreEqual("2011-04-29", key.KeyId);
        Assert.IsNull(key.Use);
    }

    [TestMethod]
    public void Thumbprint_EcKey_IsTheHashOfTheLexicographicMembers()
    {
        var key = TestKeys.Rfc7515EcPublic();

        var canonical = "{\"crv\":\"P-256\",\"kty\":\"EC\",\"x\":\"" + Rfc7515Examples.EcX + "\",\"y\":\"" + Rfc7515Examples.EcY + "\"}";
        Assert.AreEqual(Base64Url.Encode(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))), key.Thumbprint());
    }

    [TestMethod]
    public void ToJson_Rsa_RoundTripsThroughTryParse()
    {
        using var rsa = TestKeys.Rfc7515Rsa();
        var key = JsonWebKey.FromRsa(rsa, "k1", "RS256", "sig");

        var json = key.ToJson();

        Assert.IsTrue(JsonWebKey.TryParse(json, out var parsed));
        Assert.AreEqual(JwkKeyType.Rsa, parsed.KeyType);
        Assert.AreEqual("k1", parsed.KeyId);
        Assert.AreEqual("sig", parsed.Use);
        Assert.AreEqual("RS256", parsed.Algorithm);
        Assert.AreEqual(Rfc7515Examples.RsaModulus, Base64Url.Encode(parsed.Modulus.Span));
        Assert.AreEqual("AQAB", Base64Url.Encode(parsed.Exponent.Span));
        Assert.IsTrue(parsed.X.IsEmpty);
        Assert.AreEqual(key.Thumbprint(), parsed.Thumbprint());
        Assert.DoesNotContain("\"d\"", json);
    }

    [TestMethod]
    public void ToJson_Ec_HasTheRfc7515A3PublicMembersAndNoPrivateOne()
    {
        using var ecdsa = TestKeys.Rfc7515Ec();
        var key = JsonWebKey.FromEcdsa(ecdsa, "e1");

        var json = key.ToJson();

        Assert.AreEqual("{\"kty\":\"EC\",\"crv\":\"P-256\",\"x\":\"" + Rfc7515Examples.EcX + "\",\"y\":\"" + Rfc7515Examples.EcY + "\",\"kid\":\"e1\"}", json);
        Assert.IsTrue(JsonWebKey.TryParse(json, out var parsed));
        Assert.AreEqual(Rfc7515Examples.EcX, Base64Url.Encode(parsed.X.Span));
        Assert.AreEqual(Rfc7515Examples.EcY, Base64Url.Encode(parsed.Y.Span));
        Assert.IsTrue(parsed.Modulus.IsEmpty);
        Assert.IsTrue(parsed.Exponent.IsEmpty);
    }

    [TestMethod]
    public void TryParse_RfcA3PrivateJwk_KeepsOnlyThePublicHalf()
    {
        var json = "{\"kty\":\"EC\",\"crv\":\"P-256\",\"x\":\"" + Rfc7515Examples.EcX + "\",\"y\":\"" + Rfc7515Examples.EcY + "\",\"d\":\"" + Rfc7515Examples.EcD + "\"}";

        Assert.IsTrue(JsonWebKey.TryParse(json, out var key));

        Assert.DoesNotContain(Rfc7515Examples.EcD, key.ToJson());
    }

    [TestMethod]
    public void CreateRsaAndCreateEcdsa_GiveKeysThatVerifyTheirSignatures()
    {
        using var rsa = TestKeys.Rfc7515Rsa();
        using var ecdsa = TestKeys.Rfc7515Ec();
        var data = new byte[] { 1, 2, 3 };

        using var publicRsa = TestKeys.Rfc7515RsaPublic().CreateRsa();
        using var publicEc = TestKeys.Rfc7515EcPublic().CreateEcdsa();

        Assert.IsTrue(publicRsa.VerifyData(data, rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        Assert.IsTrue(publicEc.VerifyData(data, ecdsa.SignData(data, HashAlgorithmName.SHA256), HashAlgorithmName.SHA256));
    }

    [TestMethod]
    public void FromRsa_UnderTwoThousandAndFortyEightBits_ThrowsArgumentException()
    {
        using var small = RSA.Create(1024);

        Assert.ThrowsExactly<ArgumentException>(() => JsonWebKey.FromRsa(small));
    }

    [TestMethod]
    public void FromEcdsa_OtherCurveThanP256_ThrowsArgumentException()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);

        Assert.ThrowsExactly<ArgumentException>(() => JsonWebKey.FromEcdsa(p384));
    }

    private static string Rsa(string n, string e) => "{\"kty\":\"RSA\",\"n\":\"" + n + "\",\"e\":\"" + e + "\"}";

    private static string Ec(string crv, string x, string y) => "{\"kty\":\"EC\",\"crv\":\"" + crv + "\",\"x\":\"" + x + "\",\"y\":\"" + y + "\"}";

    [TestMethod]
    [DataRow(null)]
    [DataRow("not json")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("{\"kty\":\"oct\",\"k\":\"AAAA\"}")]
    [DataRow("{\"kty\":\"RSA\",\"e\":\"AQAB\"}")]
    [DataRow("{\"kty\":\"RSA\",\"n\":\"AQAB\",\"e\":\"AQAB\"}")]
    [DataRow("{\"kty\":\"RSA\",\"n\":\"a*\",\"e\":\"AQAB\"}")]
    public void TryParse_NotAUsableKey_IsRefused(string? json)
    {
        Assert.IsFalse(JsonWebKey.TryParse(json, out var key));
        Assert.IsNull(key);
    }

    [TestMethod]
    public void TryParse_RsaModulusWithALeadingZeroOrNoExponent_IsRefused()
    {
        var leadingZero = Base64Url.Encode(new byte[256]);

        Assert.IsFalse(JsonWebKey.TryParse(Rsa(leadingZero, "AQAB"), out _));
        Assert.IsFalse(JsonWebKey.TryParse(Rsa(Rfc7515Examples.RsaModulus, ""), out _));
    }

    [TestMethod]
    public void TryParse_EcKeyThatIsNotAUsableP256Point_IsRefused()
    {
        var x = Rfc7515Examples.EcX;
        var y = Rfc7515Examples.EcY;
        var aboveFieldPrime = Base64Url.Encode(Enumerable.Repeat((byte)0xFF, 32).ToArray());
        var offCurve = Base64Url.Encode(new byte[32].Select(_ => (byte)7).ToArray());

        Assert.IsFalse(JsonWebKey.TryParse(Ec("P-384", x, y), out _));
        Assert.IsFalse(JsonWebKey.TryParse(Ec("P-256", "AQAB", y), out _));
        Assert.IsFalse(JsonWebKey.TryParse(Ec("P-256", x, "AQAB"), out _));
        Assert.IsFalse(JsonWebKey.TryParse(Ec("P-256", offCurve, offCurve), out _));
        Assert.IsFalse(JsonWebKey.TryParse(Ec("P-256", aboveFieldPrime, y), out _));
        Assert.IsFalse(JsonWebKey.TryParse(Ec("P-256", x, aboveFieldPrime), out _));
    }

    [TestMethod]
    public void TryParse_RsaWithAnEvenModulusOrExponent_IsRefused()
    {
        var evenModulus = Base64Url.Encode(Enumerable.Repeat((byte)0xFE, 256).ToArray());

        Assert.IsFalse(JsonWebKey.TryParse(Rsa(evenModulus, "AQAB"), out _));
        Assert.IsFalse(JsonWebKey.TryParse(Rsa(Rfc7515Examples.RsaModulus, "AA"), out _));
    }
}
