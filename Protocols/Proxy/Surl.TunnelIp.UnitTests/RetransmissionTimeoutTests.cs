namespace Surl.TunnelIp;

/// <summary>RFC 6298 sections 2 and 5, with the numbers worked by hand.</summary>
[TestClass]
public sealed class RetransmissionTimeoutTests
{
    [TestMethod]
    public void Current_BeforeAnyMeasurement_IsOneSecond()
    {
        Assert.AreEqual(TimeSpan.FromSeconds(1), new RetransmissionTimeout().Current);
    }

    [TestMethod]
    public void Measure_AFirstRoundTrip_SetsSrttToItAndRttvarToHalfOfIt()
    {
        var timeout = new RetransmissionTimeout();

        timeout.Measure(TimeSpan.FromSeconds(2)); // SRTT 2, RTTVAR 1, RTO = 2 + 4 * 1

        Assert.AreEqual(TimeSpan.FromSeconds(6), timeout.Current);
    }

    [TestMethod]
    public void Measure_FurtherRoundTrips_FollowTheSmoothingFormulas()
    {
        var timeout = new RetransmissionTimeout();

        timeout.Measure(TimeSpan.FromSeconds(1)); // SRTT 1, RTTVAR 0.5
        var first = timeout.Current;
        timeout.Measure(TimeSpan.FromSeconds(2)); // RTTVAR (3 * 0.5 + |1 - 2|) / 4 = 0.625, SRTT (7 * 1 + 2) / 8 = 1.125
        var second = timeout.Current;
        timeout.Measure(TimeSpan.FromSeconds(1)); // RTTVAR (3 * 0.625 + 0.125) / 4 = 0.5, SRTT (7 * 1.125 + 1) / 8 = 1.109375
        var third = timeout.Current;

        Assert.AreEqual(TimeSpan.FromSeconds(3), first);
        Assert.AreEqual(TimeSpan.FromSeconds(3.625), second);
        Assert.AreEqual(TimeSpan.FromSeconds(3.109375), third);
    }

    [TestMethod]
    public void Measure_AShortRoundTrip_IsRaisedToTheMinimumOfOneSecond()
    {
        var timeout = new RetransmissionTimeout();

        timeout.Measure(TimeSpan.FromMilliseconds(10));
        var short1 = timeout.Current;
        timeout.Measure(TimeSpan.Zero);

        Assert.AreEqual(TimeSpan.FromSeconds(1), short1);
        Assert.AreEqual(TimeSpan.FromSeconds(1), timeout.Current);
    }

    [TestMethod]
    public void Measure_ALongRoundTrip_IsCutToTheMaximumOfSixtySeconds()
    {
        var timeout = new RetransmissionTimeout();

        timeout.Measure(TimeSpan.FromSeconds(40));

        Assert.AreEqual(TimeSpan.FromSeconds(60), timeout.Current);
    }

    [TestMethod]
    public void BackOff_DoublesUpToTheMaximumAndAMeasurementEndsIt()
    {
        var timeout = new RetransmissionTimeout();
        var steps = new List<TimeSpan>();

        for (var index = 0; index < 8; index++)
        {
            timeout.BackOff();
            steps.Add(timeout.Current);
        }

        timeout.Measure(TimeSpan.Zero);

        CollectionAssert.AreEqual(new[] { 2.0, 4, 8, 16, 32, 60, 60, 60 }.Select(TimeSpan.FromSeconds).ToArray(), steps.ToArray());
        Assert.AreEqual(TimeSpan.FromSeconds(1), timeout.Current);
    }

    [TestMethod]
    public void RaiseAfterHandshakeRetransmission_RaisesALowTimeoutToThreeSecondsAndLeavesAHighOne()
    {
        var timeout = new RetransmissionTimeout();
        var high = new RetransmissionTimeout();
        high.Measure(TimeSpan.FromSeconds(5));

        timeout.RaiseAfterHandshakeRetransmission();
        high.RaiseAfterHandshakeRetransmission();

        Assert.AreEqual(TimeSpan.FromSeconds(3), timeout.Current);
        Assert.AreEqual(TimeSpan.FromSeconds(15), high.Current);
    }
}
