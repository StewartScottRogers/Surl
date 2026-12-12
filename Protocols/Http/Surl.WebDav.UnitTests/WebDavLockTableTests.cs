using System.Text.RegularExpressions;

namespace Surl.WebDav;

[TestClass]
public sealed class WebDavLockTableTests
{
    private static WebDavLock Grant(WebDavLockTable table, string key, bool exclusive = true, bool deep = false, string? account = "alice", int seconds = 60)
    {
        Assert.AreEqual(WebDavLockGrant.Granted, table.TryGrant(key, exclusive, deep, null, account, seconds, out WebDavLock? granted));
        return granted!;
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        WebDavLockTable table = LockTestKit.NewState().State.Locks;

        Assert.ThrowsExactly<ArgumentNullException>(() => table.TryGrant(null!, true, false, null, null, 1, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.Refresh(null!, [], 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.Refresh("/a", null!, 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.Release(null!, "t", null));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.Release("/a", null!, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.LocksCovering(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.LocksBlocking(null!, WebDavWriteKind.ChangesResource));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.DropTree(null!));
    }

    [TestMethod]
    public void TryGrant_MakesAUrnUuidVersion4TokenAndAnExpiryOnTheInjectedClock()
    {
        (WebDavState state, _) = LockTestKit.NewState();

        WebDavLock made = Grant(state.Locks, "/a.txt", seconds: 90);

        StringAssert.Matches(made.Token, new Regex("^urn:uuid:[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$"));
        Assert.AreEqual(LockTestKit.Start.AddSeconds(90), made.Expires);
        Assert.AreEqual(LockTestKit.Start, state.Locks.Now);
    }

    [TestMethod]
    public void TryGrant_TwoRunsWithTheSameSeed_GiveTheSameTokensAndAnotherSeedGivesOthers()
    {
        string[] first = [.. Enumerable.Range(0, 3).Select(i => Grant(LockTestKit.NewState(7).State.Locks, "/" + i).Token)];
        (WebDavState again, _) = LockTestKit.NewState(7);
        string[] second = [.. Enumerable.Range(0, 3).Select(i => Grant(again.Locks, "/" + i).Token)];
        (WebDavState other, _) = LockTestKit.NewState(8);

        Assert.AreEqual(first[0], second[0]);
        Assert.AreNotEqual(second[0], second[1]);
        Assert.AreNotEqual(first[0], Grant(other.Locks, "/0").Token);
    }

    [TestMethod]
    public void DefaultState_UsesTheSystemClockAndRandom()
    {
        var state = new WebDavState();

        WebDavLock made = Grant(state.Locks, "/a", seconds: 5);

        StringAssert.StartsWith(made.Token, "urn:uuid:");
        Assert.IsGreaterThan(DateTimeOffset.UtcNow, made.Expires);
        Assert.AreNotEqual(made.Token, Grant(state.Locks, "/b").Token);
    }

    [TestMethod]
    public void TryGrant_ConflictsFollowSharedAndExclusiveAndTheTree()
    {
        WebDavLockTable table = LockTestKit.NewState().State.Locks;
        Grant(table, "/a", exclusive: false);

        Assert.AreEqual(WebDavLockGrant.Conflict, table.TryGrant("/a", true, false, null, null, 1, out WebDavLock? none));
        Assert.IsNull(none);
        Grant(table, "/a", exclusive: false);
        Grant(table, "/tree", exclusive: false, deep: true);
        Assert.AreEqual(WebDavLockGrant.Granted, table.TryGrant("/tree/inner", false, false, null, null, 1, out _));
        Assert.AreEqual(WebDavLockGrant.Conflict, table.TryGrant("/tree/inner", true, false, null, null, 1, out _));
        Assert.AreEqual(WebDavLockGrant.Granted, table.TryGrant("/treehouse", false, false, null, null, 1, out _));
        Assert.AreEqual(WebDavLockGrant.Granted, table.TryGrant("/", false, true, null, null, 1, out _));
        Assert.AreEqual(WebDavLockGrant.Conflict, table.TryGrant("/", true, true, null, null, 1, out _));
    }

    [TestMethod]
    public void TryGrant_AnExclusiveDeepLockConflictsWithADescendantsLockButAShallowOneDoesNot()
    {
        WebDavLockTable table = LockTestKit.NewState().State.Locks;
        Grant(table, "/d/x");

        Assert.AreEqual(WebDavLockGrant.Granted, table.TryGrant("/d", true, false, null, null, 1, out _));
        Assert.AreEqual(WebDavLockGrant.Conflict, table.TryGrant("/d", false, true, null, null, 1, out _));
    }

    [TestMethod]
    public void TryGrant_PastMaxLocks_IsTooMany()
    {
        WebDavLockTable table = LockTestKit.NewState().State.Locks;
        for (int i = 0; i < WebDavLockTable.MaxLocks; i++)
        {
            Assert.AreEqual(WebDavLockGrant.Granted, table.TryGrant("/f" + i, true, false, null, null, 60, out _));
        }

        Assert.AreEqual(WebDavLockGrant.TooMany, table.TryGrant("/more", true, false, null, null, 60, out _));
    }

    [TestMethod]
    public void AnExpiredLock_IsGoneEverywhere()
    {
        (WebDavState state, ManualTimeProvider clock) = LockTestKit.NewState();
        Grant(state.Locks, "/a", seconds: 10);

        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.IsEmpty(state.Locks.All());
        Assert.IsEmpty(state.Locks.LocksCovering("/a"));
        Assert.AreEqual(WebDavLockGrant.Granted, state.Locks.TryGrant("/a", true, false, null, null, 1, out _));
    }

    [TestMethod]
    public void Refresh_StartsTheTimeoutAgainByTokenOnTheResourceOrAFolderAbove()
    {
        (WebDavState state, ManualTimeProvider clock) = LockTestKit.NewState();
        WebDavLock tree = Grant(state.Locks, "/d", deep: true, seconds: 10);
        clock.Advance(TimeSpan.FromSeconds(8));

        WebDavLock? refreshed = state.Locks.Refresh("/d/f", [tree.Token], 100);

        Assert.AreEqual(clock.GetUtcNow().AddSeconds(100), refreshed!.Expires);
        Assert.AreEqual(refreshed, state.Locks.All().Single());
        Assert.IsNull(state.Locks.Refresh("/d/f", ["urn:uuid:other"], 100));
        Assert.IsNull(state.Locks.Refresh("/elsewhere", [tree.Token], 100));
    }

    [TestMethod]
    public void Release_FollowsTheTokenResourceAndAccount()
    {
        WebDavLockTable table = LockTestKit.NewState().State.Locks;
        WebDavLock held = Grant(table, "/d", deep: true);

        Assert.AreEqual(WebDavUnlock.NoSuchLock, table.Release("/d", "urn:uuid:wrong", "alice"));
        Assert.AreEqual(WebDavUnlock.NoSuchLock, table.Release("/other", held.Token, "alice"));
        Assert.AreEqual(WebDavUnlock.NotYours, table.Release("/d", held.Token, "bob"));
        Assert.AreEqual(WebDavUnlock.NotYours, table.Release("/d", held.Token, null));
        Assert.AreEqual(WebDavUnlock.Released, table.Release("/d/inside", held.Token, "alice"));
        Assert.IsEmpty(table.All());
    }

    [TestMethod]
    public void LocksBlocking_NamesTheLocksEachKindOfWriteMustSubmit()
    {
        WebDavLockTable table = LockTestKit.NewState().State.Locks;
        WebDavLock above = Grant(table, "/d", exclusive: false, deep: true);
        WebDavLock below = Grant(table, "/d/e/f", exclusive: false);
        WebDavLock rootLock = Grant(table, "/", exclusive: false);
        WebDavLock sibling = Grant(table, "/other", exclusive: false);

        Assert.AreEqual(sibling, table.LocksBlocking("/other", WebDavWriteKind.ChangesResource).Single());
        CollectionAssert.AreEqual(new[] { above }, table.LocksBlocking("/d/x", WebDavWriteKind.ChangesResource).ToArray());
        CollectionAssert.AreEqual(new[] { above, below, rootLock }, table.LocksBlocking("/d", WebDavWriteKind.RemovesTree).ToArray());
        CollectionAssert.AreEqual(new[] { rootLock, sibling }, table.LocksBlocking("/other", WebDavWriteKind.AddsMember).Where(held => held != above).ToArray());
        CollectionAssert.AreEqual(new[] { above, rootLock }, table.LocksBlocking("/d", WebDavWriteKind.AddsMember).ToArray());
        CollectionAssert.AreEqual(new[] { rootLock }, table.LocksBlocking("/", WebDavWriteKind.AddsMember).ToArray());
    }

    [TestMethod]
    public void DropTree_RemovesTheResourceAndWhatIsUnderIt()
    {
        WebDavLockTable table = LockTestKit.NewState().State.Locks;
        Grant(table, "/d");
        Grant(table, "/d/e");
        WebDavLock kept = Grant(table, "/dd");

        table.DropTree("/d");

        Assert.AreEqual(kept, table.All().Single());
    }

    [TestMethod]
    public void ResetSnapshotAndRestore_KeepLocksWithTheirAbsoluteExpiryAndDropTheExpiredOnes()
    {
        (WebDavState state, ManualTimeProvider clock) = LockTestKit.NewState();
        Grant(state.Locks, "/b", seconds: 100);
        Grant(state.Locks, "/a", seconds: 10);
        WebDavStateSnapshot snapshot = state.Snapshot();
        state.Reset();
        Assert.IsEmpty(state.Locks.All());
        clock.Advance(TimeSpan.FromSeconds(20));

        state.Restore(snapshot);

        CollectionAssert.AreEqual(new[] { "/b" }, state.Locks.All().Select(held => held.Key).ToArray());
        CollectionAssert.AreEqual(new[] { "/a", "/b" }, snapshot.Locks!.Select(held => held.Key).ToArray());
        state.Restore(new WebDavStateSnapshot([]));
        Assert.IsEmpty(state.Locks.All());
    }

    [TestMethod]
    public void StateDropTree_AlsoDropsLocks()
    {
        WebDavState state = LockTestKit.NewState().State;
        Grant(state.Locks, "/d/e");

        state.DropTree("/d");

        Assert.IsEmpty(state.Locks.All());
    }
}
