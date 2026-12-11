using System.Text;
using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

[TestClass]
public sealed class ProppatchAnswererTests
{
    private const string Ok = "HTTP/1.1 200 OK";
    private const string Forbidden = "HTTP/1.1 403 Forbidden";
    private const string Dependency = "HTTP/1.1 424 Failed Dependency";
    private const string NoSpace = "HTTP/1.1 507 Insufficient Storage";

    private static readonly XNamespace Dav = "DAV:";
    private static readonly XNamespace Zz = "http://ns.example.com/standards/z39.50/";

    // RFC 4918, section 9.2.2: the example sets two properties.
    private const string SetTwoBody =
        "<?xml version=\"1.0\" encoding=\"utf-8\" ?><D:propertyupdate xmlns:D=\"DAV:\" xmlns:Z=\"http://ns.example.com/standards/z39.50/\">"
        + "<D:set><D:prop><Z:Authors><Z:Author>Jim Whitehead</Z:Author><Z:Author>Roy Fielding</Z:Author></Z:Authors></D:prop></D:set>"
        + "<D:set><D:prop><Z:Copyright-Owner>Regents</Z:Copyright-Owner></D:prop></D:set></D:propertyupdate>";

    private static WebDavAnswer Answer(string path, string? body, WebDavState? state = null, ContentStore? store = null) =>
        new ProppatchAnswerer(store ?? WebDavTestContent.Store(), state ?? new WebDavState())
            .Answer(new WebDavRequest(path, null, body is null ? [] : Encoding.UTF8.GetBytes(body), WebDavTestContent.Caller));

    private static string Update(string inner) =>
        "<D:propertyupdate xmlns:D=\"DAV:\" xmlns:Z=\"http://ns.example.com/standards/z39.50/\">" + inner + "</D:propertyupdate>";

