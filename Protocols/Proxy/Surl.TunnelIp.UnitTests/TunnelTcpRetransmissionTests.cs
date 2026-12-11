using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>Retransmission on RFC 6298's timer, driven by a hand-moved clock (RFC 9293 section 3.8.1).</summary>
[TestClass]
public sealed class TunnelTcpRetransmissionTests
{
    private const uint ClientNext = TcpHarness.ClientIsn + 1;
    private const uint ServerNext = TcpHarness.ServerIsn + 1;

    private static readonly TimeSpan OneMillisecond = TimeSpan.FromMilliseconds(1);

    private static byte[] Bytes(int count, byte start = 0) => Enumerable.Range(0, count).Select(index => (byte)(start + index)).ToArray();

    private static async Task<(TcpHarness Harness, TunnelTcpListener Listener, IConnection Connection)> OpenAsync(TcpLimits? limits = null, ushort? clientMss = 1460)
    {
        var harness = new TcpHarness(limits);
        var listener = harness.Endpoint.ListenTcp(80);
        var connection = await harness.ConnectAsync(listener, 40000, clientMss);
        return (harness, listener, connection);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_OfAnUnacknowledgedSegment_HappensAfterTheRtoThenWithDoubledBackoff()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        var original = harness.TakeSent().Single();

        harness.Time.Advance(TimeSpan.FromSeconds(1) - OneMillisecond);
        var early = harness.TakeSent();
        harness.Time.Advance(OneMillisecond);
        var first = harness.TakeSent().Single();
        harness.Time.Advance(TimeSpan.FromSeconds(2) - OneMillisecond);
        var secondEarly = harness.TakeSent();
        harness.Time.Advance(OneMillisecond);
        var second = harness.TakeSent().Single();

        Assert.IsEmpty(early);
        Assert.IsEmpty(secondEarly);
        foreach (var resent in new[] { first, second })
        {
            Assert.IsTrue(resent.ChecksumsValid);
            Assert.AreEqual(original.Sequence, resent.Sequence);
            Assert.AreEqual(original.Flags, resent.Flags);
            CollectionAssert.AreEqual(original.Payload, resent.Payload);
        }
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_StopsOnceTheDataIsAcknowledged()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 10);

        harness.Time.Advance(TimeSpan.FromMinutes(10));

        Assert.IsEmpty(harness.TakeSent());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_AfterTheRetryLimit_ResetsTheConnection()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();
        double[] delays = [1, 2, 4, 8, 16, 32, 60, 60, 60, 60, 60, 60, 60, 60, 60];

        foreach (var delay in delays)
        {
            harness.Time.Advance(TimeSpan.FromSeconds(delay) - OneMillisecond);
            Assert.IsEmpty(harness.TakeSent());
            harness.Time.Advance(OneMillisecond);
            var resent = harness.TakeSent().Single();
            Assert.AreEqual(10, resent.Payload.Length);
        }

