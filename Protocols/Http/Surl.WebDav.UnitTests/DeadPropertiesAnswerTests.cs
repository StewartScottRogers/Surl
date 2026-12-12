using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// How <see cref="PropfindAnswerer"/> and <see cref="DeleteAnswerer"/> treat the dead properties of
/// <see cref="WebDavState"/> (ADR-0213 decision 6).
/// </summary>
[TestClass]
public sealed class DeadPropertiesAnswerTests
{
    private const string Found = "HTTP/1.1 200 OK";
    private const string NotFound = "HTTP/1.1 404 Not Found";

    private static readonly XNamespace Dav = "DAV:";
    private static readonly XNamespace Test = "urn:t";

    private static readonly ContentExposureOptions Uploads = new() { AllowUploads = true };

    private static WebDavState StateWith(params string[] paths)
    {
        var state = new WebDavState();
        foreach (string path in paths)
        {
            state.Apply(path, [new DeadPropertyInstruction(true, new XElement(Test + "tag", "on " + path))]);
        }

        return state;
    }

    private static WebDavAnswer Propfind(WebDavState? state, string path, string depth, string? body = null) =>
        new PropfindAnswerer(WebDavTestContent.Store(), state).Answer(WebDavTestContent.Request(path, depth, body), CancellationToken.None);

    [TestMethod]
    public void Propfind_AllProp_ListsDeadPropertiesAfterTheLiveOnesOfEachResource()
    {
        WebDavState state = StateWith("/docs", "/docs/note.md", "/");

        WebDavAnswer answer = Propfind(state, "/docs", "1");

        XElement folder = WebDavTestContent.ResponseOf(answer, "/docs/");
        CollectionAssert.AreEqual(
            new[] { "resourcetype", "displayname", "getlastmodified", "supportedlock", "lockdiscovery", "tag" },
            WebDavTestContent.PropertyNames(folder, Found));
        XElement tag = WebDavTestContent.PropstatOf(folder, Found).Element(Dav + "prop")!.Element(Test + "tag")!;
        Assert.AreEqual("on /docs", tag.Value);
        XElement member = WebDavTestContent.ResponseOf(answer, "/docs/note.md");
        Assert.AreEqual("tag", WebDavTestContent.PropertyNames(member, Found).Last());
    }

    [TestMethod]
    public void Propfind_OfTheRoot_FindsTheRootsProperty()
    {
        WebDavAnswer answer = Propfind(StateWith("/"), "/", "0");

        Assert.AreEqual("tag", WebDavTestContent.PropertyNames(WebDavTestContent.ResponseOf(answer, "/"), Found).Last());
    }

    [TestMethod]
    public void Propfind_PropName_ListsTheDeadPropertyNameWithoutItsValue()
    {
        const string body = "<D:propfind xmlns:D=\"DAV:\"><D:propname/></D:propfind>";

        WebDavAnswer answer = Propfind(StateWith("/readme.txt"), "/readme.txt", "0", body);

        XElement tag = WebDavTestContent.PropstatOf(WebDavTestContent.ResponseOf(answer, "/readme.txt"), Found).Element(Dav + "prop")!.Element(Test + "tag")!;
        Assert.IsTrue(tag.IsEmpty);
    }

    [TestMethod]
    public void Propfind_NamedDeadProperty_IsFoundAndAnAbsentOneIsA404()
    {
        const string body = "<D:propfind xmlns:D=\"DAV:\" xmlns:T=\"urn:t\"><D:prop><T:tag/><T:absent/></D:prop></D:propfind>";

        WebDavAnswer answer = Propfind(StateWith("/readme.txt"), "/readme.txt", "0", body);

        XElement response = WebDavTestContent.ResponseOf(answer, "/readme.txt");
        CollectionAssert.AreEqual(new[] { "tag" }, WebDavTestContent.PropertyNames(response, Found));
        CollectionAssert.AreEqual(new[] { "absent" }, WebDavTestContent.PropertyNames(response, NotFound));
    }

    [TestMethod]
    public void Propfind_NoState_ListsNoDeadProperty()
    {
        WebDavAnswer answer = Propfind(null, "/readme.txt", "0");

        Assert.DoesNotContain("tag", WebDavTestContent.PropertyNames(WebDavTestContent.ResponseOf(answer, "/readme.txt"), Found));
    }

    [TestMethod]
    public void Propfind_PropertyOfAPathThatDoesNotExist_IsNotShown()
    {
        WebDavAnswer answer = Propfind(StateWith("/gone.txt"), "/", "1");

        CollectionAssert.DoesNotContain(WebDavTestContent.Hrefs(answer), "/gone.txt");
    }

    [TestMethod]
    public void Delete_OfAFile_DropsItsDeadPropertiesAndKeepsOthers()
    {
        WebDavState state = StateWith("/readme.txt", "/docs/note.md");
        var answerer = new DeleteAnswerer(WebDavTestContent.Store(Uploads), state);

        WebDavAnswer answer = answerer.Answer(WebDavTestContent.Request("/readme.txt", null), CancellationToken.None);

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsEmpty(state.PropertiesOf("/readme.txt"));
        Assert.HasCount(1, state.PropertiesOf("/docs/note.md"));
    }

    [TestMethod]
    public void Delete_OfAFolder_DropsTheDeadPropertiesOfItAndItsMembers()
    {
        WebDavState state = StateWith("/docs", "/docs/note.md", "/readme.txt");
        var answerer = new DeleteAnswerer(WebDavTestContent.Store(Uploads), state);

        WebDavAnswer answer = answerer.Answer(WebDavTestContent.Request("/docs", "infinity"), CancellationToken.None);

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsEmpty(state.PropertiesOf("/docs"));
        Assert.IsEmpty(state.PropertiesOf("/docs/note.md"));
        Assert.HasCount(1, state.PropertiesOf("/readme.txt"));
    }

    [TestMethod]
    public void Delete_ThatTheStoreRefuses_KeepsTheDeadProperties()
    {
        WebDavState state = StateWith("/readme.txt", "/docs", "/docs/note.md");
        var answerer = new DeleteAnswerer(WebDavTestContent.Store(), state);

        Assert.AreEqual(403, answerer.Answer(WebDavTestContent.Request("/readme.txt", null), CancellationToken.None).StatusCode);
        Assert.AreEqual(207, answerer.Answer(WebDavTestContent.Request("/docs", "infinity"), CancellationToken.None).StatusCode);

        Assert.HasCount(1, state.PropertiesOf("/readme.txt"));
        Assert.HasCount(1, state.PropertiesOf("/docs"));
        Assert.HasCount(1, state.PropertiesOf("/docs/note.md"));
    }

    [TestMethod]
    [DataRow("/", "/")]
    [DataRow("/a/", "/a")]
    [DataRow("/a/b", "/a/b")]
    public void WebDavHref_KeyOf_DropsTheTrailingSlashButNotTheRoot(string href, string expected)
    {
        Assert.AreEqual(expected, WebDavHref.KeyOf(href));
    }
}
