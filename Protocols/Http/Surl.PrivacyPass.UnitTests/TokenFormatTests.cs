namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class TokenFormatTests
{
    private static byte[] Filled(int length, byte value) => Enumerable.Repeat(value, length).ToArray();

    [TestMethod]
    public void Token_ALayoutWrittenByHand_IsTheRfc9577Structure()
    {
        var token = Token.Create(Filled(32, 1), Filled(32, 2), Filled(32, 3), Filled(256, 4));

        var expected = new List<byte> { 0, 2 };
        expected.AddRange(Filled(32, 1));
        expected.AddRange(Filled(32, 2));
        expected.AddRange(Filled(32, 3));
        expected.AddRange(Filled(256, 4));
        CollectionAssert.AreEqual(expected, token.Encode());
        Assert.AreEqual(354, token.Encode().Length);
        Assert.AreEqual((ushort)2, token.TokenType);
        CollectionAssert.AreEqual(Filled(32, 1), token.Nonce.ToArray());
        CollectionAssert.AreEqual(Filled(32, 2), token.ChallengeDigest.ToArray());
        CollectionAssert.AreEqual(Filled(32, 3), token.TokenKeyId.ToArray());
        CollectionAssert.AreEqual(Filled(256, 4), token.Authenticator.ToArray());
        CollectionAssert.AreEqual(expected.Take(98).ToArray(), token.AuthenticatorInput.ToArray());
    }

    [TestMethod]
    public void Token_AFieldOfTheWrongLength_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Token.Create(Filled(31, 1), Filled(32, 2), Filled(32, 3), Filled(256, 4)));
        Assert.ThrowsExactly<ArgumentException>(() => Token.Create(Filled(32, 1), Filled(31, 2), Filled(32, 3), Filled(256, 4)));
        Assert.ThrowsExactly<ArgumentException>(() => Token.Create(Filled(32, 1), Filled(32, 2), Filled(31, 3), Filled(256, 4)));
        Assert.ThrowsExactly<ArgumentException>(() => Token.Create(Filled(32, 1), Filled(32, 2), Filled(32, 3), Filled(255, 4)));
    }

    [TestMethod]
    public void Token_TryParse_AcceptsOnly354Bytes()
    {
        Assert.IsTrue(Token.TryParse(Filled(354, 9), out var token));
        Assert.AreEqual((ushort)0x0909, token!.TokenType);
        Assert.IsFalse(Token.TryParse(Filled(353, 9), out var none));
        Assert.IsNull(none);
        Assert.IsFalse(Token.TryParse(Filled(355, 9), out _));
    }

    [TestMethod]
    public void TokenRequest_ALayoutWrittenByHand_RoundTrips()
    {
        var request = new TokenRequest(0xAB, Filled(256, 7));

        var expected = new List<byte> { 0, 2, 0xAB };
        expected.AddRange(Filled(256, 7));
        CollectionAssert.AreEqual(expected, request.Encode());
        Assert.AreEqual(IssuanceFault.None, TokenRequest.TryParse(expected.ToArray(), out var parsed));
        Assert.AreEqual((byte)0xAB, parsed!.TruncatedTokenKeyId);
        CollectionAssert.AreEqual(Filled(256, 7), parsed.BlindedMessage.ToArray());
    }

    [TestMethod]
    public void TokenRequest_TryParse_ReportsTheFault()
    {
        var wrongType = new TokenRequest(1, Filled(256, 1)).Encode();
        wrongType[1] = 1;

        Assert.AreEqual(IssuanceFault.TruncatedRequest, TokenRequest.TryParse(Filled(258, 0), out var none));
        Assert.IsNull(none);
        Assert.AreEqual(IssuanceFault.TruncatedRequest, TokenRequest.TryParse(Filled(260, 0), out _));
        Assert.AreEqual(IssuanceFault.UnsupportedType, TokenRequest.TryParse(wrongType, out _));
        Assert.ThrowsExactly<ArgumentException>(() => new TokenRequest(1, Filled(255, 1)));
    }

    [TestMethod]
    public void TokenResponse_Is256BytesAndNothingElse()
    {
        Assert.IsTrue(TokenResponse.TryParse(Filled(256, 5), out var response));
        CollectionAssert.AreEqual(Filled(256, 5), response!.Encode());
        CollectionAssert.AreEqual(Filled(256, 5), response.BlindSignature.ToArray());
        Assert.IsFalse(TokenResponse.TryParse(Filled(255, 5), out var none));
        Assert.IsNull(none);
    }
}
