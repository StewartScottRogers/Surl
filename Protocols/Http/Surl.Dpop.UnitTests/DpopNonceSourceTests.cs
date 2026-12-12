namespace Surl.Dpop.UnitTests;

[TestClass]
public class DpopNonceSourceTests
{
    private static (DpopNonceSource Source, ManualTimeProvider Clock) Seeded(long seed = 7, int lifetime = 300)
    {
        var clock = new ManualTimeProvider(DpopTestHarness.Start);

        return (new DpopNonceSource(new SeededDpopRandom(seed), clock, lifetime), clock);
    }

    [TestMethod]
    public void Current_FirstDemand_IsTwentyTwoBase64UrlCharactersAndStaysUntilItsLifetimeEnds()
    {
        var (source, clock) = Seeded(lifetime: 60);

        var first = source.Current(DpopNonceLabel.ResourceServer);
        clock.Advance(TimeSpan.FromSeconds(59));
        var stillCurrent = source.Current(DpopNonceLabel.ResourceServer);
        clock.Advance(TimeSpan.FromSeconds(1));
        var next = source.Current(DpopNonceLabel.ResourceServer);

        Assert.AreEqual(22, first.Length);
        Assert.IsTrue(first.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'));
        Assert.AreEqual(first, stillCurrent);
        Assert.AreNotEqual(first, next);
    }

    [TestMethod]
    public void IsCurrent_CurrentExpiredWrongAndNeverIssued_AnswersEach()
    {
        var (source, clock) = Seeded(lifetime: 60);

        Assert.IsFalse(source.IsCurrent(DpopNonceLabel.ResourceServer, "anything"));
        var nonce = source.Current(DpopNonceLabel.ResourceServer);
        Assert.IsTrue(source.IsCurrent(DpopNonceLabel.ResourceServer, nonce));
        Assert.IsFalse(source.IsCurrent(DpopNonceLabel.ResourceServer, nonce + "x"));
        Assert.IsFalse(source.IsCurrent(DpopNonceLabel.ResourceServer, null));
        Assert.IsFalse(source.IsCurrent(DpopNonceLabel.AuthorizationServer, nonce));
        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.IsFalse(source.IsCurrent(DpopNonceLabel.ResourceServer, nonce));
    }

    [TestMethod]
    public void Rotate_CurrentNonce_EndsItAtOnceAndTheNextDemandIssuesAnother()
    {
        var (source, _) = Seeded();
        var first = source.Current(DpopNonceLabel.ResourceServer);

        source.Rotate(DpopNonceLabel.ResourceServer);

        Assert.IsFalse(source.IsCurrent(DpopNonceLabel.ResourceServer, first));
        Assert.AreNotEqual(first, source.Current(DpopNonceLabel.ResourceServer));
    }

    [TestMethod]
    public void Current_SameSeed_GivesTheSameNoncesAndTheTwoLabelsDiffer()
    {
        var (one, _) = Seeded(42);
        var (two, _) = Seeded(42);

        var resource = one.Current(DpopNonceLabel.ResourceServer);
        var authorization = one.Current(DpopNonceLabel.AuthorizationServer);

        Assert.AreEqual(resource, two.Current(DpopNonceLabel.ResourceServer));
        Assert.AreEqual(authorization, two.Current(DpopNonceLabel.AuthorizationServer));
        Assert.AreNotEqual(resource, authorization);
    }

    [TestMethod]
    public void Reset_AfterRotations_StartsEachStreamOverAtItsFirstNonce()
    {
        var (source, _) = Seeded(5);
        var first = source.Current(DpopNonceLabel.ResourceServer);
        source.Rotate(DpopNonceLabel.ResourceServer);
        var second = source.Current(DpopNonceLabel.ResourceServer);

        source.Reset();

        Assert.AreNotEqual(first, second);
        Assert.IsFalse(source.IsCurrent(DpopNonceLabel.ResourceServer, second));
        Assert.AreEqual(first, source.Current(DpopNonceLabel.ResourceServer));
    }

    [TestMethod]
    public void IssuedCount_AfterIssuingAndRotating_CountsEachIssueAndResetStartsOver()
    {
        var (source, _) = Seeded();
        Assert.AreEqual(0, source.IssuedCount);

        source.Current(DpopNonceLabel.ResourceServer);
        source.Current(DpopNonceLabel.ResourceServer);
        source.Rotate(DpopNonceLabel.ResourceServer);
        source.Current(DpopNonceLabel.ResourceServer);

        Assert.AreEqual(2, source.IssuedCount);
        source.Reset();
        Assert.AreEqual(0, source.IssuedCount);
    }

    [TestMethod]
    public void Lifetime_IsTheSecondsTheSourceWasMadeWith()
    {
        var (source, _) = Seeded(lifetime: 90);

        Assert.AreEqual(TimeSpan.FromSeconds(90), source.Lifetime);
    }

    [TestMethod]
    public void Restore_AfterCapture_BringsBackTheCurrentNonceTheCountAndTheStreamPosition()
    {
        var (source, _) = Seeded(11);
        var first = source.Current(DpopNonceLabel.ResourceServer);
        var state = source.Capture();
        source.Rotate(DpopNonceLabel.ResourceServer);
        var second = source.Current(DpopNonceLabel.ResourceServer);
        source.Reset();

        source.Restore(state);

        Assert.IsTrue(source.IsCurrent(DpopNonceLabel.ResourceServer, first));
        Assert.AreEqual(1, source.IssuedCount);
        source.Rotate(DpopNonceLabel.ResourceServer);
        Assert.AreEqual(second, source.Current(DpopNonceLabel.ResourceServer));
    }

    [TestMethod]
    public void Restore_ACaptureOfASourceWithNothingIssued_LeavesNothingCurrent()
    {
        var (source, _) = Seeded(11);
        var empty = source.Capture();
        source.Current(DpopNonceLabel.ResourceServer);

        source.Restore(empty);

        Assert.AreEqual(0, source.IssuedCount);
        Assert.AreEqual(0, empty.StreamPositions.Count);
        Assert.IsFalse(source.IsCurrent(DpopNonceLabel.ResourceServer, "x"));
    }

    [TestMethod]
    public void CryptographicRandom_PositionsAndRestore_HoldNothing()
    {
        var random = new CryptographicDpopRandom();

        random.Restore(new Dictionary<DpopNonceLabel, long> { [DpopNonceLabel.ResourceServer] = 3 });

        Assert.AreEqual(0, random.Positions().Count);
    }

    [TestMethod]
    public void Current_CryptographicRandom_GivesUnpredictableNonces()
    {
        var source = new DpopNonceSource(new CryptographicDpopRandom(), TimeProvider.System);
        var first = source.Current(DpopNonceLabel.ResourceServer);
        source.Rotate(DpopNonceLabel.ResourceServer);
        source.Reset();

        Assert.AreEqual(22, first.Length);
        Assert.AreNotEqual(first, source.Current(DpopNonceLabel.ResourceServer));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(86401)]
    public void Constructor_LifetimeOutsideOneToEightySixThousandFourHundred_Throws(int seconds)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DpopNonceSource(new CryptographicDpopRandom(), TimeProvider.System, seconds));
    }

    [TestMethod]
    public void SeededRandom_MoreThanOneBlock_ContinuesTheStreamAndRestartRepeatsIt()
    {
        var random = new SeededDpopRandom(1);
        var first = new byte[40];
        var again = new byte[40];

        random.Fill(DpopNonceLabel.ResourceServer, first);
        random.Restart();
        random.Fill(DpopNonceLabel.ResourceServer, again);

        CollectionAssert.AreEqual(first, again);
        Assert.AreNotEqual(Convert.ToHexString(first[..8]), Convert.ToHexString(first[32..]));
    }

    [TestMethod]
    public void SeededRandom_RestoredToAnEarlierPosition_RepeatsTheBytesDrawnAfterIt()
    {
        var random = new SeededDpopRandom(1);
        var before = new byte[32];
        random.Fill(DpopNonceLabel.ResourceServer, before);
        var positions = random.Positions();
        var after = new byte[32];
        random.Fill(DpopNonceLabel.ResourceServer, after);

        random.Restore(positions);
        var again = new byte[32];
        random.Fill(DpopNonceLabel.ResourceServer, again);

        Assert.AreEqual(1, positions[DpopNonceLabel.ResourceServer]);
        CollectionAssert.AreEqual(after, again);
    }

    [TestMethod]
    public void SeededRandom_NegativeSeed_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SeededDpopRandom(-1));
    }
}

