namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class Base64UrlPaddedTests
{
    [TestMethod]
    public void Encode_EveryRemainder_IsPaddedToAMultipleOfFour()
    {
        Assert.AreEqual("", Base64UrlPadded.Encode([]));
        Assert.AreEqual("AA==", Base64UrlPadded.Encode([0]));
        Assert.AreEqual("AAA=", Base64UrlPadded.Encode([0, 0]));
        Assert.AreEqual("AAAA", Base64UrlPadded.Encode([0, 0, 0]));
        Assert.AreEqual("-_8=", Base64UrlPadded.Encode([0xFB, 0xFF]));
    }

    [TestMethod]
    public void TryDecode_PaddedAndUnpadded_GiveTheSameBytes()
    {
        Assert.IsTrue(Base64UrlPadded.TryDecode("-_8=", 10, out var padded));
        Assert.IsTrue(Base64UrlPadded.TryDecode("-_8", 10, out var unpadded));
        CollectionAssert.AreEqual(new byte[] { 0xFB, 0xFF }, padded);
        CollectionAssert.AreEqual(padded, unpadded);
        Assert.IsTrue(Base64UrlPadded.TryDecode("", 0, out var empty));
        Assert.IsEmpty(empty);
    }

    [TestMethod]
    public void TryDecode_BadTextOrPaddingOrLength_IsRefused()
    {
        foreach (var (text, maximum) in new[] { ("AA=", 10), ("AA===", 10), ("A=", 10), ("+/8=", 10), ("A", 10), ("AAAA", 2), ("AAAAAAAAAAAA", 8), ("AAA=", 1) })
        {
            Assert.IsFalse(Base64UrlPadded.TryDecode(text, maximum, out var bytes), text);
            Assert.IsEmpty(bytes);
        }
    }
}
