namespace Surl.Protocol.Http;

/// <summary>An RFC 8941 section 3.3.3 String, as <c>Dictionary-ID</c> carries it (RFC 9842 section 2.3).</summary>
[TestClass]
public sealed class StructuredFieldStringTests
{
    [TestMethod]
    [DataRow("\"dictionary-12345\"", "dictionary-12345")]
    [DataRow("\"\"", "")]
    [DataRow("\"a\\\"b\\\\c\"", "a\"b\\c")]
    [DataRow("\"a b~\"", "a b~")]
    public void TryRead_WellFormedString_GivesItsCharacters(string field, string expected)
    {
        Assert.IsTrue(StructuredFieldString.TryRead(field, out var text));
        Assert.AreEqual(expected, text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("\"")]
    [DataRow("dictionary-12345")]
    [DataRow("\"open")]
    [DataRow("open\"")]
    [DataRow("\"a\"b\"")]
    [DataRow("\"a\\nb\"")]
    [DataRow("\"a\\\"")]
    [DataRow("\"a\tb\"")]
    [DataRow("\"café\"")]
    [DataRow("\"a\u007f\"")]
    public void TryRead_OtherValues_AreNotStrings(string field)
    {
        Assert.IsFalse(StructuredFieldString.TryRead(field, out var text));
        Assert.IsNull(text);
    }
}
