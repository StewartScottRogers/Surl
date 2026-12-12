namespace Surl.Protocol.Http;

/// <summary>
/// A dictionary rule and the <c>Use-As-Dictionary</c> value it serializes to (RFC 9842 section 2.1; RFC 8941 section 3.2).
/// The expected values in the first test are the RFC's own examples (sections 2.1.5.1, 2.1.5.2 and 2.3).
/// </summary>
[TestClass]
public sealed class CompressionDictionaryRuleTests
{
    [TestMethod]
    public void UseAsDictionaryValue_RfcExamples_AreSerializedExactly()
    {
        Assert.AreEqual("match=\"/product/*\", match-dest=(\"document\")", Rule("/product/dict", "/product/*", ["document"], null).UseAsDictionaryValue);
        Assert.AreEqual("match=\"/app/*/main.js\"", Rule("/app/dict", "/app/*/main.js", null, null).UseAsDictionaryValue);
        Assert.AreEqual("match=\"/app/*/main.js\", id=\"dictionary-12345\"", Rule("/app/dict", "/app/*/main.js", null, "dictionary-12345").UseAsDictionaryValue);
    }

    [TestMethod]
    public void UseAsDictionaryValue_NoMatch_IsTheWholeSite()
    {
        Assert.AreEqual("match=\"/*\"", Rule("/dict", null, null, null).UseAsDictionaryValue);
        Assert.AreEqual("match=\"/*\"", Rule("/dict", null, [], "").UseAsDictionaryValue);
    }

    [TestMethod]
    public void UseAsDictionaryValue_EveryMember_IsInOrderWithQuotesAndBackslashesEscaped()
    {
        var rule = Rule("/dict", "/a\"b", ["document", "script"], "x\"y\\z");

        Assert.AreEqual("match=\"/a\\\"b\", match-dest=(\"document\" \"script\"), id=\"x\\\"y\\\\z\"", rule.UseAsDictionaryValue);
    }

    [TestMethod]
    public void TryCreate_Accepted_KeepsEveryMember()
    {
        var rule = Rule("/dict.bin", "/a/*", ["image"], "v1");

        Assert.AreEqual("/dict.bin", rule.Path);
        Assert.AreEqual("/a/*", rule.Pattern.Text);
        CollectionAssert.AreEqual(new[] { "image" }, rule.MatchDestinations.ToArray());
        Assert.AreEqual("v1", rule.Id);
    }

    [TestMethod]
    [DataRow("", "path: must start with '/'")]
    [DataRow("dict", "path: must start with '/'")]
    [DataRow("/a*", "path: must hold no")]
    [DataRow("/a?x", "path: must hold no")]
    [DataRow("/a#x", "path: must hold no")]
    [DataRow("/a b", "path: must hold no")]
    [DataRow("/a\u007f", "path: must hold no")]
    [DataRow("/a\tb", "path: must hold no")]
    public void TryCreate_BadPath_IsRefusedWithAReason(string path, string reasonPart)
    {
        var created = CompressionDictionaryRule.TryCreate(path, null, null, null, out var rule, out var reason);

        Assert.IsFalse(created);
        Assert.IsNull(rule);
        StringAssert.StartsWith(reason, reasonPart, StringComparison.Ordinal);
    }

    [TestMethod]
    public void TryCreate_PathOnePastTheLimit_IsRefused()
    {
        var path = "/" + new string('a', CompressionDictionaryRule.MaxTextLength);

        Assert.IsFalse(CompressionDictionaryRule.TryCreate(path, null, null, null, out _, out _));
    }

    [TestMethod]
    public void TryCreate_UnsupportedMatch_IsRefusedWithThePatternsReason()
    {
        var created = CompressionDictionaryRule.TryCreate("/dict", "/a+", null, null, out var rule, out var reason);

        Assert.IsFalse(created);
        Assert.IsNull(rule);
        StringAssert.StartsWith(reason, "match: ", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TryCreate_BadDestinations_AreRefused()
    {
        var tooMany = Enumerable.Range(0, CompressionDictionaryRule.MaxDestinations + 1).Select(index => "d" + index).ToArray();

        Assert.IsFalse(CompressionDictionaryRule.TryCreate("/dict", null, tooMany, null, out _, out var many));
        Assert.IsFalse(CompressionDictionaryRule.TryCreate("/dict", null, [""], null, out _, out var empty));
        Assert.IsFalse(CompressionDictionaryRule.TryCreate("/dict", null, ["a b"], null, out _, out var spaced));
        Assert.IsTrue(CompressionDictionaryRule.TryCreate("/dict", null, tooMany[..CompressionDictionaryRule.MaxDestinations], null, out _, out _));
        Assert.IsTrue(CompressionDictionaryRule.TryCreate("/dict", null, ["a-b", "c_d"], null, out _, out _));
        StringAssert.StartsWith(many, "match-dest: at most 16", StringComparison.Ordinal);
        StringAssert.StartsWith(empty, "match-dest: each destination", StringComparison.Ordinal);
        StringAssert.StartsWith(spaced, "match-dest: each destination", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TryCreate_BadId_IsRefused()
    {
        Assert.IsFalse(CompressionDictionaryRule.TryCreate("/dict", null, null, new string('a', CompressionDictionaryRule.MaxTextLength + 1), out _, out var tooLong));
        Assert.IsFalse(CompressionDictionaryRule.TryCreate("/dict", null, null, "a\tb", out _, out var control));
        Assert.IsFalse(CompressionDictionaryRule.TryCreate("/dict", null, null, "café", out _, out var nonAscii));
        Assert.IsTrue(CompressionDictionaryRule.TryCreate("/dict", null, null, new string('a', CompressionDictionaryRule.MaxTextLength), out _, out _));
        StringAssert.StartsWith(tooLong, "id: at most 1024", StringComparison.Ordinal);
        StringAssert.StartsWith(control, "id: printable ASCII", StringComparison.Ordinal);
        StringAssert.StartsWith(nonAscii, "id: printable ASCII", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TryCreate_NullPath_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CompressionDictionaryRule.TryCreate(null!, null, null, null, out _, out _));
    }

    [TestMethod]
    [DataRow("/a/x", null, true)]
    [DataRow("/b/x", null, false)]
    [DataRow("/a/x", "image", true)]
    [DataRow("/a/x", "IMAGE", true)]
    [DataRow("/a/x", "font", false)]
    [DataRow("/b/x", "image", false)]
    public void Fits_PathAndDestination_AreBothChecked(string path, string? destination, bool expected)
    {
        var rule = Rule("/dict", "/a/*", ["image", "script"], null);

        Assert.AreEqual(expected, rule.Fits(path, destination));
    }

    [TestMethod]
    public void Fits_NoDestinationsNamed_FitsEveryDestination()
    {
        var rule = Rule("/dict", "/a/*", null, null);

        Assert.IsTrue(rule.Fits("/a/x", "font"));
        Assert.IsTrue(rule.Fits("/a/x", null));
    }

    internal static CompressionDictionaryRule Rule(string path, string? match, IReadOnlyList<string>? destinations, string? id)
    {
        Assert.IsTrue(CompressionDictionaryRule.TryCreate(path, match, destinations, id, out var rule, out var reason), reason);

        return rule!;
    }
}
