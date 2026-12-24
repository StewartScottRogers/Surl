using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>The <see cref="WebDavState.Changed"/> event the <c>webdav</c> store publishes from (ADR-0213 decision 6).</summary>
[TestClass]
public sealed class WebDavStateChangeTests
{
    private static readonly XNamespace Test = "urn:test";

    private static DeadPropertyInstruction Set(string name) => new(true, new XElement(Test + name, "secret-value"));

    private static List<WebDavStateChange> Watch(WebDavState state)
    {
        var seen = new List<WebDavStateChange>();
        state.Changed += seen.Add;
        return seen;
    }

    [TestMethod]
    public void KeyOfPath_EncodesEachSegmentAndDropsTheTrailingSlash()
    {
        Assert.AreEqual("/a%20b/c.txt", WebDavState.KeyOfPath("/a b/c.txt/"));
        Assert.AreEqual("/", WebDavState.KeyOfPath("/"));
        Assert.ThrowsExactly<ArgumentNullException>(() => WebDavState.KeyOfPath(null!));
    }

    [TestMethod]
    public void Apply_PublishesWrittenOrSeededNamingTheResourceOnly()
    {
        var state = new WebDavState();
        List<WebDavStateChange> seen = Watch(state);

        state.Apply("/a", [Set("one")]);
        state.Apply("/b", [Set("one")], seeded: true);
        state.Apply("/a", [Set("one"), Set("two")], seeded: false);

        CollectionAssert.AreEqual(
            new[] { new WebDavStateChange(WebDavChangeKind.Written, "/a"), new WebDavStateChange(WebDavChangeKind.Seeded, "/b"), new WebDavStateChange(WebDavChangeKind.Written, "/a") },
            seen);
    }

    [TestMethod]
    public void Apply_ARefusedInstruction_PublishesNothing()
    {
        var state = new WebDavState();
        List<WebDavStateChange> seen = Watch(state);

        Assert.AreEqual(0, state.Apply("/a", [new DeadPropertyInstruction(true, new XElement(Test + "big", new string('x', WebDavState.MaxValueBytes)))]));

        Assert.IsEmpty(seen);
    }

    [TestMethod]
    public void DropTree_PublishesDeletedForEachResourceAndEachLockDropped_AndNothingForAMissingOne()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        state.Apply("/d", [Set("one")]);
        state.Apply("/d/f", [Set("one")]);
        state.Locks.TryGrant("/d/g", true, false, null, null, 60, out _);
        List<WebDavStateChange> seen = Watch(state);

        state.DropTree("/d");
        state.DropTree("/nothing");

        CollectionAssert.AreEquivalent(
            new[] { "/d", "/d/f", "/d/g" },
            seen.Select(change => change.Path).ToArray());
        Assert.IsTrue(seen.All(change => change.Kind == WebDavChangeKind.Deleted));
    }

    [TestMethod]
    public void CopyProperties_PublishesWrittenForTheCopyOnly_AndNothingWhenThereWasNothingToCopy()
    {
        var state = new WebDavState();
        state.Apply("/a", [Set("one")]);
        List<WebDavStateChange> seen = Watch(state);

        state.CopyProperties("/a", "/b");
        state.CopyProperties("/none", "/c");

        CollectionAssert.AreEqual(new[] { new WebDavStateChange(WebDavChangeKind.Written, "/b") }, seen);
    }

    [TestMethod]
    public void MoveProperties_PublishesDeletedForTheOldKeyAndWrittenForTheNew()
    {
        var state = new WebDavState();
        state.Apply("/a", [Set("one")]);
        List<WebDavStateChange> seen = Watch(state);

        state.MoveProperties("/a", "/b");

        CollectionAssert.AreEqual(
            new[] { new WebDavStateChange(WebDavChangeKind.Deleted, "/a"), new WebDavStateChange(WebDavChangeKind.Written, "/b") },
            seen);
    }

    [TestMethod]
    public void Locks_PublishWrittenWhenGrantedAndRefreshed_AndDeletedWhenReleasedOrExpired_NeverAToken()
    {
        (WebDavState state, ManualTimeProvider clock) = LockTestKit.NewState();
        List<WebDavStateChange> seen = Watch(state);

        state.Locks.TryGrant("/a", true, false, null, "alice", 60, out WebDavLock? first);
        state.Locks.Refresh("/a", [first!.Token], 60);
        state.Locks.Release("/a", first.Token, "alice");
        state.Locks.TryGrant("/b", true, false, null, "alice", 10, out _);
        clock.Advance(TimeSpan.FromSeconds(11));
        state.Locks.All();

        CollectionAssert.AreEqual(
            new[]
            {
                new WebDavStateChange(WebDavChangeKind.Written, "/a"),
                new WebDavStateChange(WebDavChangeKind.Written, "/a"),
                new WebDavStateChange(WebDavChangeKind.Deleted, "/a"),
                new WebDavStateChange(WebDavChangeKind.Written, "/b"),
                new WebDavStateChange(WebDavChangeKind.Deleted, "/b"),
            },
            seen);
    }

    [TestMethod]
    public void DropTree_OfAnExchange_NamesItForALiveLockAndNoExchangeForAnExpiredOne()
    {
        (WebDavState state, ManualTimeProvider clock) = LockTestKit.NewState();
        state.Locks.TryGrant("/d/old", true, false, null, null, 10, out _);
        state.Locks.TryGrant("/d/live", true, false, null, null, 60, out _);
        clock.Advance(TimeSpan.FromSeconds(11));
        List<WebDavStateChange> seen = Watch(state);

        state.DropTree("/d", exchangeId: 4);

        CollectionAssert.AreEqual(
            new[] { new WebDavStateChange(WebDavChangeKind.Deleted, "/d/old"), new WebDavStateChange(WebDavChangeKind.Deleted, "/d/live", 4) },
            seen);
    }

    [TestMethod]
    public void ReleaseByToken_FreesALockWhoeverMadeIt_AndAnUnknownTokenIsFalse()
    {
        (WebDavState state, _) = LockTestKit.NewState();
        state.Locks.TryGrant("/a", true, false, null, "alice", 60, out WebDavLock? held);
        List<WebDavStateChange> seen = Watch(state);

        Assert.IsFalse(state.Locks.ReleaseByToken("urn:uuid:nope"));
        Assert.IsTrue(state.Locks.ReleaseByToken(held!.Token));

        CollectionAssert.AreEqual(new[] { new WebDavStateChange(WebDavChangeKind.Deleted, "/a") }, seen);
        Assert.IsEmpty(state.Locks.All());
        Assert.ThrowsExactly<ArgumentNullException>(() => state.Locks.ReleaseByToken(null!));
    }
}
