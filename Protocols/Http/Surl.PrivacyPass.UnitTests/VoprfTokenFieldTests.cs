namespace Surl.PrivacyPass;

/// <summary>The fields of a type 1 token and the lengths <see cref="VoprfToken.Create"/> insists on (RFC 9578 section 5.2; BL-2812).</summary>
[TestClass]
public sealed class VoprfTokenFieldTests
{
    private static byte[] Filled(int length, byte value) => Enumerable.Repeat(value, length).ToArray();

    [TestMethod]
    public void Create_EachField_IsReadBackFromItsOwnPlace()
    {
        var token = VoprfToken.Create(Filled(32, 1), Filled(32, 2), Filled(32, 3), Filled(48, 4));

        Assert.AreEqual(VoprfTokenFormat.TokenType, token.TokenType);
        CollectionAssert.AreEqual(Filled(32, 1), token.Nonce.ToArray());
        CollectionAssert.AreEqual(Filled(32, 2), token.ChallengeDigest.ToArray());
        CollectionAssert.AreEqual(Filled(32, 3), token.TokenKeyId.ToArray());
        CollectionAssert.AreEqual(Filled(48, 4), token.Authenticator.ToArray());
        Assert.HasCount(VoprfTokenFormat.AuthenticatorInputLength, token.AuthenticatorInput.ToArray());
    }

    [TestMethod]
    [DataRow(31, 32, 32, 48)]
    [DataRow(32, 31, 32, 48)]
    [DataRow(32, 32, 31, 48)]
    [DataRow(32, 32, 32, 47)]
    public void Create_AFieldOfTheWrongLength_IsRefused(int nonce, int digest, int keyId, int authenticator) =>
        Assert.ThrowsExactly<ArgumentException>(() => VoprfToken.Create(Filled(nonce, 1), Filled(digest, 2), Filled(keyId, 3), Filled(authenticator, 4)));
}