        harness.Time.Advance(TimeSpan.FromSeconds(60));
        var reset = harness.TakeSent().Single();

        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
        Assert.AreEqual(ServerNext + 10, reset.Sequence);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await connection.ReadAsync(new byte[1], CancellationToken.None));
        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_RetryCount_StartsOverWhenNewDataIsAcknowledged()
    {
        var (harness, listener, connection) = await OpenAsync(new TcpLimits(MaxRetransmissions: 2));
        await using var _l = listener;
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        harness.Time.Advance(TimeSpan.FromSeconds(2));
        harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 10);
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromSeconds(4));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        var resent = harness.TakeSent();
        harness.Time.Advance(TimeSpan.FromSeconds(16));
        var reset = harness.TakeSent().Single();

        Assert.HasCount(2, resent);
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_FollowsRfc6298ForASequenceOfMeasuredRoundTrips()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        var synAck = harness.TakeSent().Single();
        harness.Time.Advance(TimeSpan.FromMilliseconds(800)); // first round trip 0.8 s: SRTT 0.8, RTTVAR 0.4, RTO 2.4 s
        harness.Send(TcpFlags.Ack, ClientNext, synAck.Sequence + 1);
        var connection = await listener.AcceptAsync(CancellationToken.None);
        harness.TakeSent();
        uint acknowledged = ServerNext;

        // A resent segment's ack is not measured (Karn), so each check leaves SRTT and RTTVAR as they were.
        acknowledged = await ExpectResendAfterAsync(harness, connection, acknowledged, TimeSpan.FromTicks(24_000_000));
        acknowledged = await MeasureRoundTripAsync(harness, connection, acknowledged, TimeSpan.FromSeconds(1)); // RTTVAR 0.35, SRTT 0.825
        acknowledged = await ExpectResendAfterAsync(harness, connection, acknowledged, TimeSpan.FromTicks(22_250_000));
        acknowledged = await MeasureRoundTripAsync(harness, connection, acknowledged, TimeSpan.FromMilliseconds(300)); // RTTVAR 0.39375, SRTT 0.759375
        await ExpectResendAfterAsync(harness, connection, acknowledged, TimeSpan.FromTicks(23_343_750));
    }

    private static async Task<uint> MeasureRoundTripAsync(TcpHarness harness, IConnection connection, uint acknowledged, TimeSpan roundTrip)
    {
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();
        harness.Time.Advance(roundTrip);
        harness.Send(TcpFlags.Ack, ClientNext, acknowledged + 10);
        Assert.IsEmpty(harness.TakeSent());
        return acknowledged + 10;
    }

    private static async Task<uint> ExpectResendAfterAsync(TcpHarness harness, IConnection connection, uint acknowledged, TimeSpan expectedRto)
    {
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();
        harness.Time.Advance(expectedRto - TimeSpan.FromTicks(1));
        Assert.IsEmpty(harness.TakeSent());
        harness.Time.Advance(TimeSpan.FromTicks(1));
        Assert.HasCount(1, harness.TakeSent());
        harness.Send(TcpFlags.Ack, ClientNext, acknowledged + 10);
        return acknowledged + 10;
    }
    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_RtoBeforeAnyMeasurement_IsOneSecondAndTheNextRoundTripIsMeasuredOnlyWhenNothingWasResent()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();
        harness.Time.Advance(TimeSpan.FromSeconds(1)); // resent: the round trip is not measured (Karn's rule) and the RTO stays doubled
        harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 10);
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromSeconds(2) - OneMillisecond);
        var early = harness.TakeSent();
        harness.Time.Advance(OneMillisecond);
        var resent = harness.TakeSent();

        Assert.IsEmpty(early);
        Assert.HasCount(1, resent);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_AnAckThatDoesNotCoverTheTimedSegment_TakesNoMeasurementButRestartsTheTimer()
    {
        var (harness, listener, connection) = await OpenAsync(clientMss: 100);
        await using var _l = listener;
        await connection.WriteAsync(Bytes(250), CancellationToken.None);
        harness.TakeSent();
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 50); // inside the first segment, which is the one timed

        harness.Time.Advance(TimeSpan.FromMilliseconds(999));
        var early = harness.TakeSent();
        harness.Time.Advance(OneMillisecond);
        var resent = harness.TakeSent();

        Assert.IsEmpty(early);
        CollectionAssert.AreEqual(new[] { ServerNext + 50, ServerNext + 150 }, resent.Select(segment => segment.Sequence).ToArray());
        Assert.AreEqual(200, resent.Sum(segment => segment.Payload.Length));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_OfSeveralSegments_ResendsEachFromTheOldestUnacknowledgedByte()
    {
        var (harness, listener, connection) = await OpenAsync(clientMss: 1000);
        await using var _l = listener;
        await connection.WriteAsync(Bytes(2500), CancellationToken.None);
        harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromSeconds(1));
        var resent = harness.TakeSent();

        CollectionAssert.AreEqual(new[] { ServerNext, ServerNext + 1000, ServerNext + 2000 }, resent.Select(segment => segment.Sequence).ToArray());
        CollectionAssert.AreEqual(Bytes(2500), resent.SelectMany(segment => segment.Payload).ToArray());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_OfAFin_ResendsTheDataAndThenTheFin()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.WriteAsync(Bytes(5), CancellationToken.None);
        await connection.CompleteWritesAsync(CancellationToken.None);
        var sent = harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromSeconds(1));
        var resent = harness.TakeSent();

        Assert.HasCount(2, sent);
        Assert.HasCount(2, resent);
        Assert.AreEqual(sent[0].Sequence, resent[0].Sequence);
        CollectionAssert.AreEqual(sent[0].Payload, resent[0].Payload);
        Assert.AreEqual(TcpFlags.Fin | TcpFlags.Ack, resent[1].Flags);
        Assert.AreEqual(ServerNext + 5, resent[1].Sequence);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_OfAFinAlone_ResendsOnlyTheFin()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromSeconds(1));
        var resent = harness.TakeSent().Single();

        Assert.AreEqual(TcpFlags.Fin | TcpFlags.Ack, resent.Flags);
        Assert.AreEqual(ServerNext, resent.Sequence);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_OfTheSynAck_RepeatsItAndRaisesTheRtoToThreeSecondsOnceEstablished()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        var synAck = harness.TakeSent().Single();

        harness.Time.Advance(TimeSpan.FromSeconds(1));
        var repeated = harness.TakeSent().Single();
        harness.Send(TcpFlags.Ack, ClientNext, synAck.Sequence + 1);
        var connection = await listener.AcceptAsync(CancellationToken.None);
        harness.TakeSent();
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();
        harness.Time.Advance(TimeSpan.FromSeconds(3) - OneMillisecond);
        var early = harness.TakeSent();
        harness.Time.Advance(OneMillisecond);
        var resent = harness.TakeSent();

        Assert.AreEqual(TcpFlags.Syn | TcpFlags.Ack, repeated.Flags);
        Assert.AreEqual(synAck.Sequence, repeated.Sequence);
        Assert.AreEqual(synAck.MaxSegmentSize, repeated.MaxSegmentSize);
        Assert.IsEmpty(early);
        Assert.HasCount(1, resent);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Retransmission_OfTheSynAck_ResetsAfterTheRetryLimit()
    {
        var harness = new TcpHarness(new TcpLimits(MaxRetransmissions: 1));
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromSeconds(1));
        var repeated = harness.TakeSent().Single();
        harness.Time.Advance(TimeSpan.FromSeconds(2));
        var reset = harness.TakeSent().Single();

        Assert.AreEqual(TcpFlags.Syn | TcpFlags.Ack, repeated.Flags);
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Timer_FiredWhenNothingIsDueOrAfterTheConnectionClosed_DoesNothing()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        var timer = harness.Time.LiveTimers.Single();
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();
        timer.Fire(); // early: the deadline is a second away
        var early = harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 10);
        timer.Fire(); // nothing is waiting for the timer any more
        var idle = harness.TakeSent();

        connection.Abort();
        harness.TakeSent();
        timer.Fire();

        Assert.IsEmpty(early);
        Assert.IsEmpty(idle);
        Assert.IsEmpty(harness.TakeSent());
        Assert.IsEmpty(harness.Time.LiveTimers);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task FinWait2_WhenThePeerNeverFinishesTheClose_ResetsAfterTheTimeout()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 1); // our FIN acknowledged: FIN-WAIT-2

        harness.Time.Advance(TimeSpan.FromSeconds(60) - OneMillisecond);
        var early = harness.TakeSent();
        harness.Time.Advance(OneMillisecond);
        var reset = harness.TakeSent().Single();

        Assert.IsEmpty(early);
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
        Assert.AreEqual(ServerNext + 1, reset.Sequence);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await connection.ReadAsync(new byte[1], CancellationToken.None));
        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task FinWait2_TimeoutFollowsTheLimit()
    {
        var (harness, listener, connection) = await OpenAsync(new TcpLimits(FinWait2Timeout: TimeSpan.FromSeconds(5)));
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 1);

        harness.Time.Advance(TimeSpan.FromSeconds(5));

        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, harness.TakeSent().Single().Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task FinWait2_WhenThePeerFinishesInTime_EntersTimeWaitAndIsNotReset()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 1);
        harness.Time.Advance(TimeSpan.FromSeconds(30));
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext + 1);
        harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromSeconds(90));

        Assert.IsEmpty(harness.TakeSent());
        Assert.AreEqual(0, await connection.ReadAsync(new byte[1], CancellationToken.None));
    }
}
