namespace Surl.OpenIdProvider;

[TestClass]
public sealed class OAuth2FormTests
{
    [TestMethod]
    public void Parse_Pairs_DecodesPlusAndPercentAndSkipsEmptySegments()
    {
        var form = OAuth2Form.Parse("a=1&&b=x+y%26z&flag");

        Assert.IsNotNull(form);
        Assert.AreEqual("1", form["a"]);
        Assert.AreEqual("x y&z", form["b"]);
        Assert.AreEqual(string.Empty, form["flag"]);
        Assert.HasCount(3, form);
    }

    [TestMethod]
    public void Parse_RepeatedParameter_IsNull()
    {
        Assert.IsNull(OAuth2Form.Parse("a=1&a=2"));
    }

    [TestMethod]
    public void Parse_Empty_HasNoParameters()
    {
        Assert.IsEmpty(OAuth2Form.Parse(string.Empty)!);
    }
}
