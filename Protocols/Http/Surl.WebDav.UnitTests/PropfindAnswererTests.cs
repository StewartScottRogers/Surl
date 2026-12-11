using System.Text;
using Surl.Content;

namespace Surl.WebDav;

[TestClass]
public sealed class PropfindAnswererTests
{
    private const string Found = "HTTP/1.1 200 OK";
    private const string NotFound = "HTTP/1.1 404 Not Found";

    // RFC 4918, section 9.1.5: a request for all properties.
    private const string AllpropBody = "<?xml version=\"1.0\" encoding=\"utf-8\" ?><D:propfind xmlns:D=\"DAV:\"><D:allprop/></D:propfind>";

    // RFC 4918, section 9.1.4: a request for the names of the properties.
    private const string PropnameBody = "<?xml version=\"1.0\" encoding=\"utf-8\" ?><D:propfind xmlns:D=\"DAV:\"><D:propname/></D:propfind>";

    // RFC 4918, section 9.1.3's shape, with live properties and the example's own namespace.
    private const string PropBody =
        "<?xml version=\"1.0\" encoding=\"utf-8\" ?><D:propfind xmlns:D=\"DAV:\" xmlns:R=\"http://ns.example.com/boxschema/\">"
        + "<D:prop><R:bigbox/><D:getcontentlength/><D:getetag/></D:prop></D:propfind>";

    private static PropfindAnswerer AnswererOf(ContentStore store) => new(store);

    private static WebDavAnswer Answer(WebDavRequest request, ContentStore? store = null) =>
        AnswererOf(store ?? WebDavTestContent.Store()).Answer(request, CancellationToken.None);

