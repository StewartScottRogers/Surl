using System.Security.Cryptography;
using System.Text;
using Surl.Jose;

namespace Surl.Dpop.UnitTests;

[TestClass]
public class DpopProofCheckerTests
{
    private const string TokenFromRfcFigure13 = "Kz~8mXK1EalYznwH-LC-1fBAo.4Ljp~zsPE_NeO.gxU";
    private const string ThumbprintOfRfcKey = "0ZcOCORZNYy-DWpqq30jZyJGHTN0d2HglBV3uiguA4I";

    private static void AssertReason(DpopProofReason expected, DpopProofResult result)
    {
        Assert.AreEqual(expected, result.Reason);
        Assert.AreEqual(expected == DpopProofReason.Valid, result.Thumbprint is not null);
    }

    [TestMethod]
    public void Check_Rfc9449Section41ExampleProof_IsValidAtItsTimeWithTheRfcThumbprint()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.FromUnixTimeSeconds(1562262616));
        var checker = new DpopProofChecker(clock, new DpopProofPolicy(), new DpopReplaySet());
        var request = new DpopProofRequest([Rfc9449Examples.Figure2Proof], "POST", "https", "server.example.com", "/token", null, null);

        var result = checker.Check(request);

        Assert.AreEqual(DpopProofReason.Valid, result.Reason);
        Assert.AreEqual(ThumbprintOfRfcKey, result.Thumbprint);
    }

    [TestMethod]
    public void Check_ValidProof_RemembersItsJtiHashWithTheKeysThumbprint()
    {
        var harness = new DpopTestHarness();

        var result = harness.Check(harness.Proof());

        var entry = harness.Replay.Entries().Single();
        Assert.AreEqual(result.Thumbprint, entry.Thumbprint);
        Assert.AreEqual(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("jti-1"))), entry.JtiHash);
    }

    [TestMethod]
    public void Check_Rfc9449Figure13ResourceProof_IsValidWithItsAccessTokenHash()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.FromUnixTimeSeconds(1562262618));
        var checker = new DpopProofChecker(clock, new DpopProofPolicy(), new DpopReplaySet());
        var request = new DpopProofRequest([Rfc9449Examples.Figure13Proof], "GET", "https", "resource.example.org", "/protectedresource", TokenFromRfcFigure13, null);

        var result = checker.Check(request);

        Assert.AreEqual(DpopProofReason.Valid, result.Reason);
        Assert.AreEqual(ThumbprintOfRfcKey, result.Thumbprint);
    }

    [TestMethod]
    public void Check_Rfc9449Figure13ProofWithAnotherToken_IsAthMismatch()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.FromUnixTimeSeconds(1562262618));
        var checker = new DpopProofChecker(clock, new DpopProofPolicy(), new DpopReplaySet());
        var request = new DpopProofRequest([Rfc9449Examples.Figure13Proof], "GET", "https", "resource.example.org", "/protectedresource", "another", null);

        AssertReason(DpopProofReason.AthMismatch, checker.Check(request));
    }

    [TestMethod]
    public void Check_ValidEs256Proof_IsAcceptedWithTheKeysThumbprint()
    {
        var harness = new DpopTestHarness();

        var result = harness.Check(harness.Proof());

        AssertReason(DpopProofReason.Valid, result);
        Assert.AreEqual(JsonWebKey.FromEcdsa(harness.Key).Thumbprint(), result.Thumbprint);
    }

    [TestMethod]
    public void Check_ValidRs256AndPs256Proofs_AreAcceptedWithTheRsaKeysThumbprint()
    {
        var harness = new DpopTestHarness();
        using var rsa = RSA.Create(2048);
        var jwk = ProofForge.RsaJwk(rsa);
        var rs256 = ProofForge.SignRsa(rsa, ProofForge.Header("RS256", jwk), harness.Payload("a"), RSASignaturePadding.Pkcs1);
        var ps256 = ProofForge.SignRsa(rsa, ProofForge.Header("PS256", jwk), harness.Payload("b"), RSASignaturePadding.Pss);

        var first = harness.Check(rs256);
        var second = harness.Check(ps256);

        AssertReason(DpopProofReason.Valid, first);
        AssertReason(DpopProofReason.Valid, second);
        Assert.AreEqual(JsonWebKey.FromRsa(rsa).Thumbprint(), first.Thumbprint);
    }

    [TestMethod]
    public void Check_NoProofField_IsProofMissing()
    {
        AssertReason(DpopProofReason.ProofMissing, new DpopTestHarness().CheckFields([]));
    }

    [TestMethod]
    public void Check_TwoProofFields_IsProofRepeated()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.ProofRepeated, harness.CheckFields([harness.Proof(), harness.Proof(harness.Payload("other"))]));
    }

    [TestMethod]
    public void Check_ProofOverFourThousandNinetySixCharacters_IsProofTooLarge()
    {
        AssertReason(DpopProofReason.ProofTooLarge, new DpopTestHarness().Check(new string('a', 4097)));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("abc")]
    [DataRow("a.b.c.d")]
    [DataRow("e30.e30.AAAA")]
    public void Check_NotAWellFormedJws_IsProofMalformed(string proof)
    {
        AssertReason(DpopProofReason.ProofMalformed, new DpopTestHarness().Check(proof));
    }

    [TestMethod]
    public void Check_HeaderWithCrit_IsProofMalformed()
    {
        var harness = new DpopTestHarness();
        var proof = ProofForge.Ec(harness.Key, harness.Payload(), headerExtra: ",\"crit\":[\"x\"],\"x\":1");

        AssertReason(DpopProofReason.ProofMalformed, harness.Check(proof));
    }

    [TestMethod]
    [DataRow("JWT")]
    [DataRow("DPOP+JWT")]
    public void Check_WrongTyp_IsWrongType(string typ)
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.WrongType, harness.Check(ProofForge.Ec(harness.Key, harness.Payload(), typ)));
    }

    [TestMethod]
    public void Check_HeaderWithoutTyp_IsWrongType()
    {
        var harness = new DpopTestHarness();
        var header = "{\"alg\":\"ES256\",\"jwk\":" + ProofForge.EcJwk(harness.Key) + "}";

        AssertReason(DpopProofReason.WrongType, harness.Check(ProofForge.SignEs256(harness.Key, header, harness.Payload())));
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("HS256")]
    [DataRow("HS512")]
    [DataRow("EdDSA")]
    [DataRow("es256")]
    public void Check_NoneSymmetricOrUnknownAlg_IsAlgorithmNotAllowed(string alg)
    {
        var harness = new DpopTestHarness();
        var header = ProofForge.Header(alg, ProofForge.EcJwk(harness.Key));

        AssertReason(DpopProofReason.AlgorithmNotAllowed, harness.Check(ProofForge.SignEs256(harness.Key, header, harness.Payload())));
    }

    [TestMethod]
    public void Check_AlgOutsideTheDpopAlgList_IsAlgorithmNotAllowed()
    {
        var harness = new DpopTestHarness(new DpopProofPolicy([JwsAlgorithm.Ps256]));

        AssertReason(DpopProofReason.AlgorithmNotAllowed, harness.Check(harness.Proof()));
    }

    [TestMethod]
    public void Check_NoJwk_IsJwkMissing()
    {
        var harness = new DpopTestHarness();
        var header = ProofForge.Header("ES256", null);

        AssertReason(DpopProofReason.JwkMissing, harness.Check(ProofForge.SignEs256(harness.Key, header, harness.Payload())));
    }

    [TestMethod]
    [DataRow("\"abc\"")]
    [DataRow("[1]")]
    [DataRow("{\"kty\":\"oct\"}")]
    [DataRow("{\"kty\":1}")]
    [DataRow("{}")]
    [DataRow("{\"kty\":\"EC\",\"crv\":\"P-384\",\"x\":\"AAAA\",\"y\":\"AAAA\"}")]
    [DataRow("{\"kty\":\"EC\",\"crv\":\"P-256\",\"x\":\"AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQE\",\"y\":\"AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQE\"}")]
    [DataRow("{\"kty\":\"RSA\",\"e\":\"AQAB\"}")]
    [DataRow("{\"kty\":\"RSA\",\"n\":5,\"e\":\"AQAB\"}")]
    [DataRow("{\"kty\":\"RSA\",\"n\":\"!!!\",\"e\":\"AQAB\"}")]
    public void Check_JwkThatIsNotAUsablePublicKey_IsJwkMalformed(string jwk)
    {
        var harness = new DpopTestHarness();
        var header = ProofForge.Header("ES256", jwk);

        AssertReason(DpopProofReason.JwkMalformed, harness.Check(ProofForge.SignEs256(harness.Key, header, harness.Payload())));
    }

    [TestMethod]
    [DataRow("d")]
    [DataRow("p")]
    [DataRow("q")]
    [DataRow("dp")]
    [DataRow("dq")]
    [DataRow("qi")]
    [DataRow("oth")]
    [DataRow("k")]
    public void Check_JwkWithAPrivateMember_IsPrivateKey(string member)
    {
        var harness = new DpopTestHarness();
        var publicJwk = ProofForge.EcJwk(harness.Key);
        var jwk = publicJwk[..^1] + ",\"" + member + "\":\"AAAA\"}";
        var header = ProofForge.Header("ES256", jwk);

        AssertReason(DpopProofReason.PrivateKey, harness.Check(ProofForge.SignEs256(harness.Key, header, harness.Payload())));
    }

    [TestMethod]
    public void Check_RsaJwkUnder2048Bits_IsWeakKey()
    {
        var harness = new DpopTestHarness();
        var modulus = Base64Url.Encode(new byte[128]);
        var header = ProofForge.Header("RS256", "{\"kty\":\"RSA\",\"n\":\"" + modulus + "\",\"e\":\"AQAB\"}");

        AssertReason(DpopProofReason.WeakKey, harness.Check(ProofForge.Build(header, harness.Payload(), _ => [1, 2, 3])));
    }

    [TestMethod]
    public void Check_EcJwkWithAnRsaAlg_IsJwkWrongKind()
    {
        var harness = new DpopTestHarness();
        var header = ProofForge.Header("RS256", ProofForge.EcJwk(harness.Key));

        AssertReason(DpopProofReason.JwkWrongKind, harness.Check(ProofForge.Build(header, harness.Payload(), _ => [1, 2, 3])));
    }

    [TestMethod]
    public void Check_SignedByAnotherKeyThanTheJwk_IsBadSignature()
    {
        var harness = new DpopTestHarness();
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var header = ProofForge.Header("ES256", ProofForge.EcJwk(harness.Key));

        AssertReason(DpopProofReason.BadSignature, harness.Check(ProofForge.SignEs256(other, header, harness.Payload())));
    }

    [TestMethod]
    public void Check_PayloadTamperedAfterSigning_IsBadSignature()
    {
        var harness = new DpopTestHarness();
        var parts = harness.Proof().Split('.');
        var forged = Base64Url.Encode(Encoding.UTF8.GetBytes(harness.Payload("forged")));

        AssertReason(DpopProofReason.BadSignature, harness.Check(parts[0] + "." + forged + "." + parts[2]));
    }

    [TestMethod]
    [DataRow("{\"htm\":\"POST\",\"htu\":\"https://example.com/token\",\"iat\":IAT}")]
    [DataRow("{\"jti\":\"a\",\"htu\":\"https://example.com/token\",\"iat\":IAT}")]
    [DataRow("{\"jti\":\"a\",\"htm\":\"POST\",\"iat\":IAT}")]
    [DataRow("{\"jti\":\"a\",\"htm\":\"POST\",\"htu\":\"https://example.com/token\"}")]
    public void Check_RequiredClaimAbsent_IsClaimMissing(string payload)
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.ClaimMissing, harness.Check(harness.Proof(payload.Replace("IAT", harness.Now.ToString()))));
    }

    [TestMethod]
    [DataRow("[]")]
    [DataRow("not json")]
    [DataRow("{\"jti\":1,\"htm\":\"POST\",\"htu\":\"https://example.com/token\",\"iat\":IAT}")]
    [DataRow("{\"jti\":\"\",\"htm\":\"POST\",\"htu\":\"https://example.com/token\",\"iat\":IAT}")]
    [DataRow("{\"jti\":\"a\",\"htm\":\"POST\",\"htu\":\"https://example.com/token\",\"iat\":\"IAT\"}")]
    [DataRow("{\"jti\":\"a\",\"htm\":\"POST\",\"htu\":\"https://example.com/token\",\"iat\":1.5}")]
    [DataRow("{\"jti\":\"a\",\"htm\":\"POST\",\"htu\":\"https://example.com/token\",\"iat\":IAT,\"ath\":5}")]
    [DataRow("{\"jti\":\"a\",\"htm\":\"POST\",\"htu\":\"https://example.com/token\",\"iat\":IAT,\"nonce\":5}")]
    public void Check_ClaimOfTheWrongKindOrPayloadNotAnObject_IsClaimMalformed(string payload)
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.ClaimMalformed, harness.Check(harness.Proof(payload.Replace("IAT", harness.Now.ToString()))));
    }

    [TestMethod]
    public void Check_JtiOf257Characters_IsClaimMalformedAndOf256IsValid()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.ClaimMalformed, harness.Check(harness.Proof(harness.Payload(new string('j', 257)))));
        AssertReason(DpopProofReason.Valid, harness.Check(harness.Proof(harness.Payload(new string('j', 256)))));
    }

    [TestMethod]
    public void Check_HtmInAnotherCase_IsMethodMismatch()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.MethodMismatch, harness.Check(harness.Proof(harness.Payload(htm: "post"))));
        AssertReason(DpopProofReason.MethodMismatch, harness.Check(harness.Proof(harness.Payload(jti: "b")), method: "GET"));
    }

    [TestMethod]
    public void Check_HtuOfAnotherPathOrNotAUri_IsUriMismatch()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.UriMismatch, harness.Check(harness.Proof(harness.Payload(htu: "https://example.com/other"))));
        AssertReason(DpopProofReason.UriMismatch, harness.Check(harness.Proof(harness.Payload(jti: "b", htu: "not a uri"))));
    }

    [TestMethod]
    public void Check_QueryAndFragmentOnTheRequestAndOnHtu_AreIgnored()
    {
        var harness = new DpopTestHarness();
        var proof = harness.Proof(harness.Payload(htu: "https://EXAMPLE.com:443/token?a=1#f"));

        AssertReason(DpopProofReason.Valid, harness.Check(proof, target: "/token?client_id=x"));
    }

    [TestMethod]
    public void Check_NonceDemandedAndAbsentOrWrong_IsNonceRequired()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.NonceRequired, harness.Check(harness.Proof(), nonce: "abc"));
        AssertReason(DpopProofReason.NonceRequired, harness.Check(harness.Proof(harness.Payload(jti: "b", nonce: "xyz")), nonce: "abc"));
    }

    [TestMethod]
    public void Check_NonceDemandedAndRight_IsValid()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.Valid, harness.Check(harness.Proof(harness.Payload(nonce: "abc")), nonce: "abc"));
    }

    [TestMethod]
    public void Check_NonceClaimWhileNoncesAreOff_IsIgnored()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.Valid, harness.Check(harness.Proof(harness.Payload(nonce: "whatever"))));
    }

    [TestMethod]
    public void Check_IatOutsideTheWindow_IsTooOldOrInTheFutureAndAtItsEdgeIsValid()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.IatTooOld, harness.Check(harness.Proof(harness.Payload("a", iat: harness.Now - 301))));
        AssertReason(DpopProofReason.IatInTheFuture, harness.Check(harness.Proof(harness.Payload("b", iat: harness.Now + 301))));
        AssertReason(DpopProofReason.Valid, harness.Check(harness.Proof(harness.Payload("c", iat: harness.Now - 300))));
        AssertReason(DpopProofReason.Valid, harness.Check(harness.Proof(harness.Payload("d", iat: harness.Now + 300))));
    }

    [TestMethod]
    public void Check_ProofAgesPastTheWindowOnTheClock_IsIatTooOld()
    {
        var harness = new DpopTestHarness(new DpopProofPolicy(null, 60));
        var proof = harness.Proof();
        harness.Clock.Advance(TimeSpan.FromSeconds(61));

        AssertReason(DpopProofReason.IatTooOld, harness.Check(proof));
    }

    [TestMethod]
    public void Check_TokenPresentedAndAthAbsentOrWrong_IsAthMissingOrAthMismatch()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.AthMissing, harness.Check(harness.Proof(), token: "t0ken"));
        AssertReason(DpopProofReason.AthMismatch, harness.Check(harness.Proof(harness.Payload("b", ath: "AAAA")), token: "t0ken"));
    }

    [TestMethod]
    public void Check_TokenPresentedAndAthRight_IsValid()
    {
        var harness = new DpopTestHarness();
        var ath = Base64Url.Encode(SHA256.HashData(Encoding.ASCII.GetBytes("t0ken")));

        AssertReason(DpopProofReason.Valid, harness.Check(harness.Proof(harness.Payload(ath: ath)), token: "t0ken"));
    }

    [TestMethod]
    public void Check_AthWithNoTokenPresented_IsIgnored()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.Valid, harness.Check(harness.Proof(harness.Payload(ath: "AAAA"))));
    }

    [TestMethod]
    public void Check_SameProofTwice_SecondIsJtiReplayed()
    {
        var harness = new DpopTestHarness();
        var proof = harness.Proof();

        AssertReason(DpopProofReason.Valid, harness.Check(proof));
        AssertReason(DpopProofReason.JtiReplayed, harness.Check(proof));
    }

    [TestMethod]
    public void Check_ProofRefusedByAnEarlierCheck_DoesNotBurnItsJti()
    {
        var harness = new DpopTestHarness();

        AssertReason(DpopProofReason.AthMissing, harness.Check(harness.Proof(), token: "t0ken"));
        AssertReason(DpopProofReason.Valid, harness.Check(harness.Proof()));
        Assert.AreEqual(1, harness.Replay.Count);
    }

    [TestMethod]
    public void Check_ReplaySetAtItsCapacity_IsReplaySetFull()
    {
        var harness = new DpopTestHarness(capacity: 1);

        AssertReason(DpopProofReason.Valid, harness.Check(harness.Proof(harness.Payload("a"))));
        AssertReason(DpopProofReason.ReplaySetFull, harness.Check(harness.Proof(harness.Payload("b"))));
    }

    [TestMethod]
    public void Reset_ClearingTheReplaySet_AcceptsAReusedJtiAgain()
    {
        var harness = new DpopTestHarness();
        var proof = harness.Proof();
        harness.Check(proof);

        harness.Replay.Clear();

        AssertReason(DpopProofReason.Valid, harness.Check(proof));
    }

    [TestMethod]
    public void Check_RemembersOnlyTheHashOfTheJti()
    {
        var harness = new DpopTestHarness();

        harness.Check(harness.Proof(harness.Payload("secret-jti")));

        Assert.AreEqual(1, harness.Replay.Count);
        Assert.AreEqual(DpopReplayOutcome.AlreadySeen, harness.Replay.TryRemember("secret-jti", harness.Clock.GetUtcNow().AddMinutes(1), harness.Clock.GetUtcNow()));
    }
}