    [TestMethod]
    public void Constructor_NullArgument_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ProppatchAnswerer(null!, new WebDavState()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ProppatchAnswerer(WebDavTestContent.Store(), null!));
    }

    [TestMethod]
    public void Answer_NullRequest_Throws()
    {
        var answerer = new ProppatchAnswerer(WebDavTestContent.Store(), new WebDavState());

        Assert.ThrowsExactly<ArgumentNullException>(() => answerer.Answer(null!));
    }

    [TestMethod]
    public void Answer_SettingTwoProperties_Is207With200ForEachAndPropfindThenReturnsThem()
    {
        var state = new WebDavState();
        ContentStore content = WebDavTestContent.Store();

        WebDavAnswer answer = Answer("/readme.txt", SetTwoBody, state, content);

        Assert.AreEqual(207, answer.StatusCode);
        Assert.AreEqual("application/xml; charset=utf-8", WebDavTestContent.FieldOf(answer, "Content-Type"));
        Assert.AreEqual(answer.Body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), WebDavTestContent.FieldOf(answer, "Content-Length"));
        XElement response = WebDavTestContent.ResponseOf(answer, "/readme.txt");
        Assert.AreEqual(1, response.Elements(Dav + "propstat").Count());
        CollectionAssert.AreEqual(new[] { "Authors", "Copyright-Owner" }, WebDavTestContent.PropertyNames(response, Ok));
        WebDavAnswer listed = new PropfindAnswerer(content, state)
            .Answer(WebDavTestContent.Request("/readme.txt", "0"), CancellationToken.None);
        XElement found = WebDavTestContent.ResponseOf(listed, "/readme.txt");
        XElement owner = WebDavTestContent.PropstatOf(found, Ok).Element(Dav + "prop")!.Element(Zz + "Copyright-Owner")!;
        Assert.AreEqual("Regents", owner.Value);
        XElement authors = WebDavTestContent.PropstatOf(found, Ok).Element(Dav + "prop")!.Element(Zz + "Authors")!;
        Assert.AreEqual(2, authors.Elements(Zz + "Author").Count());
    }

    [TestMethod]
    public void Answer_OnAFolderAndTheRoot_HrefEndsInASlash()
    {
        string body = Update("<D:set><D:prop><Z:p>1</Z:p></D:prop></D:set>");

        Assert.AreEqual("/docs/", WebDavTestContent.Hrefs(Answer("/docs", body)).Single());
        Assert.AreEqual("/", WebDavTestContent.Hrefs(Answer("/", body)).Single());
    }

    [TestMethod]
    public void Answer_ProtectedLiveProperty_Is403ForItAnd424ForTheRestAndChangesNothing()
    {
        var state = new WebDavState();
        string body = Update(
            "<D:set><D:prop><Z:Authors>x</Z:Authors></D:prop></D:set>"
            + "<D:remove><D:prop><D:getetag/><Z:Other/></D:prop></D:remove>");

        WebDavAnswer answer = Answer("/readme.txt", body, state);

        Assert.AreEqual(207, answer.StatusCode);
        XElement response = WebDavTestContent.ResponseOf(answer, "/readme.txt");
        CollectionAssert.AreEqual(new[] { "getetag" }, WebDavTestContent.PropertyNames(response, Forbidden));
        CollectionAssert.AreEqual(new[] { "Authors", "Other" }, WebDavTestContent.PropertyNames(response, Dependency));
        XElement forbidden = WebDavTestContent.PropstatOf(response, Forbidden);
        Assert.IsNotNull(forbidden.Element(Dav + "error")!.Element(Dav + "cannot-modify-protected-property"));
        CollectionAssert.AreEqual(new[] { Forbidden, Dependency }, response.Elements(Dav + "propstat").Select(propstat => propstat.Element(Dav + "status")!.Value).ToArray());
        Assert.IsEmpty(state.PropertiesOf("/readme.txt"));
    }

    [TestMethod]
    public void Answer_Remove_DropsAProperty()
    {
        var state = new WebDavState();
        Answer("/readme.txt", SetTwoBody, state);

        WebDavAnswer answer = Answer("/readme.txt", Update("<D:remove><D:prop><Z:Authors/></D:prop></D:remove>"), state);

        Assert.AreEqual(207, answer.StatusCode);
        CollectionAssert.AreEqual(new[] { "Authors" }, WebDavTestContent.PropertyNames(WebDavTestContent.ResponseOf(answer, "/readme.txt"), Ok));
        CollectionAssert.AreEqual(new[] { "Copyright-Owner" }, state.PropertiesOf("/readme.txt").Select(property => property.Name.LocalName).ToArray());
    }

    [TestMethod]
    public void Answer_RemoveOfAPropertyNotThere_Succeeds()
    {
        WebDavAnswer answer = Answer("/readme.txt", Update("<D:remove><D:prop><Z:Nothing/></D:prop></D:remove>"));

        CollectionAssert.AreEqual(new[] { "Nothing" }, WebDavTestContent.PropertyNames(WebDavTestContent.ResponseOf(answer, "/readme.txt"), Ok));
    }

    [TestMethod]
    public void Answer_InstructionsRunInOrder_SetThenRemoveLeavesNothing()
    {
        var state = new WebDavState();
        string body = Update("<D:set><D:prop><Z:p>1</Z:p></D:prop></D:set><D:remove><D:prop><Z:p/></D:prop></D:remove>");

        WebDavAnswer answer = Answer("/readme.txt", body, state);

        Assert.AreEqual(207, answer.StatusCode);
        Assert.IsEmpty(state.PropertiesOf("/readme.txt"));
    }

    [TestMethod]
    public void Answer_AValueOverTheLimit_Is507ForItAnd424ForTheRestAndChangesNothing()
    {
        var state = new WebDavState();
        string body = Update(
            "<D:set><D:prop><Z:small>1</Z:small><Z:big>" + new string('x', WebDavState.MaxValueBytes) + "</Z:big></D:prop></D:set>");

        WebDavAnswer answer = Answer("/readme.txt", body, state);

        XElement response = WebDavTestContent.ResponseOf(answer, "/readme.txt");
        CollectionAssert.AreEqual(new[] { "big" }, WebDavTestContent.PropertyNames(response, NoSpace));
        CollectionAssert.AreEqual(new[] { "small" }, WebDavTestContent.PropertyNames(response, Dependency));
        Assert.IsEmpty(state.PropertiesOf("/readme.txt"));
    }

    [TestMethod]
    public void Answer_APropertyInNoNamespace_IsADeadProperty()
    {
        var state = new WebDavState();

        WebDavAnswer answer = Answer("/readme.txt", "<D:propertyupdate xmlns:D=\"DAV:\"><D:set><D:prop><plain xmlns=\"\">1</plain></D:prop></D:set></D:propertyupdate>", state);

        CollectionAssert.AreEqual(new[] { "plain" }, WebDavTestContent.PropertyNames(WebDavTestContent.ResponseOf(answer, "/readme.txt"), Ok));
        Assert.HasCount(1, state.PropertiesOf("/readme.txt"));
    }

    [TestMethod]
    public void Answer_MissingPath_Is404()
    {
        Assert.AreEqual(404, Answer("/missing", SetTwoBody).StatusCode);
    }

    [TestMethod]
    public void Answer_TraversalMalformedAndOverlongPaths_AreRefused()
    {
        Assert.AreEqual(403, Answer("/%2e%2e/x", SetTwoBody).StatusCode);
        Assert.AreEqual(400, Answer("/bad%zz", SetTwoBody).StatusCode);
        Assert.AreEqual(414, Answer("/" + new string('a', WebDavWriteTarget.MaxRequestPathLength), SetTwoBody).StatusCode);
    }

    [TestMethod]
    public void Answer_BodyOverOneMebibyte_Is413()
    {
        var request = new WebDavRequest("/readme.txt", null, new byte[WebDavXml.MaxBodyBytes + 1], WebDavTestContent.Caller);

        Assert.AreEqual(413, new ProppatchAnswerer(WebDavTestContent.Store(), new WebDavState()).Answer(request).StatusCode);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("<not xml")]
    [DataRow("<!DOCTYPE d [<!ENTITY e 'x'>]><D:propertyupdate xmlns:D=\"DAV:\"><D:set><D:prop><Z:p xmlns:Z=\"urn:z\">&e;</Z:p></D:prop></D:set></D:propertyupdate>")]
    [DataRow("<D:propfind xmlns:D=\"DAV:\"><D:allprop/></D:propfind>")]
    [DataRow("<D:propertyupdate xmlns:D=\"DAV:\"/>")]
    [DataRow("<D:propertyupdate xmlns:D=\"DAV:\"><D:set><D:prop/></D:set></D:propertyupdate>")]
    [DataRow("<D:propertyupdate xmlns:D=\"DAV:\"><D:other><D:prop><Z:p xmlns:Z=\"urn:z\"/></D:prop></D:other></D:propertyupdate>")]
    [DataRow("<D:propertyupdate xmlns:D=\"DAV:\"><D:set/></D:propertyupdate>")]
    [DataRow("<D:propertyupdate xmlns:D=\"DAV:\"><D:set><D:other><Z:p xmlns:Z=\"urn:z\"/></D:other></D:set></D:propertyupdate>")]
    [DataRow("<D:propertyupdate xmlns:D=\"DAV:\"><D:set><D:prop><Z:p xmlns:Z=\"urn:z\"/></D:prop><D:prop><Z:q xmlns:Z=\"urn:z\"/></D:prop></D:set></D:propertyupdate>")]
    public void Answer_BodyThatIsNotAPropertyUpdate_Is400(string? body)
    {
        Assert.AreEqual(400, Answer("/readme.txt", body).StatusCode);
    }

    [TestMethod]
    public void Answer_TooDeepOrTooManyProperties_Is400()
    {
        string deep = "<D:propertyupdate xmlns:D=\"DAV:\"><D:set><D:prop><Z:p xmlns:Z=\"urn:z\">"
            + string.Concat(Enumerable.Repeat("<Z:q xmlns:Z=\"urn:z\">", WebDavXml.MaxElementDepth))
            + string.Concat(Enumerable.Repeat("</Z:q>", WebDavXml.MaxElementDepth))
            + "</Z:p></D:prop></D:set></D:propertyupdate>";
        string many = "<D:propertyupdate xmlns:D=\"DAV:\"><D:set><D:prop>"
            + string.Concat(Enumerable.Range(0, ProppatchBodyReader.MaxInstructions + 1).Select(index => "<p" + index + " xmlns=\"urn:z\"/>"))
            + "</D:prop></D:set></D:propertyupdate>";

        Assert.AreEqual(400, Answer("/readme.txt", deep).StatusCode);
        Assert.AreEqual(400, Answer("/readme.txt", many).StatusCode);
    }

    [TestMethod]
    public void Answer_ExactlyTheMostInstructions_IsRefusedByTheStateLimitNotTheReader()
    {
        string many = "<D:propertyupdate xmlns:D=\"DAV:\"><D:remove><D:prop>"
            + string.Concat(Enumerable.Range(0, ProppatchBodyReader.MaxInstructions).Select(index => "<p" + index + " xmlns=\"urn:z\"/>"))
            + "</D:prop></D:remove></D:propertyupdate>";

        Assert.AreEqual(207, Answer("/readme.txt", many).StatusCode);
    }
}
