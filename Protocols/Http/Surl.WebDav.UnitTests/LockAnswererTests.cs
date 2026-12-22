using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

[TestClass]
public sealed class LockAnswererTests
{
    private static readonly XNamespace Dav = "DAV:";

    private static Task<WebDavAnswer> LockAsync(ContentStore store, WebDavState state, WebDavRequest request) =>
        new LockAnswerer(store, state).AnswerAsync(request, CancellationToken.None);

    private static XElement ActiveLockOf(WebDavAnswer answer) =>
        WebDavTestContent.Parse(answer).Root!.Element(Dav + "lockdiscovery")!.Element(Dav + "activelock")!;

    [TestMethod]
    public async Task ArgumentsAreChecked()
    {
        WebDavState state = LockTestKit.NewState().State;

        Assert.ThrowsExactly<ArgumentNullException>(() => new LockAnswerer(null!, state));
        Assert.ThrowsExactly<ArgumentNullException>(() => new LockAnswerer(LockTestKit.Uploads(), null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new LockAnswerer(LockTestKit.Uploads(), state).AnswerAsync(null!, CancellationToken.None));
    }

    [TestMethod]
    public async Task Answer_ExclusiveLockOfAFile_Is200WithLockDiscoveryAndLockToken()
    {
        (WebDavState state, _) = LockTestKit.NewState();

        WebDavAnswer answer = await LockAsync(LockTestKit.Uploads(), state, LockTestKit.Request("/readme.txt", LockTestKit.ExclusiveBody, timeout: "Second-60"));

        Assert.AreEqual(200, answer.StatusCode);
        Assert.AreEqual("application/xml; charset=utf-8", WebDavTestContent.FieldOf(answer, "Content-Type"));
        Assert.AreEqual(answer.Body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), WebDavTestContent.FieldOf(answer, "Content-Length"));
        XElement active = ActiveLockOf(answer);
        string token = LockTestKit.TokenOf(answer);
        Assert.AreEqual(token, active.Element(Dav + "locktoken")!.Element(Dav + "href")!.Value);
        Assert.AreEqual("Second-60", active.Element(Dav + "timeout")!.Value);
        Assert.AreEqual("0", active.Element(Dav + "depth")!.Value);
        Assert.AreEqual("http://example.org/~ejw/contact.html", active.Element(Dav + "owner")!.Element(Dav + "href")!.Value);
        Assert.AreEqual("alice", state.Locks.All().Single().Account);
    }

    [TestMethod]
    public async Task Answer_NoTimeout_GrantsTheDefaultSecondsOnTheInjectedClock()
    {
        (WebDavState state, _) = LockTestKit.NewState();

        WebDavAnswer answer = await LockAsync(LockTestKit.Uploads(), state, LockTestKit.Request("/readme.txt", LockTestKit.SharedBody));

        Assert.AreEqual("Second-600", ActiveLockOf(answer).Element(Dav + "timeout")!.Value);
        Assert.AreEqual(LockTestKit.Start.AddSeconds(600), state.Locks.All().Single().Expires);
    }

    [TestMethod]
    public async Task Answer_ASecondExclusiveLock_Is423NamingTheResource()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();
        await LockAsync(store, state, LockTestKit.Request("/readme.txt", LockTestKit.ExclusiveBody));

        WebDavAnswer answer = await LockAsync(store, state, LockTestKit.Request("/readme.txt", LockTestKit.ExclusiveBody));

