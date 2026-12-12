namespace Surl.PrivacyPass.UnitTests;

/// <summary>Token type 1 against RFC 9578 Appendix A.1, byte for byte, and its refusals.</summary>
[TestClass]
public sealed class VoprfTokenTests
{
    private static byte[] Hex(string text) => Convert.FromHexString(text);

    private static VoprfIssuerKey KeyOf(VoprfRfcVector vector)
    {
        Assert.IsTrue(VoprfIssuerKey.TryFromSecretKey(Hex(vector.SecretKey), out var key));

        return key!;
    }

    private static TokenChallenge ChallengeOf(VoprfRfcVector vector)
    {
        Assert.IsTrue(TokenChallenge.TryParse(Hex(vector.TokenChallenge), out var challenge));

        return challenge!;
    }

    [TestMethod]
    public void Vectors_AreFive()
    {
        Assert.HasCount(5, VoprfRfcVectors.All);
    }

    [TestMethod]
    public void IssuerKey_FromTheVectorSecret_HasTheVectorPublicKeyAndATruncatedIdTheRequestCarries()
    {
        foreach (var vector in VoprfRfcVectors.All)
        {
            var key = KeyOf(vector);

            CollectionAssert.AreEqual(Hex(vector.PublicKey), key.PublicKey.EncodedKey.ToArray());
            Assert.AreEqual(Hex(vector.TokenRequest)[2], key.PublicKey.TruncatedKeyId);
            CollectionAssert.AreEqual(Hex(vector.Token)[(2 + 64)..(2 + 96)], key.PublicKey.KeyId.ToArray());
        }
    }

