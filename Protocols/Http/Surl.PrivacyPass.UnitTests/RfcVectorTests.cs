using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class RfcVectorTests
{
    private static byte[] Hex(string hex) => Convert.FromHexString(hex);

    [TestMethod]
    public void Rfc9577AppendixA1_EveryChallengeStructureVector_GivesTheAuthenticatorInput()
    {
        Assert.AreEqual(5, RfcVectors.ChallengeStructureVectors.Count);
        foreach (var vector in RfcVectors.ChallengeStructureVectors)
        {
            var challenge = new TokenChallenge(2, Encoding.ASCII.GetString(Hex(vector.IssuerNameHex)), Hex(vector.RedemptionContextHex), Encoding.ASCII.GetString(Hex(vector.OriginInfoHex)));
            var input = Token.Create(Hex(vector.NonceHex), challenge.ComputeDigest(), Hex(vector.TokenKeyIdHex), new byte[256]).AuthenticatorInput.ToArray();

            CollectionAssert.AreEqual(Hex(vector.TokenAuthenticatorInputHex), input);
            Assert.IsTrue(TokenChallenge.TryParse(challenge.Encode(), out var parsed));
            CollectionAssert.AreEqual(challenge.Encode(), parsed!.Encode());
        }
    }

    [TestMethod]
    public void Rfc9578AppendixA2_TheKeyEncodesToThePublishedBytesAndItsIdIsInTheToken()
    {
        foreach (var vector in RfcVectors.IssuanceVectors)
        {
            Assert.IsTrue(TokenKey.TryDecode(Hex(vector.PublicKeyHex), out var key));

            CollectionAssert.AreEqual(Hex(vector.PublicKeyHex), key!.Encode());
            CollectionAssert.AreEqual(SHA256.HashData(Hex(vector.PublicKeyHex)), key.KeyId.ToArray());
            CollectionAssert.AreEqual(Hex(vector.TokenHex)[66..98], key.KeyId.ToArray());
            Assert.AreEqual(Hex(vector.TokenRequestHex)[2], key.TruncatedKeyId);
            Assert.AreEqual(Convert.ToBase64String(Hex(vector.PublicKeyHex)).Replace('+', '-').Replace('/', '_'), key.EncodeBase64Url());
        }
    }

    [TestMethod]
    public void Rfc9578AppendixA2_EveryVector_RequestResponseAndTokenMatchByteForByte()
    {
        Assert.AreEqual(5, RfcVectors.IssuanceVectors.Count);
        var issuer = new TokenIssuer(TestKeys.Rfc);
        foreach (var vector in RfcVectors.IssuanceVectors)
        {
            Assert.IsTrue(TokenChallenge.TryParse(Hex(vector.TokenChallengeHex), out var challenge));
            CollectionAssert.AreEqual(Hex(vector.TokenChallengeHex), challenge!.Encode());
            var n = issuer.TokenKey.PublicKey.Modulus;
            var blindingInverse = ModInverse(new BigInteger(Hex(vector.BlindHex), isUnsigned: true, isBigEndian: true), n);

            var pending = new PrivacyPassTokenRequester(new CryptographicPrivacyPassRandom()).BeginIssuance(challenge, issuer.TokenKey, Hex(vector.NonceHex), Hex(vector.SaltHex), blindingInverse);

            CollectionAssert.AreEqual(Hex(vector.TokenRequestHex), pending.Request.Encode());
            Assert.AreEqual(IssuanceFault.None, issuer.Issue(Hex(vector.TokenRequestHex), out var response));
            CollectionAssert.AreEqual(Hex(vector.TokenResponseHex), response);
            Assert.IsTrue(new PrivacyPassTokenRequester(new CryptographicPrivacyPassRandom()).TryFinishIssuance(pending, response, out var token));
            CollectionAssert.AreEqual(Hex(vector.TokenHex), token!.Encode());
            Assert.AreEqual(TokenCheckResult.Accepted, new PrivacyPassTokenChecker([issuer.TokenKey]).Check(Hex(vector.TokenHex), challenge));
        }
    }

    [TestMethod]
    public void Rfc9577AppendixA2_TheChallengeHeaderIsWrittenByteForByte()
    {
        var vector = RfcVectors.HeaderVectors[0];
        Assert.IsTrue(TokenChallenge.TryParse(Hex(vector.Challenges[0].TokenChallengeHex), out var challenge));
        Assert.IsTrue(TokenKey.TryDecode(Hex(vector.Challenges[0].TokenKeyHex), out var key));
        var rfcPrefix = vector.WwwAuthenticate[..vector.WwwAuthenticate.IndexOf(",unknownChallengeAttribute", StringComparison.Ordinal)];

        Assert.AreEqual(rfcPrefix, PrivateTokenHeaders.FormatChallenge(challenge!, key!));
        Assert.AreEqual(rfcPrefix + ", max-age=\"10\"", PrivateTokenHeaders.FormatChallenge(challenge!, key!, 10));
    }

    [TestMethod]
    public void Rfc9577AppendixA2_EveryHeaderVector_IsReadIntoItsChallenges()
    {
        Assert.AreEqual(3, RfcVectors.HeaderVectors.Count);
        foreach (var vector in RfcVectors.HeaderVectors)
        {
            var read = PrivateTokenHeaders.ReadChallenges(vector.WwwAuthenticate);

            Assert.AreEqual(vector.Challenges.Count, read.Count);
            for (var i = 0; i < read.Count; i++)
            {
                var expected = vector.Challenges[i];
                CollectionAssert.AreEqual(Hex(expected.TokenChallengeHex), read[i].ChallengeBytes);
                CollectionAssert.AreEqual(Hex(expected.TokenKeyHex), read[i].TokenKey);
                Assert.AreEqual(expected.MaxAge.Length == 0 ? null : int.Parse(expected.MaxAge, System.Globalization.CultureInfo.InvariantCulture), read[i].MaxAgeSeconds);
            }
        }
    }

    [TestMethod]
    public void Rfc9578AppendixA2_TheTokenIsWrittenAsAnAuthorizationValueAndReadBack()
    {
        var tokenBytes = Hex(RfcVectors.IssuanceVectors[0].TokenHex);
        Assert.IsTrue(Token.TryParse(tokenBytes, out var token));

        var field = PrivateTokenHeaders.FormatAuthorization(token!);

        Assert.IsTrue(PrivateTokenHeaders.TryReadAuthorization(field, out var read));
        CollectionAssert.AreEqual(tokenBytes, read);
    }

    private static BigInteger ModInverse(BigInteger value, BigInteger modulus)
    {
        BigInteger a = value, m = modulus, x0 = 0, x1 = 1;
        while (a > 1)
        {
            var q = a / m;
            (a, m) = (m, a % m);
            (x0, x1) = (x1 - (q * x0), x0);
        }

        return x1 < 0 ? x1 + modulus : x1;
    }
}