    [TestMethod]
    public void Constructor_NullStore_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new PropfindAnswerer(null!));
    }

    [TestMethod]
    public void Answer_NullRequest_Throws()
    {
        PropfindAnswerer answerer = AnswererOf(WebDavTestContent.Store());

        Assert.ThrowsExactly<ArgumentNullException>(() => answerer.Answer(null!, CancellationToken.None));
    }

    [TestMethod]
    public void Answer_DepthZeroOnAFolder_ListsTheFolderAlone()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/docs", "0", AllpropBody));

        Assert.AreEqual(207, answer.StatusCode);
        CollectionAssert.AreEqual(new[] { "/docs/" }, WebDavTestContent.Hrefs(answer));
        var response = WebDavTestContent.ResponseOf(answer, "/docs/");
        Assert.AreEqual("collection", WebDavTestContent.Property(response, Found, "resourcetype").Elements().Single().Name.LocalName);
        Assert.AreEqual("docs", WebDavTestContent.Property(response, Found, "displayname").Value);
        Assert.AreEqual("Fri, 11 Dec 2026 01:02:03 GMT", WebDavTestContent.Property(response, Found, "getlastmodified").Value);
        CollectionAssert.AreEqual(new[] { "resourcetype", "displayname", "getlastmodified" }, WebDavTestContent.PropertyNames(response, Found));
    }

    [TestMethod]
    public void Answer_DepthOneOnTheRoot_ListsTheFolderAndEachDirectMemberInOrdinalOrder()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/", "1"));

        Assert.AreEqual(207, answer.StatusCode);
        CollectionAssert.AreEqual(new[] { "/", "/a%20b.txt", "/docs/", "/readme.txt" }, WebDavTestContent.Hrefs(answer));
    }

    [TestMethod]
    public void Answer_DepthOne_GivesAFileItsLengthTypeNameAndETagAndAFolderACollectionMarker()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/", "1"));

        var file = WebDavTestContent.ResponseOf(answer, "/readme.txt");
        Assert.AreEqual("5", WebDavTestContent.Property(file, Found, "getcontentlength").Value);
        Assert.AreEqual("text/plain", WebDavTestContent.Property(file, Found, "getcontenttype").Value);
        Assert.AreEqual("readme.txt", WebDavTestContent.Property(file, Found, "displayname").Value);
        Assert.IsEmpty(WebDavTestContent.Property(file, Found, "resourcetype").Elements());
        var folder = WebDavTestContent.ResponseOf(answer, "/docs/");
        Assert.IsFalse(WebDavTestContent.PropertyNames(folder, Found).Contains("getcontentlength"));
        Assert.IsFalse(WebDavTestContent.PropertyNames(folder, Found).Contains("getetag"));
        Assert.AreEqual("a b.txt", WebDavTestContent.Property(WebDavTestContent.ResponseOf(answer, "/a%20b.txt"), Found, "displayname").Value);
        Assert.AreEqual(string.Empty, WebDavTestContent.Property(WebDavTestContent.ResponseOf(answer, "/"), Found, "displayname").Value);
    }

    [TestMethod]
    public void Answer_GetETag_IsTheTagTheStoreFormatsForGet()
    {
        ContentStore store = WebDavTestContent.Store();
        ContentFileStatus status = store.GetFileStatus(store.MapRequestPath("/readme.txt"))!;

        WebDavAnswer answer = Answer(WebDavTestContent.Request("/readme.txt", "0"), store);

        var file = WebDavTestContent.ResponseOf(answer, "/readme.txt");
        Assert.AreEqual(status.StrongETag(), WebDavTestContent.Property(file, Found, "getetag").Value);
    }

    [TestMethod]
    public void Answer_DepthOneOnAFolder_ListsTheFolderThenItsMembers()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/docs/", "1", AllpropBody));

        CollectionAssert.AreEqual(new[] { "/docs/", "/docs/note.md" }, WebDavTestContent.Hrefs(answer));
    }

    [TestMethod]
    public void Answer_DepthOneOnAFile_ListsTheFileAlone()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/readme.txt", "1"));

        CollectionAssert.AreEqual(new[] { "/readme.txt" }, WebDavTestContent.Hrefs(answer));
    }

    [TestMethod]
    public void Answer_Multistatus_CarriesTheXmlContentTypeAndTheExactLengthWithoutAByteOrderMark()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/", "1"));

        Assert.AreEqual("application/xml; charset=utf-8", WebDavTestContent.FieldOf(answer, "Content-Type"));
        Assert.AreEqual(answer.Body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), WebDavTestContent.FieldOf(answer, "Content-Length"));
        Assert.IsTrue(Encoding.UTF8.GetString(answer.Body).StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Answer_Propname_ListsEachNameWithAnEmptyValue()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/readme.txt", "0", PropnameBody));

        var file = WebDavTestContent.ResponseOf(answer, "/readme.txt");
        CollectionAssert.AreEqual(
            new[] { "resourcetype", "displayname", "getcontentlength", "getcontenttype", "getlastmodified", "getetag" },
            WebDavTestContent.PropertyNames(file, Found));
        Assert.IsTrue(WebDavTestContent.PropstatOf(file, Found).Element(XName("prop"))!.Elements().All(property => property.IsEmpty));
    }

    [TestMethod]
    public void Answer_NamedProperties_AnswersTheKnownOnesAndNamesTheUnknownInA404Propstat()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/readme.txt", "0", PropBody));

        var file = WebDavTestContent.ResponseOf(answer, "/readme.txt");
        CollectionAssert.AreEqual(new[] { "getcontentlength", "getetag" }, WebDavTestContent.PropertyNames(file, Found));
        CollectionAssert.AreEqual(new[] { "bigbox" }, WebDavTestContent.PropertyNames(file, NotFound));
        Assert.AreEqual(
            "http://ns.example.com/boxschema/",
            WebDavTestContent.PropstatOf(file, NotFound).Element(XName("prop"))!.Elements().Single().Name.NamespaceName);
    }

    [TestMethod]
    public void Answer_NamedPropertiesAllUnknown_HasOnlyThe404Propstat()
    {
        const string body = "<D:propfind xmlns:D=\"DAV:\"><D:prop><D:creationdate/></D:prop></D:propfind>";

        WebDavAnswer answer = Answer(WebDavTestContent.Request("/docs", "0", body));

        var response = WebDavTestContent.ResponseOf(answer, "/docs/");
        Assert.HasCount(1, response.Elements(XName("propstat")));
        CollectionAssert.AreEqual(new[] { "creationdate" }, WebDavTestContent.PropertyNames(response, NotFound));
    }

    [TestMethod]
    public void Answer_NamedPropertiesNoneNamed_HasAnEmpty200Propstat()
    {
        const string body = "<D:propfind xmlns:D=\"DAV:\"><D:prop/></D:propfind>";

        WebDavAnswer answer = Answer(WebDavTestContent.Request("/docs", "0", body));

        Assert.IsEmpty(WebDavTestContent.PropertyNames(WebDavTestContent.ResponseOf(answer, "/docs/"), Found));
    }

    [TestMethod]
    public void Answer_EmptyBody_IsAllprop()
    {
        WebDavAnswer empty = Answer(WebDavTestContent.Request("/readme.txt", "0"));
        WebDavAnswer allprop = Answer(WebDavTestContent.Request("/readme.txt", "0", AllpropBody));

        CollectionAssert.AreEqual(allprop.Body, empty.Body);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("infinity")]
    [DataRow("Infinity")]
    public void Answer_InfinityOrNoDepth_Is403WithTheFiniteDepthPrecondition(string? depth)
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/", depth, AllpropBody));

        Assert.AreEqual(403, answer.StatusCode);
        Assert.AreEqual("application/xml; charset=utf-8", WebDavTestContent.FieldOf(answer, "Content-Type"));
        Assert.AreEqual(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><D:error xmlns:D=\"DAV:\"><D:propfind-finite-depth /></D:error>",
            Encoding.UTF8.GetString(answer.Body));
    }

    [TestMethod]
    public void Answer_AnyOtherDepth_Is400WithNoBody()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/", "2"));

        Assert.AreEqual(400, answer.StatusCode);
        Assert.IsEmpty(answer.Body);
        Assert.IsEmpty(answer.Fields);
    }

    [TestMethod]
    public void Answer_BodyOver1MiB_Is413()
    {
        var request = new WebDavRequest("/", "0", new byte[PropfindBodyReader.MaxBodyBytes + 1], WebDavTestContent.Caller);

        Assert.AreEqual(413, Answer(request).StatusCode);
    }

    [TestMethod]
    [DataRow("<D:propfind xmlns:D=\"DAV:\"><D:allprop>")]
    [DataRow("not xml")]
    [DataRow("<D:propfind xmlns:D=\"DAV:\"/>")]
    [DataRow("<D:propfind xmlns:D=\"DAV:\"><D:allprop/><D:propname/></D:propfind>")]
    [DataRow("<D:propfind xmlns:D=\"DAV:\"><D:other/></D:propfind>")]
    [DataRow("<D:other xmlns:D=\"DAV:\"><D:allprop/></D:other>")]
    public void Answer_BodyThatIsNotAPropfind_Is400WithNoExceptionText(string body)
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/", "0", body));

        Assert.AreEqual(400, answer.StatusCode);
        Assert.IsEmpty(answer.Body);
    }

    [TestMethod]
    public void Answer_BodyWithADtdAndAnExternalEntity_Is400AndTheEntityIsNeverRead()
    {
        const string body =
            "<?xml version=\"1.0\"?><!DOCTYPE propfind [<!ENTITY secret SYSTEM \"file:///etc/passwd\">]>"
            + "<D:propfind xmlns:D=\"DAV:\"><D:prop><D:displayname>&secret;</D:displayname></D:prop></D:propfind>";

        WebDavAnswer answer = Answer(WebDavTestContent.Request("/", "0", body));

        Assert.AreEqual(400, answer.StatusCode);
        Assert.IsEmpty(answer.Body);
    }

    [TestMethod]
    public void Answer_BodyThatIsNotValidUtf8_Is400()
    {
        var body = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><D:propfind xmlns:D=\"DAV:\"><D:allprop/><!--").Concat(new byte[] { 0xFF, 0xFE }).ToArray();

        WebDavAnswer answer = Answer(new WebDavRequest("/", "0", body, WebDavTestContent.Caller));

        Assert.AreEqual(400, answer.StatusCode);
    }

    [TestMethod]
    public void Answer_BodyNestedTooDeep_Is400()
    {
        string body = string.Concat(Enumerable.Repeat("<a xmlns=\"x\">", 70)) + string.Concat(Enumerable.Repeat("</a>", 70));

        Assert.AreEqual(400, Answer(WebDavTestContent.Request("/", "0", body)).StatusCode);
    }

    [TestMethod]
    public void Answer_MoreThan1000NamedProperties_Is400()
    {
        string names = string.Concat(Enumerable.Range(0, PropfindBodyReader.MaxNamedProperties + 1).Select(index => $"<D:p{index}/>"));
        string body = $"<D:propfind xmlns:D=\"DAV:\"><D:prop>{names}</D:prop></D:propfind>";

        Assert.AreEqual(400, Answer(WebDavTestContent.Request("/", "0", body)).StatusCode);
    }

    [TestMethod]
    public void Answer_Exactly1000NamedProperties_IsAnswered()
    {
        string names = string.Concat(Enumerable.Range(0, PropfindBodyReader.MaxNamedProperties).Select(index => $"<D:p{index}/>"));
        string body = $"<D:propfind xmlns:D=\"DAV:\"><D:prop>{names}</D:prop></D:propfind>";

        Assert.AreEqual(207, Answer(WebDavTestContent.Request("/", "0", body)).StatusCode);
    }

    [TestMethod]
    [DataRow("/missing")]
    [DataRow("/readme.txt/")]
    [DataRow("/.hidden")]
    [DataRow("/../etc")]
    [DataRow("/docs/%zz")]
    public void Answer_PathThatMapsToNothingOrIsRefused_Is404WithNoBody(string path)
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request(path, "0"));

        Assert.AreEqual(404, answer.StatusCode);
        Assert.IsEmpty(answer.Body);
    }

    [TestMethod]
    public void Answer_HiddenMembers_AreLeftOutOfTheListing()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/", "1"));

        Assert.IsFalse(WebDavTestContent.Hrefs(answer).Contains("/.hidden"));
    }

    [TestMethod]
    public void Answer_DotFilesServed_AreListed()
    {
        ContentStore store = WebDavTestContent.Store(new ContentExposureOptions { ServeDotFiles = true });

        WebDavAnswer answer = Answer(WebDavTestContent.Request("/", "1"), store);

        Assert.IsTrue(WebDavTestContent.Hrefs(answer).Contains("/.hidden"));
    }

    [TestMethod]
    public void Answer_ListingSwitchOff_StillListsAFolderBecauseWebDavWasAskedFor()
    {
        ContentStore store = WebDavTestContent.Store(new ContentExposureOptions { ListDirectories = false });

        Assert.HasCount(4, WebDavTestContent.Hrefs(Answer(WebDavTestContent.Request("/", "1"), store)));
    }

    [TestMethod]
    public void Answer_FolderOfMoreThan10000Members_Is507()
    {
        ContentStore store = WebDavTestContent.Store(arrange: fileSystem =>
        {
            string folder = Path.Join(InMemoryContentFileSystem.RootPath, "big");
            fileSystem.CreateDirectory(folder);
            for (int index = 0; index <= PropfindAnswerer.MaxMembers; index++)
            {
                fileSystem.CreateFileForAsyncWrite(Path.Join(folder, $"f{index}")).Dispose();
            }
        });

        Assert.AreEqual(507, Answer(WebDavTestContent.Request("/big", "1"), store).StatusCode);
    }

    [TestMethod]
    public void Answer_CancelledWhileListing_Throws()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        PropfindAnswerer answerer = AnswererOf(WebDavTestContent.Store());

        Assert.ThrowsExactly<OperationCanceledException>(() => answerer.Answer(WebDavTestContent.Request("/", "1"), cancelled.Token));
    }

    [TestMethod]
    public void Answer_PercentEncodedPath_IsDecodedOnceAndWrittenAgainInCanonicalForm()
    {
        WebDavAnswer answer = Answer(WebDavTestContent.Request("/a%20b.txt", "0"));

        CollectionAssert.AreEqual(new[] { "/a%20b.txt" }, WebDavTestContent.Hrefs(answer));
        Assert.AreEqual("a b.txt", WebDavTestContent.Property(WebDavTestContent.ResponseOf(answer, "/a%20b.txt"), Found, "displayname").Value);
    }

    private static System.Xml.Linq.XName XName(string localName) => System.Xml.Linq.XNamespace.Get("DAV:") + localName;
}
