namespace Surl.Jose.UnitTests;

[TestClass]
public sealed class Base64UrlTests
{
    [TestMethod]
    [DataRow("", "")]
    [DataRow("f", "Zg")]
    [DataRow("fo", "Zm8")]
    [DataRow("foo", "Zm9v")]
    [DataRow("foob", "Zm9vYg")]
    [DataRow("fooba", "Zm9vYmE")]
    [DataRow("foobar", "Zm9vYmFy")]
    public void Encode_Rfc4648Vectors_AreUnpadded(string text, string expected)
    {
        var encoded = Base64Url.Encode(System.Text.Encoding.ASCII.GetBytes(text));

        Assert.AreEqual(expected, encoded);
        Assert.IsTrue(Base64Url.TryDecode(encoded, out var decoded));
        CollectionAssert.AreEqual(System.Text.Encoding.ASCII.GetBytes(text), decoded);
    }

    [TestMethod]
    public void Encode_BytesThatNeedPlusAndSlash_UseDashAndUnderscore()
    {
        var encoded = Base64Url.Encode([0xFB, 0xFF, 0xBF]);

        Assert.AreEqual("-_-_", encoded);
        Assert.IsTrue(Base64Url.TryDecode(encoded, out var decoded));
        CollectionAssert.AreEqual(new byte[] { 0xFB, 0xFF, 0xBF }, decoded);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("Zg==")]
    [DataRow("Z")]
    [DataRow("Zm9vY")]
    [DataRow("Zm 9v")]
    [DataRow("Zm9v\n")]
    [DataRow("Zm+v")]
    [DataRow("Zm/v")]
    public void TryDecode_NotUnpaddedBase64Url_IsRefused(string? text)
    {
        var decoded = Base64Url.TryDecode(text, out var bytes);

        Assert.IsFalse(decoded);
        Assert.IsNull(bytes);
    }
}
