namespace Surl.OpenIdProvider;

[TestClass]
public sealed class OAuth2ErrorTextTests
{
    [TestMethod]
    [DataRow(OAuth2Error.InvalidRequest, "invalid_request")]
    [DataRow(OAuth2Error.InvalidClient, "invalid_client")]
    [DataRow(OAuth2Error.UnsupportedGrantType, "unsupported_grant_type")]
    [DataRow(OAuth2Error.InvalidScope, "invalid_scope")]
    public void Code_EachError_IsTheRfc6749Section52Code(OAuth2Error error, string expected)
    {
        Assert.AreEqual(expected, OAuth2ErrorText.Code(error));
    }

    [TestMethod]
    [DataRow(OAuth2Error.InvalidRequest)]
    [DataRow(OAuth2Error.InvalidClient)]
    [DataRow(OAuth2Error.UnsupportedGrantType)]
    [DataRow(OAuth2Error.InvalidScope)]
    public void Description_EachError_IsFixedTextThatNamesNoPartOfTheRequest(OAuth2Error error)
    {
        var description = OAuth2ErrorText.Description(error);

        Assert.IsNotEmpty(description);
        Assert.DoesNotContain("\"", description);
    }
}