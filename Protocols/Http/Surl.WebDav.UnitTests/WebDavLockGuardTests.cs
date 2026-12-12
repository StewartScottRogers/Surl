using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

[TestClass]
public sealed class WebDavLockGuardTests
{
    private const string PropertyUpdate =
        "<D:propertyupdate xmlns:D=\"DAV:\" xmlns:Z=\"urn:z\"><D:set><D:prop><Z:p>1</Z:p></D:prop></D:set></D:propertyupdate>";

    private static readonly XNamespace Dav = "DAV:";

    private static string Lock(WebDavState state, string key, bool exclusive = true, bool deep = false, int seconds = 600)
    {
        state.Locks.TryGrant(key, exclusive, deep, null, "alice", seconds, out WebDavLock? granted);
        return granted!.Token;
    }

    private static string Submit(string token) => "(<" + token + ">)";

    [TestMethod]
    public void ArgumentsAreChecked()
    {
        WebDavState state = LockTestKit.NewState().State;

        Assert.ThrowsExactly<ArgumentNullException>(() => new WebDavLockGuard(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WebDavLockGuard(state).RefusalOf(null!, WebDavWriteKind.ChangesResource, null));
    }

    [TestMethod]
    public void RefusalOf_NothingLockedAndNoIfField_LetsTheWriteGo()
    {
        var guard = new WebDavLockGuard(LockTestKit.NewState().State);

        Assert.IsNull(guard.RefusalOf(LockTestKit.Request("/a"), WebDavWriteKind.ChangesResource, null));
    }

    [TestMethod]
    public void RefusalOf_ALockedResourceWithoutTheToken_Is423WithLockTokenSubmitted()
    {
        WebDavState state = LockTestKit.NewState().State;
        Lock(state, "/a");
        var guard = new WebDavLockGuard(state);

        WebDavAnswer answer = guard.RefusalOf(LockTestKit.Request("/a"), WebDavWriteKind.ChangesResource, null)!;

        Assert.AreEqual(423, answer.StatusCode);
        Assert.AreEqual("/a", WebDavTestContent.Parse(answer).Root!.Element(Dav + "lock-token-submitted")!.Element(Dav + "href")!.Value);
    }

    [TestMethod]
    public void RefusalOf_TheTokenInIf_LetsTheWriteGo()
    {
        WebDavState state = LockTestKit.NewState().State;
        string token = Lock(state, "/a");
        var guard = new WebDavLockGuard(state);

        Assert.IsNull(guard.RefusalOf(LockTestKit.Request("/a", ifField: Submit(token)), WebDavWriteKind.ChangesResource, null));
        Assert.IsNull(guard.RefusalOf(LockTestKit.Request("/a", ifField: "</a> " + Submit(token)), WebDavWriteKind.ChangesResource, null));
    }

    [TestMethod]
    public void RefusalOf_ATokenThatIsNoLockOfTheResource_Is412()
    {
        WebDavState state = LockTestKit.NewState().State;
        Lock(state, "/a");
        var guard = new WebDavLockGuard(state);

        WebDavAnswer answer = guard.RefusalOf(LockTestKit.Request("/a", ifField: "(<urn:uuid:other>)"), WebDavWriteKind.ChangesResource, null)!;

        Assert.AreEqual(412, answer.StatusCode);
    }

    [TestMethod]
    public void RefusalOf_AMalformedIf_Is400()
    {
        var guard = new WebDavLockGuard(LockTestKit.NewState().State);

        Assert.AreEqual(400, guard.RefusalOf(LockTestKit.Request("/a", ifField: "nonsense"), WebDavWriteKind.ChangesResource, null)!.StatusCode);
    }

    [TestMethod]
    public void RefusalOf_AnIfTaggedWithAnotherResource_DoesNotSubmitTheToken()
    {
        WebDavState state = LockTestKit.NewState().State;
        string token = Lock(state, "/a");
        var guard = new WebDavLockGuard(state);

        WebDavAnswer answer = guard.RefusalOf(LockTestKit.Request("/a", ifField: "</b> " + Submit(token)), WebDavWriteKind.ChangesResource, null)!;

        Assert.AreEqual(423, answer.StatusCode);
    }

    [TestMethod]
    public void RefusalOf_AnEntityTag_MustBeTheCurrentOne()
    {
        WebDavState state = LockTestKit.NewState().State;
        string token = Lock(state, "/a");
        var guard = new WebDavLockGuard(state);
        WebDavRequest request = LockTestKit.Request("/a", ifField: "(<" + token + "> [\"v1\"])");

        Assert.IsNull(guard.RefusalOf(request, WebDavWriteKind.ChangesResource, "\"v1\""));
        Assert.AreEqual(412, guard.RefusalOf(request, WebDavWriteKind.ChangesResource, "\"v2\"")!.StatusCode);
    }

    [TestMethod]
    public void RefusalOf_AnEntityTagAloneOnAnUnlockedResource_IsAPrecondition()
    {
        var guard = new WebDavLockGuard(LockTestKit.NewState().State);
        WebDavRequest request = LockTestKit.Request("/a", ifField: "([\"v1\"])");

        Assert.IsNull(guard.RefusalOf(request, WebDavWriteKind.ChangesResource, "\"v1\""));
        Assert.AreEqual(412, guard.RefusalOf(request, WebDavWriteKind.ChangesResource, null)!.StatusCode);
    }

    [TestMethod]
    public void RefusalOf_EveryLockInTheWayNeedsItsToken()
    {
        WebDavState state = LockTestKit.NewState().State;
        string above = Lock(state, "/d", exclusive: false, deep: true);
        string below = Lock(state, "/d/e", exclusive: false);
        var guard = new WebDavLockGuard(state);

        WebDavAnswer onlyAbove = guard.RefusalOf(LockTestKit.Request("/d", ifField: Submit(above)), WebDavWriteKind.RemovesTree, null)!;
        WebDavAnswer both = guard.RefusalOf(LockTestKit.Request("/d", ifField: Submit(above) + " " + Submit(below)), WebDavWriteKind.RemovesTree, null)!;

        Assert.AreEqual(423, onlyAbove.StatusCode);
        StringAssert.Contains(System.Text.Encoding.UTF8.GetString(onlyAbove.Body), "/d/e");
        Assert.IsNull(both);
        Assert.IsNull(guard.RefusalOf(LockTestKit.Request("/d", ifField: Submit(above)), WebDavWriteKind.ChangesResource, null));
    }

    [TestMethod]
    public void RefusalOf_AMemberOfALockedFolder_NeedsTheFoldersToken()
    {
        WebDavState state = LockTestKit.NewState().State;
        string token = Lock(state, "/d");
        var guard = new WebDavLockGuard(state);

        Assert.AreEqual(423, guard.RefusalOf(LockTestKit.Request("/d/new"), WebDavWriteKind.AddsMember, null)!.StatusCode);
        Assert.IsNull(guard.RefusalOf(LockTestKit.Request("/d/new", ifField: Submit(token)), WebDavWriteKind.AddsMember, null));
        Assert.IsNull(guard.RefusalOf(LockTestKit.Request("/d/existing"), WebDavWriteKind.ChangesResource, null));
    }

    [TestMethod]
    public void Delete_OfALockedFile_Is423WithoutTheTokenAndDropsTheLockWithIt()
    {
        WebDavState state = LockTestKit.NewState().State;
        ContentStore store = LockTestKit.Uploads();
        string token = Lock(state, "/readme.txt");
        var answerer = new DeleteAnswerer(store, state);

        WebDavAnswer without = answerer.Answer(LockTestKit.Request("/readme.txt"), CancellationToken.None);
        WebDavAnswer with = answerer.Answer(LockTestKit.Request("/readme.txt", ifField: Submit(token)), CancellationToken.None);

        Assert.AreEqual(423, without.StatusCode);
        Assert.AreEqual(204, with.StatusCode);
        Assert.IsEmpty(state.Locks.All());
    }

    [TestMethod]
    public void Delete_OfAFolderHoldingALockedMember_Is423UntilTheTokenIsSubmitted()
    {
        WebDavState state = LockTestKit.NewState().State;
        ContentStore store = LockTestKit.Uploads();
        string token = Lock(state, "/docs/note.md");
        var answerer = new DeleteAnswerer(store, state);

        WebDavAnswer without = answerer.Answer(LockTestKit.Request("/docs"), CancellationToken.None);
        WebDavAnswer with = answerer.Answer(LockTestKit.Request("/docs", ifField: Submit(token)), CancellationToken.None);

        Assert.AreEqual(423, without.StatusCode);
        Assert.AreEqual(204, with.StatusCode);
        Assert.IsNull(store.GetEntryStatus(store.MapRequestPathForCaller("/docs", LockTestKit.Alice)));
    }

    [TestMethod]
    public void Delete_WithNoStateStaysUnguarded()
    {
        WebDavAnswer answer = new DeleteAnswerer(LockTestKit.Uploads()).Answer(LockTestKit.Request("/readme.txt"), CancellationToken.None);

        Assert.AreEqual(204, answer.StatusCode);
    }

    [TestMethod]
    public void Mkcol_InsideALockedFolder_Is423WithoutTheToken()
    {
        WebDavState state = LockTestKit.NewState().State;
        ContentStore store = LockTestKit.Uploads();
        string token = Lock(state, "/docs", deep: true);
        var answerer = new MkcolAnswerer(store, state);

        WebDavAnswer without = answerer.Answer(LockTestKit.Request("/docs/sub"));
        WebDavAnswer with = answerer.Answer(LockTestKit.Request("/docs/sub", ifField: Submit(token)));

        Assert.AreEqual(423, without.StatusCode);
        Assert.AreEqual(201, with.StatusCode);
    }

    [TestMethod]
    public void Proppatch_OfALockedResource_Is423WithoutTheTokenAndWorksWithIt()
    {
        WebDavState state = LockTestKit.NewState().State;
        ContentStore store = LockTestKit.Uploads();
        string token = Lock(state, "/readme.txt");
        var answerer = new ProppatchAnswerer(store, state);

        WebDavAnswer without = answerer.Answer(LockTestKit.Request("/readme.txt", PropertyUpdate));
        WebDavAnswer with = answerer.Answer(LockTestKit.Request("/readme.txt", PropertyUpdate, ifField: Submit(token)));

        Assert.AreEqual(423, without.StatusCode);
        Assert.AreEqual(207, with.StatusCode);
        Assert.AreEqual(1, state.PropertiesOf("/readme.txt").Count);
    }

    [TestMethod]
    public void Proppatch_AfterTheLockExpires_IsNoLongerBlocked()
    {
        (WebDavState state, ManualTimeProvider clock) = LockTestKit.NewState();
        Lock(state, "/readme.txt", seconds: 30);
        var answerer = new ProppatchAnswerer(LockTestKit.Uploads(), state);
        Assert.AreEqual(423, answerer.Answer(LockTestKit.Request("/readme.txt", PropertyUpdate)).StatusCode);

        clock.Advance(TimeSpan.FromSeconds(30));

        Assert.AreEqual(207, answerer.Answer(LockTestKit.Request("/readme.txt", PropertyUpdate)).StatusCode);
    }

    [TestMethod]
    public void Propfind_ReportsSupportedLockAndLockDiscoveryOfEachResource()
    {
        WebDavState state = LockTestKit.NewState().State;
        ContentStore store = LockTestKit.Uploads();
        string token = Lock(state, "/docs", deep: true);
        var answerer = new PropfindAnswerer(store, state);

        WebDavAnswer answer = answerer.Answer(WebDavTestContent.Request("/docs", "1"), CancellationToken.None);

        XElement folder = WebDavTestContent.ResponseOf(answer, "/docs/");
        XElement discovery = WebDavTestContent.Property(folder, "HTTP/1.1 200 OK", "lockdiscovery");
        Assert.AreEqual(token, discovery.Element(Dav + "activelock")!.Element(Dav + "locktoken")!.Element(Dav + "href")!.Value);
        Assert.AreEqual(2, WebDavTestContent.Property(folder, "HTTP/1.1 200 OK", "supportedlock").Elements(Dav + "lockentry").Count());
        XElement member = WebDavTestContent.ResponseOf(answer, "/docs/note.md");
        Assert.AreEqual(token, WebDavTestContent.Property(member, "HTTP/1.1 200 OK", "lockdiscovery").Descendants(Dav + "locktoken").Single().Value.Trim());
    }

    [TestMethod]
    public void Propfind_OfAnUnlockedResource_HasAnEmptyLockDiscoveryAndNoneWithoutState()
    {
        ContentStore store = LockTestKit.Uploads();
        var withState = new PropfindAnswerer(store, LockTestKit.NewState().State);
        var without = new PropfindAnswerer(store);
        string names = "<D:propfind xmlns:D=\"DAV:\"><D:prop><D:lockdiscovery/><D:supportedlock/></D:prop></D:propfind>";

        WebDavAnswer a = withState.Answer(WebDavTestContent.Request("/readme.txt", "0", names), CancellationToken.None);
        WebDavAnswer b = without.Answer(WebDavTestContent.Request("/readme.txt", "0", names), CancellationToken.None);

        Assert.IsEmpty(WebDavTestContent.Property(WebDavTestContent.ResponseOf(a, "/readme.txt"), "HTTP/1.1 200 OK", "lockdiscovery").Elements());
        CollectionAssert.AreEqual(
            new[] { "lockdiscovery", "supportedlock" },
            WebDavTestContent.PropertyNames(WebDavTestContent.ResponseOf(b, "/readme.txt"), "HTTP/1.1 404 Not Found"));
    }
}
