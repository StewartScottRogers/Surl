namespace Surl.Content;

[TestClass]
public sealed class ContentFileStatusTests
{
    [TestMethod]
    public void StrongETag_IsTheTicksAndTheLengthInLowerCaseHexInQuotes()
    {
        var status = new ContentFileStatus(255, new DateTimeOffset(4096, TimeSpan.Zero));

        Assert.AreEqual("\"1000-ff\"", status.StrongETag());
    }

    [TestMethod]
    public void StrongETag_ChangesWithTheTimeAndWithTheLength()
    {
        var original = new ContentFileStatus(3, new DateTimeOffset(10_000_000, TimeSpan.Zero));

        Assert.AreNotEqual(original.StrongETag(), (original with { LastModifiedUtc = original.LastModifiedUtc.AddSeconds(1) }).StrongETag());
        Assert.AreNotEqual(original.StrongETag(), (original with { Length = 4 }).StrongETag());
    }
}
