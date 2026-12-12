using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>The peer's window: a closed window stops sending, the persist timer probes it, and an update resumes (RFC 9293 section 3.8.6).</summary>
[TestClass]
public sealed class TunnelTcpWindowTests
{
    private const uint ClientNext = TcpHarness.ClientIsn + 1;
    private const uint ServerNext = TcpHarness.ServerIsn + 1;

    private static readonly TimeSpan OneMillisecond = TimeSpan.FromMilliseconds(1);

    private static byte[] Bytes(int count, byte start = 0) => Enumerable.Range(0, count).Select(index => (byte)(start + index)).ToArray();

    private static async Task<(TcpHarness Harness, TunnelTcpListener Listener, IConnection Connection)> OpenAtZeroWindowAsync(TcpLimits? limits = null)
    {
        var harness = new TcpHarness(limits);
        var listener = harness.Endpoint.ListenTcp(80);
        var connection = await harness.ConnectAsync(listener, 40000, 1460, 0);
        return (harness, listener, connection);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task WriteAsync_ToAZeroWindow_SendsNothingUntilThePersistTimerProbesWithOneByte()
    {
        var (harness, listener, connection) = await OpenAtZeroWindowAsync();
        await using var _l = listener;

        await connection.WriteAsync(Bytes(5), CancellationToken.None);
        var written = harness.TakeSent();
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, null, 0); // a window update that keeps it closed does not restart the persist timer
        harness.Time.Advance(TimeSpan.FromMilliseconds(500) - OneMillisecond);
        var early = harness.TakeSent();
        harness.Time.Advance(OneMillisecond);
        var probe = harness.TakeSent().Single();

        Assert.IsEmpty(written);
        Assert.IsEmpty(early);
        Assert.IsTrue(probe.ChecksumsValid);
        Assert.AreEqual(ServerNext, probe.Sequence);
        CollectionAssert.AreEqual(new byte[] { 0 }, probe.Payload);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task ZeroWindowProbe_StaysAliveForeverWhileThePeerKeepsAnswering_AndAWindowUpdateResumes()
    {
        var (harness, listener, connection) = await OpenAtZeroWindowAsync();
        await using var _l = listener;
        await connection.WriteAsync(Bytes(5), CancellationToken.None);
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, null, 0);

        var delay = 2.0; // the probe's own retransmission timer, doubled on each expiry up to 60 s
        for (var round = 0; round < 25; round++)
        {
            harness.Time.Advance(TimeSpan.FromSeconds(delay) - OneMillisecond);
            Assert.IsEmpty(harness.TakeSent());
            harness.Time.Advance(OneMillisecond);
            var probe = harness.TakeSent().Single();
            Assert.AreEqual(1, probe.Payload.Length);
            harness.Send(TcpFlags.Ack, ClientNext, ServerNext, null, 0);
            delay = Math.Min(delay * 2, 60);
        }

        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, null, 100); // the window opens
        var resumed = harness.TakeSent();

        Assert.HasCount(2, resumed);
        Assert.AreEqual(ServerNext, resumed[0].Sequence); // the probe byte again, as it was never acknowledged
        CollectionAssert.AreEqual(new byte[] { 0 }, resumed[0].Payload);
        Assert.AreEqual(ServerNext + 1, resumed[1].Sequence);
        CollectionAssert.AreEqual(Bytes(4, 1), resumed[1].Payload);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task ZeroWindowProbe_TheAckOfTheProbeByte_ContinuesWithTheNextByteAfterTheRto()
    {
        var (harness, listener, connection) = await OpenAtZeroWindowAsync();
        await using var _l = listener;
        await connection.WriteAsync(Bytes(5), CancellationToken.None);
        harness.Time.Advance(TimeSpan.FromSeconds(1)); // the probe leaves; the ack comes at once, so the round trip is 0 and the RTO stays at its 1 s floor
        harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 1, null, 0);

        harness.Time.Advance(TimeSpan.FromSeconds(1) - OneMillisecond);
        var early = harness.TakeSent();
        harness.Time.Advance(OneMillisecond);
        var probe = harness.TakeSent().Single();

        Assert.IsEmpty(early);
        Assert.AreEqual(ServerNext + 1, probe.Sequence);
        CollectionAssert.AreEqual(new byte[] { 1 }, probe.Payload);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task ZeroWindowProbe_UnansweredProbes_CountAgainstTheRetryLimit()
    {
        var (harness, listener, connection) = await OpenAtZeroWindowAsync(new TcpLimits(MaxRetransmissions: 2));
        await using var _l = listener;
        await connection.WriteAsync(Bytes(5), CancellationToken.None);
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromSeconds(2));
        harness.Time.Advance(TimeSpan.FromSeconds(4));
        var probes = harness.TakeSent();
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        var reset = harness.TakeSent().Single();

        Assert.HasCount(2, probes);
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task WriteAsync_AfterTheWindowShrinksToZero_ProbesOnceEverythingSentIsAcknowledged()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        var connection = await harness.ConnectAsync(listener, 40000, 1460, 10);
        await connection.WriteAsync(Bytes(30), CancellationToken.None);
        harness.TakeSent();

        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 10, null, 0);
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        var probe = harness.TakeSent().Single();

        Assert.AreEqual(ServerNext + 10, probe.Sequence);
        CollectionAssert.AreEqual(new byte[] { 10 }, probe.Payload);
    }
}
