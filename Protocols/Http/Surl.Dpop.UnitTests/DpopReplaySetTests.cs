namespace Surl.Dpop.UnitTests;

[TestClass]
public class DpopReplaySetTests
{
    private static readonly DateTimeOffset Now = DpopTestHarness.Start;

    [TestMethod]
    public void TryRemember_NewThenSameJti_RemembersThenReportsAlreadySeen()
    {
        var set = new DpopReplaySet();

        Assert.AreEqual(DpopReplayOutcome.Remembered, set.TryRemember("a", Now.AddMinutes(5), Now));
        Assert.AreEqual(DpopReplayOutcome.AlreadySeen, set.TryRemember("a", Now.AddMinutes(5), Now));
        Assert.AreEqual(1, set.Count);
    }

    [TestMethod]
    public void TryRemember_AtCapacityWithLiveEntries_RefusesWithoutEvicting()
    {
        var set = new DpopReplaySet(1);
        set.TryRemember("a", Now.AddMinutes(5), Now);

        Assert.AreEqual(DpopReplayOutcome.Full, set.TryRemember("b", Now.AddMinutes(5), Now));
        Assert.AreEqual(DpopReplayOutcome.AlreadySeen, set.TryRemember("a", Now.AddMinutes(5), Now));
    }

    [TestMethod]
    public void TryRemember_ExpiredEntries_ArePurgedSoTheSpaceAndTheJtiAreFree()
    {
        var set = new DpopReplaySet(1);
        set.TryRemember("a", Now.AddMinutes(1), Now);

        Assert.AreEqual(DpopReplayOutcome.Remembered, set.TryRemember("a", Now.AddMinutes(10), Now.AddMinutes(1)));
        Assert.AreEqual(1, set.Count);
    }

    [TestMethod]
    public void Clear_AfterRemembering_ForgetsEverything()
    {
        var set = new DpopReplaySet();
        set.TryRemember("a", Now.AddMinutes(5), Now);

        set.Clear();

        Assert.AreEqual(0, set.Count);
        Assert.AreEqual(DpopReplayOutcome.Remembered, set.TryRemember("a", Now.AddMinutes(5), Now));
    }

    [TestMethod]
    public void Entries_AfterRemembering_ListsEachAsItsHashOldestFirstWithItsThumbprint()
    {
        var set = new DpopReplaySet();
        set.TryRemember("b", Now.AddMinutes(5), Now, "thumb-b");
        set.TryRemember("a", Now.AddMinutes(6), Now, "thumb-a");
        set.TryRemember("c", Now.AddMinutes(7), Now);

        var entries = set.Entries();

        CollectionAssert.AreEqual(
            new[] { "3E23E8160039594A33894F6564E1B1348BBD7A0088D42C4ACB73EEAED59C009D", "CA978112CA1BBDCAFAC231B39A23DC4DA786EFF8147C4E72B9807785AFEE48BB", "2E7D2C03A9507AE265ECF5B5356885A53393A2029D241394997265A1A25AEFC6" },
            entries.Select(entry => entry.JtiHash).ToArray());
        CollectionAssert.AreEqual(new[] { "thumb-b", "thumb-a", string.Empty }, entries.Select(entry => entry.Thumbprint).ToArray());
        Assert.AreEqual(Now.AddMinutes(5), entries[0].ExpiresAt);
    }

    [TestMethod]
    public void Forget_ARememberedHashInEitherCase_FreesItsJtiAndAnUnknownOneChangesNothing()
    {
        var set = new DpopReplaySet();
        set.TryRemember("a", Now.AddMinutes(5), Now);
        var hash = set.Entries().Single().JtiHash;

        Assert.IsFalse(set.Forget("00"));
        Assert.IsTrue(set.Forget(hash.ToLowerInvariant()));
        Assert.AreEqual(0, set.Count);
        Assert.AreEqual(DpopReplayOutcome.Remembered, set.TryRemember("a", Now.AddMinutes(5), Now));
    }

    [TestMethod]
    public void Replace_Entries_MakesTheSetHoldExactlyThemInTheirOrder()
    {
        var set = new DpopReplaySet();
        set.TryRemember("a", Now.AddMinutes(5), Now, "t1");
        set.TryRemember("b", Now.AddMinutes(5), Now, "t2");
        var kept = set.Entries();
        set.Clear();
        set.TryRemember("z", Now.AddMinutes(5), Now);

        set.Replace(kept.Reverse());

        CollectionAssert.AreEqual(kept.Reverse().ToArray(), set.Entries().ToArray());
        Assert.AreEqual(DpopReplayOutcome.AlreadySeen, set.TryRemember("a", Now.AddMinutes(5), Now));
        Assert.AreEqual(DpopReplayOutcome.Remembered, set.TryRemember("z", Now.AddMinutes(5), Now));
    }

    [TestMethod]
    public void Constructor_CapacityBelowOne_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DpopReplaySet(0));
    }
}