    [TestMethod]
    public void BeginVoprfIssuance_WithTheVectorNonceAndBlind_WritesTheVectorTokenRequest()
    {
        foreach (var vector in VoprfRfcVectors.All)
        {
            var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(1, "test"));

            var pending = requester.BeginVoprfIssuance(ChallengeOf(vector), KeyOf(vector).PublicKey, Hex(vector.Nonce), Hex(vector.Blind));

            CollectionAssert.AreEqual(Hex(vector.TokenRequest), pending.Request.Encode());
        }
    }

    [TestMethod]
    public void TryFinishVoprfIssuance_WithTheVectorResponse_WritesTheVectorToken()
    {
        foreach (var vector in VoprfRfcVectors.All)
        {
            var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(1, "test"));
            var pending = requester.BeginVoprfIssuance(ChallengeOf(vector), KeyOf(vector).PublicKey, Hex(vector.Nonce), Hex(vector.Blind));

            var finished = requester.TryFinishVoprfIssuance(pending, Hex(vector.TokenResponse), out var token);

            Assert.IsTrue(finished);
            CollectionAssert.AreEqual(Hex(vector.Token), token!.Encode());
        }
    }

    [TestMethod]
    public void Issue_TheVectorRequest_EvaluatesToTheVectorElementAndAProofTheClientAccepts()
    {
        foreach (var vector in VoprfRfcVectors.All)
        {
            var key = KeyOf(vector);
            var issuer = new VoprfTokenIssuer(key, new SeededPrivacyPassRandom(3, "proof"));
            var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(1, "test"));
            var pending = requester.BeginVoprfIssuance(ChallengeOf(vector), key.PublicKey, Hex(vector.Nonce), Hex(vector.Blind));

            var fault = issuer.Issue(Hex(vector.TokenRequest), out var response);

            Assert.AreEqual(IssuanceFault.None, fault);
            Assert.HasCount(VoprfTokenFormat.TokenResponseLength, response);
            CollectionAssert.AreEqual(Hex(vector.TokenResponse)[..VoprfTokenFormat.ElementLength], response[..VoprfTokenFormat.ElementLength]);
            Assert.IsTrue(requester.TryFinishVoprfIssuance(pending, response, out var token));
            CollectionAssert.AreEqual(Hex(vector.Token), token!.Encode());
        }
    }

    [TestMethod]
    public void Check_TheVectorToken_IsAccepted()
    {
        foreach (var vector in VoprfRfcVectors.All)
        {
            var result = new VoprfTokenChecker(KeyOf(vector)).Check(Hex(vector.Token), ChallengeOf(vector));

            Assert.AreEqual(TokenCheckResult.Accepted, result);
        }
    }

    [TestMethod]
    public void Check_RefusesInTheOrderOfTheChecks()
    {
        var vector = VoprfRfcVectors.All[0];
        var checker = new VoprfTokenChecker(KeyOf(vector));
        var challenge = ChallengeOf(vector);
        var token = Hex(vector.Token);

        Assert.AreEqual(TokenCheckResult.Malformed, checker.Check(token[..^1], challenge));
        Assert.AreEqual(TokenCheckResult.WrongType, checker.Check([.. token[..1], 2, .. token[2..]], challenge));
        Assert.AreEqual(TokenCheckResult.UnknownKey, checker.Check([.. token[..66], 0, .. token[67..]], challenge));
        Assert.AreEqual(TokenCheckResult.WrongChallenge, checker.Check(Hex(vector.Token), ChallengeOf(VoprfRfcVectors.All[1])));
        Assert.AreEqual(TokenCheckResult.BadSignature, checker.Check([.. token[..^1], (byte)(token[^1] ^ 1)], challenge));
    }

    [TestMethod]
    public void Check_ANullChallenge_Throws()
    {
        var checker = new VoprfTokenChecker(KeyOf(VoprfRfcVectors.All[0]));

        Assert.ThrowsExactly<ArgumentNullException>(() => checker.Check([], null!));
    }

    [TestMethod]
    public void Issue_RefusesWithTheNamedFault()
    {
        var vector = VoprfRfcVectors.All[0];
        var issuer = new VoprfTokenIssuer(KeyOf(vector), new SeededPrivacyPassRandom(3, "proof"));
        var request = Hex(vector.TokenRequest);

        Assert.AreEqual(IssuanceFault.TruncatedRequest, issuer.Issue(request[..^1], out var empty));
        Assert.IsEmpty(empty);
        Assert.AreEqual(IssuanceFault.UnsupportedType, issuer.Issue([0, 2, .. request[2..]], out _));
        Assert.AreEqual(IssuanceFault.UnknownKeyId, issuer.Issue([.. request[..2], (byte)(request[2] ^ 1), .. request[3..]], out _));
        Assert.AreEqual(IssuanceFault.BlindedMessageOutOfRange, issuer.Issue([.. request[..3], 4, .. new byte[48]], out _));
    }

    [TestMethod]
    public void Constructors_RefuseNull()
    {
        var key = KeyOf(VoprfRfcVectors.All[0]);

        Assert.ThrowsExactly<ArgumentNullException>(() => new VoprfTokenIssuer(null!, new SeededPrivacyPassRandom(1, "a")));
        Assert.ThrowsExactly<ArgumentNullException>(() => new VoprfTokenIssuer(key, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new VoprfTokenChecker(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => VoprfIssuerKey.Create(null!));
    }

    [TestMethod]
    public void IssuerKey_CreateFromASeededSource_RepeatsAndHasATokenKey()
    {
        var first = VoprfIssuerKey.Create(new SeededPrivacyPassRandom(7, SeededPrivacyPassRandom.KeyLabel));
        var second = VoprfIssuerKey.Create(new SeededPrivacyPassRandom(7, SeededPrivacyPassRandom.KeyLabel));

        CollectionAssert.AreEqual(first.PublicKey.EncodedKey.ToArray(), second.PublicKey.EncodedKey.ToArray());
        Assert.AreEqual(first.PublicKey.EncodeBase64Url(), second.PublicKey.EncodeBase64Url());
        Assert.IsFalse(VoprfIssuerKey.TryFromSecretKey(new byte[48], out var none));
        Assert.IsNull(none);
    }

    [TestMethod]
    public void TokenKey_TryDecode_JudgesLengthAndPrefix()
    {
        var encoded = Hex(VoprfRfcVectors.All[0].PublicKey);

        Assert.IsTrue(VoprfTokenKey.TryDecode(encoded, out var key));
        CollectionAssert.AreEqual(encoded, key!.EncodedKey.ToArray());
        Assert.IsFalse(VoprfTokenKey.TryDecode(encoded[..48], out var shortKey));
        Assert.IsNull(shortKey);
        Assert.IsFalse(VoprfTokenKey.TryDecode([4, .. encoded[1..]], out _));
    }

    [TestMethod]
    public void WholeFlow_WithRandomBlindAndNonce_IssuesATokenTheCheckerAccepts()
    {
        var key = VoprfIssuerKey.Create(new SeededPrivacyPassRandom(9, SeededPrivacyPassRandom.KeyLabel));
        var issuer = new VoprfTokenIssuer(key, new SeededPrivacyPassRandom(9, "proof"));
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(9, "client"));
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(VoprfTokenFormat.TokenType, "issuer.example", "/a", "origin.example", out var challenge));

        var pending = requester.BeginVoprfIssuance(challenge!, key.PublicKey);
        Assert.AreEqual(IssuanceFault.None, issuer.Issue(pending.Request.Encode(), out var response));
        Assert.IsTrue(requester.TryFinishVoprfIssuance(pending, response, out var token));

        Assert.AreEqual(TokenCheckResult.Accepted, new VoprfTokenChecker(key).Check(token!.Encode(), challenge!));
        StringAssert.StartsWith(PrivateTokenHeaders.FormatAuthorization(token), "PrivateToken token=\"");
        Assert.IsTrue(PrivateTokenHeaders.TryReadAuthorization(PrivateTokenHeaders.FormatAuthorization(token), out var read));
        CollectionAssert.AreEqual(token.Encode(), read);
    }

    [TestMethod]
    public void TryFinishVoprfIssuance_RefusesAShortResponseAndAProofForAnotherKey()
    {
        var vector = VoprfRfcVectors.All[0];
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(1, "test"));
        var pending = requester.BeginVoprfIssuance(ChallengeOf(vector), KeyOf(vector).PublicKey, Hex(vector.Nonce), Hex(vector.Blind));
        var response = Hex(vector.TokenResponse);

        Assert.IsFalse(requester.TryFinishVoprfIssuance(pending, response[..^1], out var none));
        Assert.IsNull(none);
        Assert.IsFalse(requester.TryFinishVoprfIssuance(pending, [.. response[..^1], (byte)(response[^1] ^ 1)], out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => requester.TryFinishVoprfIssuance(null!, response, out _));
    }

    [TestMethod]
    public void BeginVoprfIssuance_RefusesWhatItCannotUse()
    {
        var vector = VoprfRfcVectors.All[0];
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(1, "test"));
        var key = KeyOf(vector).PublicKey;
        var type2 = new TokenChallenge(2, "issuer.example", new byte[32], "o.example");

        Assert.ThrowsExactly<ArgumentException>(() => requester.BeginVoprfIssuance(type2, key, Hex(vector.Nonce), null));
        Assert.ThrowsExactly<ArgumentException>(() => requester.BeginVoprfIssuance(ChallengeOf(vector), key, new byte[5], null));
        Assert.ThrowsExactly<ArgumentException>(() => requester.BeginVoprfIssuance(ChallengeOf(vector), key, Hex(vector.Nonce), new byte[48]));
        Assert.ThrowsExactly<ArgumentNullException>(() => requester.BeginVoprfIssuance(null!, key, Hex(vector.Nonce), null));
        Assert.ThrowsExactly<ArgumentNullException>(() => requester.BeginVoprfIssuance(ChallengeOf(vector), null!, Hex(vector.Nonce), null));
    }

    [TestMethod]
    public void Formats_RefuseWrongLengthsAndReadWhatTheyWrite()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new VoprfTokenRequest(1, new byte[3]));
        Assert.ThrowsExactly<ArgumentException>(() => VoprfToken.Create(new byte[32], new byte[32], new byte[32], new byte[3]));
        Assert.IsFalse(VoprfTokenResponse.TryParse(new byte[3], out var none));
        Assert.IsNull(none);
        Assert.IsTrue(VoprfTokenResponse.TryParse(Hex(VoprfRfcVectors.All[0].TokenResponse), out var response));
        Assert.HasCount(VoprfTokenFormat.ElementLength, response!.EvaluatedElement.ToArray());
        Assert.HasCount(2 * VoprfTokenFormat.ScalarLength, response.Proof.ToArray());
        Assert.HasCount(VoprfTokenFormat.TokenResponseLength, response.Encode());
        Assert.IsTrue(VoprfToken.TryParse(Hex(VoprfRfcVectors.All[0].Token), out var token));
        Assert.AreEqual(1, token!.TokenType);
        Assert.AreEqual(IssuanceFault.TruncatedRequest, VoprfTokenRequest.TryParse(new byte[3], out _));
    }

    [TestMethod]
    public void Directory_WritesBothTypesAndReadsThemBack()
    {
        var voprf = KeyOf(VoprfRfcVectors.All[0]).PublicKey;

        var json = IssuerDirectory.Write("/request", [], [voprf]);

        Assert.IsTrue(IssuerDirectory.TryRead(json, out var directory));
        Assert.AreEqual(1, directory!.TokenKeys.Single().TokenType);
        CollectionAssert.AreEqual(voprf.EncodedKey.ToArray(), directory.TokenKeys.Single().TokenKey);
        Assert.ThrowsExactly<ArgumentNullException>(() => IssuerDirectory.Write("/r", [], null!));
    }

    [TestMethod]
    public void ChallengeHeader_OfAType1Challenge_CarriesTheChallengeAndTheKey()
    {
        var vector = VoprfRfcVectors.All[0];
        var key = KeyOf(vector).PublicKey;

        var field = PrivateTokenHeaders.FormatChallenge(ChallengeOf(vector), key);
        var read = PrivateTokenHeaders.ReadChallenges(field).Single();

        CollectionAssert.AreEqual(Hex(vector.TokenChallenge), read.ChallengeBytes);
        CollectionAssert.AreEqual(key.EncodedKey.ToArray(), read.TokenKey);
        Assert.ThrowsExactly<ArgumentNullException>(() => PrivateTokenHeaders.FormatChallenge(null!, key));
        Assert.ThrowsExactly<ArgumentNullException>(() => PrivateTokenHeaders.FormatChallenge(ChallengeOf(vector), (VoprfTokenKey)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PrivateTokenHeaders.FormatAuthorization((VoprfToken)null!));
    }
}
