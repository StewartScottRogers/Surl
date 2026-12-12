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
    public void Constructor_CapacityBelowOne_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DpopReplaySet(0));
    }
}
