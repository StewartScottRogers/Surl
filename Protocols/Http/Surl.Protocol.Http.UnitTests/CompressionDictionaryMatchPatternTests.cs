namespace Surl.Protocol.Http;

/// <summary>
/// The <c>match</c> subset of a URL Pattern Surl supports (RFC 9842 section 2.1.1; ADR-0214 decision 2). The patterns and paths
/// in the first two tests are the RFC's own examples (sections 1.1.1, 2.1.5.1, 2.1.5.2 and 2.3).
/// </summary>
[TestClass]
public sealed class CompressionDictionaryMatchPatternTests
{
    [TestMethod]
    [DataRow("/app*js", "/app.v2.js", true)]
    [DataRow("/app*js", "/app.v2.css", false)]
    [DataRow("/product/*", "/product/a/b", true)]
    [DataRow("/product/*", "/product/", true)]
    [DataRow("/product/*", "/product", false)]
    [DataRow("/app/*/main.js", "/app/v2/main.js", true)]
    [DataRow("/app/*/main.js", "/app/main.js", false)]
    [DataRow("/app/*/main.js", "/app/v2/sub/main.js", true)]
    [DataRow("/d%C3%BCsseldorf", "/d%C3%BCsseldorf", true)]
    [DataRow("/d%C3%BCsseldorf", "/d%c3%bcsseldorf", false)]
    public void Matches_RfcExamples_FitTheWholePath(string pattern, string path, bool expected)
    {
        Assert.IsTrue(CompressionDictionaryMatchPattern.TryParse(pattern, "/dict", out var parsed, out var reason), reason);

        Assert.AreEqual(expected, parsed!.Matches(path));
    }

    [TestMethod]
    [DataRow("/*", "/", true)]
    [DataRow("/*", "/any/path.txt", true)]
    [DataRow("/a.js", "/a.js", true)]
    [DataRow("/a.js", "/A.js", false)]
    [DataRow("/a.js", "/a.jsx", false)]
    [DataRow("/a.js", "/xa.js", false)]
    [DataRow("/a/*/*", "/a/x/y", true)]
    [DataRow("/a/*/*", "/a/x", false)]
    [DataRow("/a/:id", "/a/7", true)]
    [DataRow("/a/:id", "/a/7/8", false)]
    [DataRow("/a/:id", "/a/", false)]
    [DataRow("/a/:id/b", "/a/7/b", true)]
    [DataRow("/a/:id/b", "/a//b", false)]
    [DataRow("/a/:id.json", "/a/7.json", true)]
    [DataRow("/a/:id.json", "/a/7.txt", false)]
    [DataRow("/a/:first_name$2/:b", "/a/x/y", true)]
    [DataRow("/a/:x:y", "/a/qq", true)]
    [DataRow("/a/:x:y", "/a/q", false)]
    public void Matches_LiteralsStarsAndNames_FitAsDescribed(string pattern, string path, bool expected)
    {
        Assert.IsTrue(CompressionDictionaryMatchPattern.TryParse(pattern, "/dict", out var parsed, out var reason), reason);

        Assert.AreEqual(expected, parsed!.Matches(path));
    }

    [TestMethod]
    [DataRow("page-*", "/dict/page-1", true)]
    [DataRow("page-*", "/page-1", false)]
    [DataRow("*", "/dict/x", true)]
    public void Matches_RelativePattern_IsRelativeToTheDictionarysDirectory(string pattern, string path, bool expected)
    {
        Assert.IsTrue(CompressionDictionaryMatchPattern.TryParse(pattern, "/dict/d.bin", out var parsed, out var reason), reason);

        Assert.AreEqual(expected, parsed!.Matches(path));
        Assert.AreEqual(pattern, parsed.Text);
    }

    [TestMethod]
    [DataRow("", "is empty")]
    [DataRow("/(\\d+)", "'(' is URL pattern syntax")]
    [DataRow("/a)", "')' is URL pattern syntax")]
    [DataRow("/{a}", "'{' is URL pattern syntax")]
    [DataRow("/a}", "'}' is URL pattern syntax")]
    [DataRow("/a+", "'+' is URL pattern syntax")]
    [DataRow("/a?", "'?' is URL pattern syntax")]
    [DataRow("/a#b", "'#' is URL pattern syntax")]
    [DataRow("/a\\b", "'\\' is URL pattern syntax")]
    [DataRow("/a b", "space, control or non-ASCII")]
    [DataRow("/a\tb", "space, control or non-ASCII")]
    [DataRow("/düsseldorf", "space, control or non-ASCII")]
    [DataRow("/a\u007f", "space, control or non-ASCII")]
    [DataRow("/a/:", "':' must be followed by a name")]
    [DataRow("/a/:1x", "':' must be followed by a name")]
    [DataRow("/a/:/b", "':' must be followed by a name")]
    public void TryParse_UnsupportedSyntax_IsRefusedWithAReason(string pattern, string reasonPart)
    {
        var parsed = CompressionDictionaryMatchPattern.TryParse(pattern, "/dict", out var result, out var reason);

        Assert.IsFalse(parsed);
        Assert.IsNull(result);
        StringAssert.StartsWith(reason, "match: ", StringComparison.Ordinal);
        StringAssert.Contains(reason, reasonPart, StringComparison.Ordinal);
    }

    [TestMethod]
    public void TryParse_ThePatternAtTheLimit_IsAcceptedAndOnePastItIsRefused()
    {
        var atLimit = "/" + new string('a', CompressionDictionaryMatchPattern.MaxLength - 1);

        Assert.IsTrue(CompressionDictionaryMatchPattern.TryParse(atLimit, "/dict", out _, out _));
        Assert.IsFalse(CompressionDictionaryMatchPattern.TryParse(atLimit + "a", "/dict", out _, out var reason));
        StringAssert.Contains(reason, "1024", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TryParse_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CompressionDictionaryMatchPattern.TryParse(null!, "/d", out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => CompressionDictionaryMatchPattern.TryParse("/*", null!, out _, out _));
    }

    [TestMethod]
    public void Matches_NullPath_Throws()
    {
        CompressionDictionaryMatchPattern.TryParse("/*", "/d", out var parsed, out _);

        Assert.ThrowsExactly<ArgumentNullException>(() => parsed!.Matches(null!));
    }
}
