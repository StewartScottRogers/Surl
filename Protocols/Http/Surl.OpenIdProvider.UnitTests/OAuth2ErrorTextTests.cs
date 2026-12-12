namespace Surl.OpenIdProvider;

[TestClass]
public sealed class OAuth2ErrorTextTests
{
    [TestMethod]
    [DataRow(OAuth2Error.InvalidRequest, "invalid_request")]
    [DataRow(OAuth2Error.InvalidClient, "invalid_client")]
    [DataRow(OAuth2Error.UnsupportedGrantType, "unsupported_grant_type")]
    [DataRow(OAuth2Error.InvalidScope, "invalid_scope")]
    [DataRow(OAuth2Error.InvalidGrant, "invalid_grant")]
    [DataRow(OAuth2Error.AccessDenied, "access_denied")]
    [DataRow(OAuth2Error.UnsupportedResponseType, "unsupported_response_type")]
    [DataRow(OAuth2Error.AuthorizationPending, "authorization_pending")]
    [DataRow(OAuth2Error.SlowDown, "slow_down")]
    [DataRow(OAuth2Error.ExpiredToken, "expired_token")]
    [DataRow(OAuth2Error.InvalidDpopProof, "invalid_dpop_proof")]
    [DataRow(OAuth2Error.UseDpopNonce, "use_dpop_nonce")]
    public void Code_EachError_IsTheRfc6749Section52Code(OAuth2Error error, string expected)
    {
        Assert.AreEqual(expected, OAuth2ErrorText.Code(error));
    }

    [TestMethod]
    [DataRow(OAuth2Error.InvalidRequest)]
    [DataRow(OAuth2Error.InvalidClient)]
    [DataRow(OAuth2Error.UnsupportedGrantType)]
    [DataRow(OAuth2Error.InvalidScope)]
    [DataRow(OAuth2Error.InvalidGrant)]
    [DataRow(OAuth2Error.AccessDenied)]
    [DataRow(OAuth2Error.UnsupportedResponseType)]
    [DataRow(OAuth2Error.AuthorizationPending)]
    [DataRow(OAuth2Error.SlowDown)]
    [DataRow(OAuth2Error.ExpiredToken)]
    [DataRow(OAuth2Error.InvalidDpopProof)]
    [DataRow(OAuth2Error.UseDpopNonce)]
    public void Description_EachError_IsFixedTextThatNamesNoPartOfTheRequest(OAuth2Error error)
    {
        var description = OAuth2ErrorText.Description(error);

        Assert.IsNotEmpty(description);
        Assert.DoesNotContain("\"", description);
    }

    [TestMethod]
    public void CodeAndDescription_ValueOutsideTheEnum_AreTheInvalidScopeOnes()
    {
        var undefined = (OAuth2Error)99;

        Assert.AreEqual("invalid_scope", OAuth2ErrorText.Code(undefined));
        Assert.AreEqual(OAuth2ErrorText.Description(OAuth2Error.InvalidScope), OAuth2ErrorText.Description(undefined));
    }
}
