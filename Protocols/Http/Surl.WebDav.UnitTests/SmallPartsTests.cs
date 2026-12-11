namespace Surl.WebDav;

[TestClass]
public sealed class SmallPartsTests
{
    [TestMethod]
    [DataRow(null, "Infinity")]
    [DataRow("0", "Zero")]
    [DataRow(" 1 ", "One")]
    [DataRow("infinity", "Infinity")]
    [DataRow("INFINITY", "Infinity")]
    [DataRow("2", "Invalid")]
    [DataRow("", "Invalid")]
    public void WebDavDepthField_Read_NamesWhatTheFieldAsks(string? value, string expected)
    {
        Assert.AreEqual(expected, WebDavDepthField.Read(value).ToString());
    }

    [TestMethod]
    [DataRow("/", false, "/")]
    [DataRow("/", true, "/")]
    [DataRow("", true, "/")]
    [DataRow("/a", true, "/a/")]
    [DataRow("/a/", true, "/a/")]
    [DataRow("/a/b.txt", false, "/a/b.txt")]
    [DataRow("/a%20b/c%2Bd", false, "/a%20b/c%2Bd")]
    [DataRow("/a b/%7Euser", false, "/a%20b/~user")]
    [DataRow("/caf%C3%A9", false, "/caf%C3%A9")]
    public void WebDavHref_Of_WritesEachSegmentInCanonicalPercentEncoding(string path, bool isCollection, string expected)
    {
        Assert.AreEqual(expected, WebDavHref.Of(path, isCollection));
    }

    [TestMethod]
    [DataRow("/", "")]
    [DataRow("/docs/", "docs")]
    [DataRow("/a%20b.txt", "a b.txt")]
    public void WebDavHref_LastSegmentOf_IsTheDecodedNameOrEmptyForTheRoot(string path, string expected)
    {
        Assert.AreEqual(expected, WebDavHref.LastSegmentOf(path));
    }

    [TestMethod]
    public void WebDavResource_LiveProperties_ClampsLastModifiedToTheSecond()
    {
        var resource = new WebDavResource("/x", "x", false, 1, new DateTimeOffset(2026, 1, 2, 3, 4, 5, 999, TimeSpan.Zero));

        var modified = resource.LiveProperties().Single(property => property.Name == WebDavNames.GetLastModified);

        Assert.AreEqual("Fri, 02 Jan 2026 03:04:05 GMT", modified.Value);
    }

    [TestMethod]
    public void WebDavResource_LiveProperties_MakesNewElementsEachCall()
    {
        var resource = new WebDavResource("/", string.Empty, true, 0, DateTimeOffset.UnixEpoch);

        Assert.AreNotSame(resource.LiveProperties()[0], resource.LiveProperties()[0]);
    }

    [TestMethod]
    public void MultistatusWriter_Write_WithNoResponsesIsAnEmptyMultistatus()
    {
        string text = System.Text.Encoding.UTF8.GetString(MultistatusWriter.Write([]));

        Assert.AreEqual("<?xml version=\"1.0\" encoding=\"utf-8\"?><D:multistatus xmlns:D=\"DAV:\" />", text);
    }
}
