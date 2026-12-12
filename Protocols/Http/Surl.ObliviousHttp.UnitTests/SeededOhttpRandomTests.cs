namespace Surl.ObliviousHttp.UnitTests;

[TestClass]
public sealed class SeededOhttpRandomTests
{
    private static byte[] Draw(IOhttpRandom random, string label, int length)
    {
        var bytes = new byte[length];
        random.NextBytes(label, bytes);
        return bytes;
    }

    [TestMethod]
    public void NextBytes_SameSeedAndLabel_RepeatsTheStream()
    {
        var first = Draw(new SeededOhttpRandom(7), IOhttpRandom.ResponseNonceLabel, 40);
        var second = Draw(new SeededOhttpRandom(7), IOhttpRandom.ResponseNonceLabel, 40);

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void NextBytes_DifferentLabelsOrSeeds_GiveDifferentStreams()
    {
        var byLabel = Draw(new SeededOhttpRandom(7), IOhttpRandom.KeyLabel, 32);
        var byOtherLabel = Draw(new SeededOhttpRandom(7), IOhttpRandom.ResponseNonceLabel, 32);
        var byOtherSeed = Draw(new SeededOhttpRandom(8), IOhttpRandom.KeyLabel, 32);

        CollectionAssert.AreNotEqual(byLabel, byOtherLabel);
        CollectionAssert.AreNotEqual(byLabel, byOtherSeed);
    }

    [TestMethod]
    public void NextBytes_ChunkedDraws_EqualOneLongDraw()
    {
        var whole = Draw(new SeededOhttpRandom(7), "x", 70);
        var chunked = new SeededOhttpRandom(7);

        var pieces = new List<byte>();
        foreach (var size in new[] { 5, 27, 1, 37 })
        {
            pieces.AddRange(Draw(chunked, "x", size));
        }

        CollectionAssert.AreEqual(whole, pieces);
    }

    [TestMethod]
    public void NextBytes_OtherLabelBetweenDraws_DoesNotDisturbTheStream()
    {
        var plain = new SeededOhttpRandom(7);
        var interleaved = new SeededOhttpRandom(7);
        var expected = Draw(plain, "a", 10).Concat(Draw(plain, "a", 10)).ToArray();

        var first = Draw(interleaved, "a", 10);
        _ = Draw(interleaved, "b", 10);
        var second = Draw(interleaved, "a", 10);

        CollectionAssert.AreEqual(expected, first.Concat(second).ToArray());
    }

    [TestMethod]
    public void NextBytes_EmptyDestination_Succeeds()
    {
        Assert.IsEmpty(Draw(new SeededOhttpRandom(7), "a", 0));
    }

    [TestMethod]
    public void NextBytes_NullLabel_Throws()
    {
        var random = new SeededOhttpRandom(7);

        Assert.ThrowsExactly<ArgumentNullException>(() => random.NextBytes(null!, new byte[1]));
    }

    [TestMethod]
    public void Constructor_NegativeSeed_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SeededOhttpRandom(-1));
    }

    [TestMethod]
    public void Constructor_LargestSeed_Works()
    {
        Assert.HasCount(4, Draw(new SeededOhttpRandom(long.MaxValue), "a", 4));
    }
}