        Assert.AreEqual(423, answer.StatusCode);
        Assert.AreEqual("/readme.txt", WebDavTestContent.Parse(answer).Root!.Element(Dav + "lock-token-submitted")!.Element(Dav + "href")!.Value);
        Assert.AreEqual(1, state.Locks.All().Count);
    }

    [TestMethod]
    public async Task Answer_SharedLocksShareAndExclusiveOverSharedIs423()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();

        WebDavAnswer first = await LockAsync(store, state, LockTestKit.Request("/readme.txt", LockTestKit.SharedBody));
        WebDavAnswer second = await LockAsync(store, state, LockTestKit.Request("/readme.txt", LockTestKit.SharedBody));
        WebDavAnswer exclusive = await LockAsync(store, state, LockTestKit.Request("/readme.txt", LockTestKit.ExclusiveBody));

        Assert.AreEqual(200, first.StatusCode);
        Assert.AreEqual(200, second.StatusCode);
        Assert.AreNotEqual(LockTestKit.TokenOf(first), LockTestKit.TokenOf(second));
        Assert.AreEqual(423, exclusive.StatusCode);
    }

    [TestMethod]
    public async Task Answer_DepthOnAFolderAndAFile()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();

        WebDavAnswer deep = await LockAsync(store, state, LockTestKit.Request("/docs", LockTestKit.SharedBody));
        WebDavAnswer shallow = await LockAsync(store, state, LockTestKit.Request("/docs/", LockTestKit.SharedBody, depth: "0"));
        WebDavAnswer file = await LockAsync(store, state, LockTestKit.Request("/readme.txt", LockTestKit.SharedBody, depth: "infinity"));

        Assert.AreEqual("infinity", ActiveLockOf(deep).Element(Dav + "depth")!.Value);
        Assert.AreEqual("0", ActiveLockOf(shallow).Element(Dav + "depth")!.Value);
        Assert.AreEqual("0", ActiveLockOf(file).Element(Dav + "depth")!.Value);
    }

    [TestMethod]
    [DataRow("1")]
    [DataRow("bogus")]
    public async Task Answer_ADepthOfNeitherZeroNorInfinity_Is400(string depth)
    {
        WebDavAnswer answer = await LockAsync(LockTestKit.Uploads(), LockTestKit.NewState().State, LockTestKit.Request("/docs", LockTestKit.SharedBody, depth: depth));

        Assert.AreEqual(400, answer.StatusCode);
    }

    [TestMethod]
    public async Task Answer_RefreshByToken_ExtendsTheTimeoutOnTheClockAndSendsNoLockToken()
    {
        (WebDavState state, ManualTimeProvider clock) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();
        WebDavAnswer made = await LockAsync(store, state, LockTestKit.Request("/readme.txt", LockTestKit.ExclusiveBody, timeout: "Second-10"));
        string token = LockTestKit.TokenOf(made);
        clock.Advance(TimeSpan.FromSeconds(8));

        WebDavAnswer refreshed = await LockAsync(store, state, LockTestKit.Request("/readme.txt", ifField: "(<" + token + ">)", timeout: "Second-100"));
        clock.Advance(TimeSpan.FromSeconds(50));

        Assert.AreEqual(200, refreshed.StatusCode);
        Assert.IsFalse(refreshed.Fields.Any(field => field.Key == "Lock-Token"));
        Assert.AreEqual(token, ActiveLockOf(refreshed).Element(Dav + "locktoken")!.Element(Dav + "href")!.Value);
        Assert.AreEqual("Second-100", ActiveLockOf(refreshed).Element(Dav + "timeout")!.Value);
        Assert.AreEqual(token, state.Locks.All().Single().Token);
    }

    [TestMethod]
    public async Task Answer_WithoutARefreshTheLockExpires()
    {
        (WebDavState state, ManualTimeProvider clock) = LockTestKit.NewState();
        await LockAsync(LockTestKit.Uploads(), state, LockTestKit.Request("/readme.txt", LockTestKit.ExclusiveBody, timeout: "Second-10"));

        clock.Advance(TimeSpan.FromSeconds(11));

        Assert.IsEmpty(state.Locks.All());
    }

    [TestMethod]
    public async Task Answer_RefreshThatCannotGo()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();
        await LockAsync(store, state, LockTestKit.Request("/readme.txt", LockTestKit.ExclusiveBody));

        Assert.AreEqual(400, (await LockAsync(store, state, LockTestKit.Request("/readme.txt"))).StatusCode);
        Assert.AreEqual(400, (await LockAsync(store, state, LockTestKit.Request("/readme.txt", ifField: "(bad"))).StatusCode);
        Assert.AreEqual(412, (await LockAsync(store, state, LockTestKit.Request("/readme.txt", ifField: "(<urn:uuid:other>)"))).StatusCode);
        Assert.AreEqual(404, (await LockAsync(store, state, LockTestKit.Request("/missing.txt", ifField: "(<urn:uuid:other>)"))).StatusCode);
    }

    [TestMethod]
    public async Task Answer_AMissingPath_MakesAnEmptyFileAndLocksIt()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();

        WebDavAnswer answer = await LockAsync(store, state, LockTestKit.Request("/new.txt", LockTestKit.ExclusiveBody));

        Assert.AreEqual(201, answer.StatusCode);
        StringAssert.StartsWith(WebDavTestContent.FieldOf(answer, "Lock-Token"), "<urn:uuid:");
        Assert.AreEqual(0, store.GetEntryStatus(store.MapRequestPathForCaller("/new.txt", LockTestKit.Alice))!.Length);
        Assert.AreEqual("/new.txt", state.Locks.All().Single().Key);
    }

    [TestMethod]
    public async Task Answer_AMissingPathThatCannotBeMade_IsRefusedAndLeavesNoLock()
    {
        (WebDavState state, _) = LockTestKit.NewState();

        WebDavAnswer readOnly = await LockAsync(WebDavTestContent.Store(), state, LockTestKit.Request("/new.txt", LockTestKit.ExclusiveBody));
        WebDavAnswer noFolder = await LockAsync(LockTestKit.Uploads(), state, LockTestKit.Request("/nodir/new.txt", LockTestKit.ExclusiveBody));
        WebDavAnswer full = await LockAsync(LockTestKit.Uploads(new OutOfSpaceFaultPlan()), state, LockTestKit.Request("/new.txt", LockTestKit.ExclusiveBody));

        Assert.AreEqual(403, readOnly.StatusCode);
        Assert.AreEqual(409, noFolder.StatusCode);
        Assert.AreEqual(507, full.StatusCode);
        Assert.IsEmpty(state.Locks.All());
    }

    [TestMethod]
    public async Task Answer_AMissingPathInALockedFolder_NeedsTheFoldersToken()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();
        string token = LockTestKit.TokenOf(await LockAsync(store, state, LockTestKit.Request("/docs", LockTestKit.ExclusiveBody, depth: "0")));

        WebDavAnswer without = await LockAsync(store, state, LockTestKit.Request("/docs/new.txt", LockTestKit.ExclusiveBody));
        WebDavAnswer with = await LockAsync(store, state, LockTestKit.Request("/docs/new.txt", LockTestKit.SharedBody, ifField: "(<" + token + ">)"));

        Assert.AreEqual(423, without.StatusCode);
        Assert.AreEqual(201, with.StatusCode);
    }

    [TestMethod]
    public async Task Answer_AMissingPathThatAnExclusiveLockAlreadyNames_Is423AndMakesNoFile()
    {
        WebDavState state = LockTestKit.NewState().State;
        ContentStore store = LockTestKit.Uploads();
        state.Locks.TryGrant("/ghost.txt", true, false, null, "bob", 60, out _);

        WebDavAnswer answer = await LockAsync(store, state, LockTestKit.Request("/ghost.txt", LockTestKit.SharedBody));

        Assert.AreEqual(423, answer.StatusCode);
        Assert.IsNull(store.GetEntryStatus(store.MapRequestPathForCaller("/ghost.txt", LockTestKit.Alice)));
    }

    [TestMethod]
    public async Task Answer_AMissingPathWhenTheTableIsFull_Is507AndMakesNoFile()
    {
        WebDavState state = LockTestKit.NewState().State;
        ContentStore store = LockTestKit.Uploads();
        for (int i = 0; i < WebDavLockTable.MaxLocks; i++)
        {
            state.Locks.TryGrant("/f" + i, false, false, null, null, 60, out _);
        }

        WebDavAnswer answer = await LockAsync(store, state, LockTestKit.Request("/ghost.txt", LockTestKit.SharedBody));

        Assert.AreEqual(507, answer.StatusCode);
        Assert.IsNull(store.GetEntryStatus(store.MapRequestPathForCaller("/ghost.txt", LockTestKit.Alice)));
    }

    [TestMethod]
    public async Task Answer_TooManyLocks_Is507()
    {
        WebDavState state = LockTestKit.NewState().State;
        for (int i = 0; i < WebDavLockTable.MaxLocks; i++)
        {
            state.Locks.TryGrant("/f" + i, false, false, null, null, 60, out _);
        }

        WebDavAnswer answer = await LockAsync(LockTestKit.Uploads(), state, LockTestKit.Request("/readme.txt", LockTestKit.SharedBody));

        Assert.AreEqual(507, answer.StatusCode);
    }

    [TestMethod]
    public async Task Answer_BadRequests()
    {
        WebDavState state = LockTestKit.NewState().State;
        ContentStore store = LockTestKit.Uploads();

        Assert.AreEqual(400, (await LockAsync(store, state, LockTestKit.Request("/readme.txt", "<not-lockinfo/>"))).StatusCode);
        Assert.AreEqual(403, (await LockAsync(store, state, LockTestKit.Request("/%2e%2e/x", LockTestKit.SharedBody))).StatusCode);
        Assert.AreEqual(414, (await LockAsync(store, state, LockTestKit.Request("/" + new string('a', 3000), LockTestKit.SharedBody))).StatusCode);
        var big = new WebDavRequest("/readme.txt", null, new byte[WebDavXml.MaxBodyBytes + 1], LockTestKit.Alice);
        Assert.AreEqual(413, (await LockAsync(store, state, big)).StatusCode);
        Assert.IsEmpty(state.Locks.All());
    }

    private static string[] StatusLinesOf(WebDavAnswer answer) =>
        [.. WebDavTestContent.Parse(answer).Root!.Elements(Dav + "response").Select(response => response.Element(Dav + "href")!.Value + " " + response.Element(Dav + "status")!.Value)];

    [TestMethod]
    public async Task Answer_ADeepLockOnAFolderWhoseMemberIsLocked_Is207NamingTheMemberWith423AndTheFolderWith424()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();
        state.Locks.TryGrant("/docs/note.md", true, false, null, "bob", 60, out _);

        WebDavAnswer answer = await LockAsync(store, state, LockTestKit.Request("/docs", LockTestKit.ExclusiveBody, depth: "infinity"));

        Assert.AreEqual(207, answer.StatusCode);
        Assert.AreEqual("application/xml; charset=utf-8", WebDavTestContent.FieldOf(answer, "Content-Type"));
        Assert.AreEqual(answer.Body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), WebDavTestContent.FieldOf(answer, "Content-Length"));
        CollectionAssert.AreEqual(
            new[] { "/docs/note.md HTTP/1.1 423 Locked", "/docs/ HTTP/1.1 424 Failed Dependency" },
            StatusLinesOf(answer));
        Assert.AreEqual(1, state.Locks.All().Count);
    }

    [TestMethod]
    public async Task Answer_ADeepLockWhoseTwoMembersAreLocked_NamesEachOnceWith423()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();
        state.Locks.TryGrant("/docs/a", false, false, null, "bob", 60, out _);
        state.Locks.TryGrant("/docs/a", false, false, null, "carol", 60, out _);
        state.Locks.TryGrant("/docs/b", true, false, null, "bob", 60, out _);

        WebDavAnswer answer = await LockAsync(store, state, LockTestKit.Request("/docs", LockTestKit.ExclusiveBody));

        CollectionAssert.AreEqual(
            new[] { "/docs/a HTTP/1.1 423 Locked", "/docs/b HTTP/1.1 423 Locked", "/docs/ HTTP/1.1 424 Failed Dependency" },
            StatusLinesOf(answer));
        Assert.AreEqual(3, state.Locks.All().Count);
    }

    [TestMethod]
    public async Task Answer_ADeepLockWhenTheFolderItselfOrItsParentIsLockedAsWell_StaysAPlain423()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();
        state.Locks.TryGrant("/docs/note.md", true, false, null, "bob", 60, out _);
        state.Locks.TryGrant("/docs", false, false, null, "bob", 60, out _);

        WebDavAnswer onFolder = await LockAsync(store, state, LockTestKit.Request("/docs", LockTestKit.ExclusiveBody));
        (WebDavState parentState, _) = LockTestKit.NewState();
        parentState.Locks.TryGrant("/", true, true, null, "bob", 60, out _);
        WebDavAnswer underParent = await LockAsync(store, parentState, LockTestKit.Request("/docs", LockTestKit.ExclusiveBody));

        Assert.AreEqual(423, onFolder.StatusCode);
        Assert.AreEqual("/docs", WebDavTestContent.Parse(onFolder).Root!.Element(Dav + "lock-token-submitted")!.Element(Dav + "href")!.Value);
        Assert.AreEqual(423, underParent.StatusCode);
        Assert.AreEqual("/docs", WebDavTestContent.Parse(underParent).Root!.Element(Dav + "lock-token-submitted")!.Element(Dav + "href")!.Value);
    }

    [TestMethod]
    public async Task Answer_AShallowLockOnAFolderWhoseMemberIsLocked_IsGranted()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        state.Locks.TryGrant("/docs/note.md", true, false, null, "bob", 60, out _);

        WebDavAnswer answer = await LockAsync(LockTestKit.Uploads(), state, LockTestKit.Request("/docs", LockTestKit.ExclusiveBody, depth: "0"));

        Assert.AreEqual(200, answer.StatusCode);
    }
}
