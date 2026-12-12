namespace Surl.Protocol.Http;

[TestClass]
public sealed class PrivacyPassIssuerEndpointTests
{
    [TestMethod]
    public void Constructor_DefaultPath_IsTheAdr0224Path()
    {
        var endpoint = new PrivacyPassIssuerEndpoint(PrivacyPassTestKeys.Issuer());

        Assert.AreEqual("/privacy-pass/token-request", endpoint.RequestPath);
        Assert.IsTrue(endpoint.ClaimsRequestPath("/privacy-pass/token-request"));
        Assert.IsFalse(endpoint.ClaimsRequestPath("/privacy-pass/token-request/"));
        Assert.IsTrue(PrivacyPassIssuerEndpoint.ClaimsDirectory("/.well-known/private-token-issuer-directory"));
        Assert.IsFalse(PrivacyPassIssuerEndpoint.ClaimsDirectory("/.well-known/private-token-issuer-directory/"));
    }

    [TestMethod]
    public void Constructor_AChosenPath_IsAdvertisedInTheDirectory()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint("/issue");

        StringAssert.Contains(System.Text.Encoding.UTF8.GetString(endpoint.DirectoryBytes), "\"issuer-request-uri\":\"/issue\"");
    }

    [TestMethod]
    [DataRow("issue")]
    [DataRow("/a?b=1")]
    [DataRow("/a#b")]
    [DataRow("/a/../b")]
    [DataRow("/a b")]
    [DataRow("/a\\b")]
    [DataRow("/.well-known/private-token-issuer-directory")]
    public void Constructor_APathThatIsNotAPlainAbsolutePathOrIsTheDirectorys_IsRefused(string path)
    {
        Assert.Throws<ArgumentException>(() => new PrivacyPassIssuerEndpoint(PrivacyPassTestKeys.Issuer(), path));
    }

    [TestMethod]
    public void Constructor_NullArguments_AreRefused()
    {
        Assert.Throws<ArgumentNullException>(() => new PrivacyPassIssuerEndpoint(null!));
        Assert.Throws<ArgumentNullException>(() => new PrivacyPassIssuerEndpoint(PrivacyPassTestKeys.Issuer(), null!));
    }
}
