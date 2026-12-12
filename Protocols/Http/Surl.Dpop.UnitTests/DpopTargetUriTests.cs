namespace Surl.Dpop.UnitTests;

[TestClass]
public class DpopTargetUriTests
{
    [TestMethod]
    [DataRow("https://Example.COM/a", "https", "example.com", "/a")]
    [DataRow("HTTPS://example.com/a", "https", "example.com", "/a")]
    [DataRow("https://example.com:443/a", "https", "example.com", "/a?x=1#frag")]
    [DataRow("https://example.com/a?x=1#frag", "https", "example.com", "/a")]
    [DataRow("http://example.com:80/a", "http", "example.com", "/a")]
    [DataRow("http://example.com/a", "http", "example.com:80", "/a")]
    [DataRow("https://example.com:/a", "https", "example.com", "/a")]
    [DataRow("http://example.com:8080/a", "http", "example.com:8080", "/a")]
    [DataRow("https://example.com:80/a", "https", "example.com:80", "/a")]
    [DataRow("http://example.com:443/a", "http", "example.com:443", "/a")]
    [DataRow("ftp://example.com:21/a", "ftp", "example.com:21", "/a")]
    [DataRow("https://example.com/a%2D%2e%5f%7e", "https", "example.com", "/a-._~")]
    [DataRow("https://example.com:8443/a", "https", "example.com:8443", "/a")]
    [DataRow("https://[::1]:443/a", "https", "[::1]", "/a")]
    [DataRow("https://[::1]/a", "https", "[::1]", "/a")]
    [DataRow("https://example.com", "https", "example.com", "/")]
    [DataRow("https://example.com/", "https", "example.com", "")]
    [DataRow("https://example.com?q=1", "https", "example.com", "/")]
    [DataRow("https://example.com/a%7Eb", "https", "example.com", "/a~b")]
    [DataRow("https://example.com/a%41", "https", "example.com", "/aA")]
    [DataRow("https://example.com/a%2fb", "https", "example.com", "/a%2Fb")]
    [DataRow("https://example.com/a/./b/../c", "https", "example.com", "/a/c")]
    [DataRow("https://example.com/a/b/..", "https", "example.com", "/a/")]
    [DataRow("https://example.com/a/b/.", "https", "example.com", "/a/b/")]
    [DataRow("https://example.com/../a", "https", "example.com", "/a")]
    [DataRow("https://example.com/a/%2E%2e/b", "https", "example.com", "/b")]
    [DataRow("https://example.com/a%zz", "https", "example.com", "/a%zz")]
    [DataRow("https://example.com/a%4", "https", "example.com", "/a%4")]
    public void Matches_EquivalentUris_AreEqualAfterRfc3986Normalization(string htu, string scheme, string authority, string target)
    {
        Assert.IsTrue(DpopTargetUri.Matches(htu, scheme, authority, target));
    }

    [TestMethod]
    [DataRow("http://example.com/a", "https", "example.com", "/a")]
    [DataRow("https://other.example/a", "https", "example.com", "/a")]
    [DataRow("https://example.com:8443/a", "https", "example.com", "/a")]
    [DataRow("https://example.com/b", "https", "example.com", "/a")]
    [DataRow("https://example.com/a/", "https", "example.com", "/a")]
    [DataRow("https://example.com/a%2Fb", "https", "example.com", "/a/b")]
    [DataRow("example.com/a", "https", "example.com", "/a")]
    [DataRow("://example.com/a", "https", "example.com", "/a")]
    [DataRow("https://example.com", "https", "example.com", "*")]
    public void Matches_DifferentUris_AreNotEqual(string htu, string scheme, string authority, string target)
    {
        Assert.IsFalse(DpopTargetUri.Matches(htu, scheme, authority, target));
    }
}
