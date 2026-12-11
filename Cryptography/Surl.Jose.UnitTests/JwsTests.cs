using System.Security.Cryptography;
using System.Text;

namespace Surl.Jose.UnitTests;

[TestClass]
public sealed class JwsTests
{
    private static readonly byte[] Payload = TestKeys.Decode(Rfc7515Examples.PayloadBase64Url);

    private static string Rfc7515Rs256() => TestKeys.Compact(Rfc7515Examples.RsaHeaderBase64Url, Rfc7515Examples.PayloadBase64Url, Rfc7515Examples.RsaSignatureBase64Url);

    private static string Rfc7515Es256() => TestKeys.Compact(Rfc7515Examples.EcHeaderBase64Url, Rfc7515Examples.PayloadBase64Url, Rfc7515Examples.EcSignatureBase64Url);

    [TestMethod]
    public void Sign_Rfc7515A2Rs256_ReproducesTheRfcJwsByteForByte()
    {
        using var rsa = TestKeys.Rfc7515Rsa();

        var jws = Jws.Sign(JwsAlgorithm.Rs256, Payload, rsa);

        Assert.AreEqual(Rfc7515Rs256(), jws);
    }

    [TestMethod]
    public void Verify_Rfc7515A2Rs256_IsValidWithThePayload()
    {
        var result = Jws.Verify(Rfc7515Rs256(), TestKeys.Rfc7515RsaPublic());

        Assert.IsTrue(result.IsValid);
        Assert.AreEqual(JwsOutcome.Valid, result.Outcome);
        Assert.AreEqual("RS256", result.Header!.Algorithm);
        CollectionAssert.AreEqual(Payload, result.Payload);
        Assert.AreEqual("{\"iss\":\"joe\",\r\n \"exp\":1300819380,\r\n \"http://example.com/is_root\":true}", Encoding.UTF8.GetString(result.Payload));
    }

    [TestMethod]
    public void Verify_Rfc7515A3Es256_IsValid()
    {
        var result = Jws.Verify(Rfc7515Es256(), TestKeys.Rfc7515EcPublic());

        Assert.AreEqual(JwsOutcome.Valid, result.Outcome);
        CollectionAssert.AreEqual(Payload, result.Payload);
    }

