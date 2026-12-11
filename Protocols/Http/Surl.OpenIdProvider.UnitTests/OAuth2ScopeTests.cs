namespace Surl.OpenIdProvider;

[TestClass]
public sealed class OAuth2ScopeTests
{
    [TestMethod]
    [DataRow("read", true)]
    [DataRow("read write:all", true)]
    [DataRow("", false)]
    [DataRow("read  write", false)]
    [DataRow("a\"b", false)]
    [DataRow("a\\b", false)]
    public void IsValid_Scope_FollowsRfc6749Section33(string scope, bool expected)
    {
        Assert.AreEqual(expected, OAuth2Scope.IsValid(scope));
    }

    [TestMethod]
    public void IsValid_SeventeenTokens_IsRefused()
    {
        Assert.IsTrue(OAuth2Scope.IsValid(string.Join(' ', Enumerable.Range(1, 16))));
        Assert.IsFalse(OAuth2Scope.IsValid(string.Join(' ', Enumerable.Range(1, 17))));
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow("openid", true)]
    [DataRow("profile openid email", true)]
    [DataRow("openidx", false)]
    public void IncludesOpenId_Scope_IsTrueOnlyForTheWholeToken(string? scope, bool expected)
    {
        Assert.AreEqual(expected, OAuth2Scope.IncludesOpenId(scope));
    }
}