    [TestMethod]
    public void Sign_Es256_VerifiesWithTheBclEcdsaAsFixedLengthRAndS()
    {
        using var ecdsa = TestKeys.Rfc7515Ec();

        var jws = Jws.Sign(JwsAlgorithm.Es256, Payload, ecdsa);

        var parts = jws.Split('.');
        var signature = TestKeys.Decode(parts[2]);
        Assert.HasCount(64, signature);
        Assert.IsTrue(ecdsa.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.AreEqual(JwsOutcome.Valid, Jws.Verify(jws, TestKeys.Rfc7515EcPublic()).Outcome);
    }

    [TestMethod]
    public void Sign_Ps256_VerifiesWithTheBclRsaAndAsPs256()
    {
        using var rsa = TestKeys.Rfc7515Rsa();

        var jws = Jws.Sign(JwsAlgorithm.Ps256, Payload, rsa);

        var parts = jws.Split('.');
        Assert.IsTrue(rsa.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), TestKeys.Decode(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
        var result = Jws.Verify(jws, TestKeys.Rfc7515RsaPublic());
        Assert.AreEqual(JwsOutcome.Valid, result.Outcome);
        Assert.AreEqual("PS256", result.Header!.Algorithm);
    }

    [TestMethod]
    public void Sign_KeyIdAndType_AreInTheHeaderAndReadBack()
    {
        using var ecdsa = TestKeys.Rfc7515Ec();

        var jws = Jws.Sign(JwsAlgorithm.Es256, Payload, ecdsa, "key-1", "dpop+jwt");

        var header = Jws.ReadHeader(jws);
        Assert.AreEqual(new JwsHeader("ES256", "key-1", "dpop+jwt", false), header);
        Assert.AreEqual("{\"alg\":\"ES256\",\"kid\":\"key-1\",\"typ\":\"dpop+jwt\"}", Encoding.UTF8.GetString(TestKeys.Decode(jws.Split('.')[0])));
    }

    [TestMethod]
    [DataRow(JwsAlgorithm.Rs256, false)]
    [DataRow(JwsAlgorithm.Ps256, false)]
    [DataRow(JwsAlgorithm.Es256, true)]
    public void Sign_KeyOfTheWrongKind_ThrowsArgumentException(JwsAlgorithm algorithm, bool useRsa)
    {
        using AsymmetricAlgorithm key = useRsa ? TestKeys.Rfc7515Rsa() : TestKeys.Rfc7515Ec();

        Assert.ThrowsExactly<ArgumentException>(() => Jws.Sign(algorithm, Payload, key));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("a.b")]
    [DataRow("a.b.c.d")]
    [DataRow("a*.b.c")]
    [DataRow("eyJhbGciOiJSUzI1NiJ9.a*.c")]
    [DataRow("eyJhbGciOiJSUzI1NiJ9.eA.a*")]
    public void Verify_NotThreeBase64UrlParts_IsMalformed(string? compact)
    {
        var result = Jws.Verify(compact, TestKeys.Rfc7515RsaPublic());

        Assert.AreEqual(JwsOutcome.Malformed, result.Outcome);
        Assert.IsNull(result.Header);
        Assert.IsEmpty(result.Payload);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("not json")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("{\"alg\":5}")]
    public void Verify_HeaderThatIsNotAnObjectWithAStringAlg_IsMalformed(string headerJson)
    {
        var compact = TestKeys.Compact(TestKeys.Part(headerJson), "eA", "eA");

        Assert.AreEqual(JwsOutcome.Malformed, Jws.Verify(compact, TestKeys.Rfc7515RsaPublic()).Outcome);
        Assert.IsNull(Jws.ReadHeader(compact));
    }

    [TestMethod]
    public void Verify_AlgNone_IsRefusedWhateverTheSignature()
    {
        var unsecured = TestKeys.Compact(TestKeys.Part("{\"alg\":\"none\"}"), Rfc7515Examples.PayloadBase64Url, string.Empty);

        var result = Jws.Verify(unsecured, TestKeys.Rfc7515RsaPublic());

        Assert.AreEqual(JwsOutcome.AlgorithmNone, result.Outcome);
        Assert.IsEmpty(result.Payload);
    }

    [TestMethod]
    [DataRow("HS256")]
    [DataRow("rs256")]
    [DataRow("None")]
    [DataRow("")]
    public void Verify_UnknownAlg_IsUnsupportedAlgorithm(string alg)
    {
        var compact = TestKeys.Compact(TestKeys.Part("{\"alg\":\"" + alg + "\"}"), "eA", "eA");

        Assert.AreEqual(JwsOutcome.UnsupportedAlgorithm, Jws.Verify(compact, TestKeys.Rfc7515RsaPublic()).Outcome);
    }

    [TestMethod]
    public void Verify_CritHeader_IsUnsupportedCriticalHeader()
    {
        var compact = TestKeys.Compact(TestKeys.Part("{\"alg\":\"RS256\",\"crit\":[\"exp\"],\"exp\":1}"), "eA", "eA");

        var result = Jws.Verify(compact, TestKeys.Rfc7515RsaPublic());

        Assert.AreEqual(JwsOutcome.UnsupportedCriticalHeader, result.Outcome);
        Assert.IsTrue(result.Header!.HasCriticalMembers);
    }

    [TestMethod]
    public void Verify_Es256TokenAgainstAnRsaKey_IsAlgorithmDoesNotMatchKey()
    {
        Assert.AreEqual(JwsOutcome.AlgorithmDoesNotMatchKey, Jws.Verify(Rfc7515Es256(), TestKeys.Rfc7515RsaPublic()).Outcome);
    }

    [TestMethod]
    public void Verify_Rs256TokenAgainstAnEcKey_IsAlgorithmDoesNotMatchKey()
    {
        Assert.AreEqual(JwsOutcome.AlgorithmDoesNotMatchKey, Jws.Verify(Rfc7515Rs256(), TestKeys.Rfc7515EcPublic()).Outcome);
    }

    [TestMethod]
    public void Verify_PayloadChangedAfterSigning_IsBadSignatureWithNoPayload()
    {
        var parts = Rfc7515Rs256().Split('.');
        var tampered = TestKeys.Compact(parts[0], TestKeys.Part("{\"iss\":\"mallory\"}"), parts[2]);

        var result = Jws.Verify(tampered, TestKeys.Rfc7515RsaPublic());

        Assert.AreEqual(JwsOutcome.BadSignature, result.Outcome);
        Assert.IsEmpty(result.Payload);
        Assert.AreEqual("RS256", result.Header!.Algorithm);
    }

    [TestMethod]
    public void Verify_Rs256HeaderOverAPssSignature_IsBadSignature()
    {
        using var rsa = TestKeys.Rfc7515Rsa();
        var pss = Jws.Sign(JwsAlgorithm.Ps256, Payload, rsa).Split('.');
        var relabelled = TestKeys.Compact(Rfc7515Examples.RsaHeaderBase64Url, pss[1], pss[2]);

        Assert.AreEqual(JwsOutcome.BadSignature, Jws.Verify(relabelled, TestKeys.Rfc7515RsaPublic()).Outcome);
    }

    [TestMethod]
    public void Verify_SignatureOfTheWrongLength_IsBadSignature()
    {
        var parts = Rfc7515Es256().Split('.');
        var truncated = TestKeys.Compact(parts[0], parts[1], parts[2][..20]);
        var rsaTruncated = TestKeys.Compact(Rfc7515Examples.RsaHeaderBase64Url, parts[1], "eA");

        Assert.AreEqual(JwsOutcome.BadSignature, Jws.Verify(truncated, TestKeys.Rfc7515EcPublic()).Outcome);
        Assert.AreEqual(JwsOutcome.BadSignature, Jws.Verify(rsaTruncated, TestKeys.Rfc7515RsaPublic()).Outcome);
    }

    [TestMethod]
    public void Verify_Es256SignedByAnotherKey_IsBadSignature()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var jws = Jws.Sign(JwsAlgorithm.Es256, Payload, other);

        Assert.AreEqual(JwsOutcome.BadSignature, Jws.Verify(jws, TestKeys.Rfc7515EcPublic()).Outcome);
    }

    [TestMethod]
    [DataRow(JwsAlgorithm.Rs256, "RS256", JwkKeyType.Rsa)]
    [DataRow(JwsAlgorithm.Ps256, "PS256", JwkKeyType.Rsa)]
    [DataRow(JwsAlgorithm.Es256, "ES256", JwkKeyType.EcP256)]
    public void JwsAlgorithms_NameAndKeyType_AreTheRfc7518Ones(JwsAlgorithm algorithm, string name, JwkKeyType keyType)
    {
        Assert.AreEqual(name, algorithm.NameOf());
        Assert.AreEqual(keyType, algorithm.KeyTypeOf());
        Assert.IsTrue(JwsAlgorithms.TryParse(name, out var parsed));
        Assert.AreEqual(algorithm, parsed);
    }
}
