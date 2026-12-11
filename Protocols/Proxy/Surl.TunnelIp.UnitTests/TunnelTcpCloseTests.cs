using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

[TestClass]
public sealed class TunnelTcpCloseTests
{
    private const uint ClientNext = TcpHarness.ClientIsn + 1;
    private const uint ServerNext = TcpHarness.ServerIsn + 1;

    private static async Task<(TcpHarness Harness, TunnelTcpListener Listener, IConnection Connection)> OpenAsync(TcpLimits? limits = null, ushort clientWindow = 65535)
    {
        var harness = new TcpHarness(limits);
        var listener = harness.Endpoint.ListenTcp(80);
        var connection = await harness.ConnectAsync(listener, 40000, 1460, clientWindow);
        return (harness, listener, connection);
    }

    /// <summary>The peer closes first and the server answers its FIN with its own: ends in LAST-ACK and then nothing.</summary>
    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_APeerFin_EndsReadingAndTheServersCloseCompletesTheExchange()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        var pendingRead = connection.ReadAsync(new byte[4], CancellationToken.None).AsTask();

        var outcome = harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext);
        var ack = harness.TakeSent().Single();
        await connection.CompleteWritesAsync(CancellationToken.None);
        await connection.CompleteWritesAsync(CancellationToken.None);
        var fin = harness.TakeSent().Single();
        var last = harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext + 1);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, outcome);
        Assert.AreEqual(0, await pendingRead);
        Assert.AreEqual(0, await connection.ReadAsync(new byte[4], CancellationToken.None));
        Assert.AreEqual(ClientNext + 1, ack.Acknowledgement);
        Assert.AreEqual(TcpFlags.Ack, ack.Flags);
        Assert.AreEqual(TcpFlags.Fin | TcpFlags.Ack, fin.Flags);
        Assert.AreEqual(ServerNext, fin.Sequence);
        Assert.AreEqual(ClientNext + 1, fin.Acknowledgement);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, last);
        Assert.IsEmpty(harness.TakeSent());
        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_DataWithAFin_DeliversTheDataThenEndOfStream()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;

        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext, new byte[] { 1, 2, 3 });
        var ack = harness.TakeSent().Single();
        var buffer = new byte[8];
        var first = await connection.ReadAsync(buffer, CancellationToken.None);
        var second = await connection.ReadAsync(buffer, CancellationToken.None);

        Assert.AreEqual(ClientNext + 4, ack.Acknowledgement);
        Assert.AreEqual(3, first);
        Assert.AreEqual(0, second);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AFinWhoseDataDoesNotAllFit_IsNotTakenYet()
    {
        var (harness, listener, connection) = await OpenAsync(new TcpLimits(BufferBytes: 2));
        await using var _l = listener;

        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext, new byte[] { 1, 2, 3 });
        var ack = harness.TakeSent().Single();

        Assert.AreEqual(ClientNext + 2, ack.Acknowledgement); // two bytes, not the FIN
        Assert.AreEqual(2, await connection.ReadAsync(new byte[8], CancellationToken.None));
        Assert.IsFalse(connection.ReadAsync(new byte[8], CancellationToken.None).AsTask().IsCompleted);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AfterThePeersFin_MoreDataAndAnotherFinAreIgnoredAndAnOldFinIsAckedAgain()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext);
        harness.TakeSent();

        var data = harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext, new byte[] { 7 });
        var secondFin = harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext + 1, ServerNext);
        var retransmittedFin = harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, data);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, secondFin);
        Assert.AreEqual(TunnelReceiveOutcome.TcpOutsideWindowDropped, retransmittedFin);
        Assert.AreEqual(ClientNext + 1, harness.TakeSent().Single().Acknowledgement);
        Assert.AreEqual(0, await connection.ReadAsync(new byte[4], CancellationToken.None));
    }

    /// <summary>The server closes first: FIN-WAIT-1, FIN-WAIT-2, then the peer's FIN gives TIME-WAIT.</summary>
    [TestMethod]
    [Timeout(10000)]
    public async Task CompleteWritesAsync_SendsAFinAndTheClosingHandshakeRunsToTimeWait()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.WriteAsync(new byte[] { 1, 2 }, CancellationToken.None);
        harness.TakeSent();

        await connection.CompleteWritesAsync(CancellationToken.None);
        var fin = harness.TakeSent().Single();
        var finAcked = harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 3); // 2 data bytes and the FIN
        var peerFin = harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext + 3);
        var ack = harness.TakeSent().Single();

        Assert.AreEqual(TcpFlags.Fin | TcpFlags.Ack, fin.Flags);
        Assert.AreEqual(ServerNext + 2, fin.Sequence);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, finAcked);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, peerFin);
        Assert.AreEqual(ClientNext + 1, ack.Acknowledgement);
        Assert.AreEqual(ServerNext + 3, ack.Sequence);
        Assert.AreEqual(0, await connection.ReadAsync(new byte[4], CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_InTimeWait_OnlyARepeatedFinIsAnsweredAndItRestartsTheWait()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 1);
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext + 1);
        harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromSeconds(100));
        var repeatedFin = harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext + 1);
        var ack = harness.TakeSent().Single();
        harness.Time.Advance(TimeSpan.FromSeconds(100));
        var plainAck = harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext + 1);
        var finAndReset = harness.Send(TcpFlags.Fin | TcpFlags.Rst, ClientNext, ServerNext + 1);
        var finAndSyn = harness.Send(TcpFlags.Fin | TcpFlags.Syn, ClientNext, ServerNext + 1);
        var reset = harness.Send(TcpFlags.Rst, ClientNext + 1, 0);
        var olderSyn = harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn - 5, 0);
        var synAckFlags = harness.Send(TcpFlags.Syn | TcpFlags.Ack, ClientNext + 50, ServerNext + 1);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, repeatedFin);
        Assert.AreEqual(ClientNext + 1, ack.Acknowledgement);
        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, plainAck);
        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, finAndReset);
        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, finAndSyn);
        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, reset);
        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, olderSyn);
        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, synAckFlags);
        Assert.IsEmpty(harness.TakeSent());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AfterTimeWaitExpires_TheOldConnectionIsGoneAndANewSynOpensAnother()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 1);
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext + 1);
        harness.TakeSent();

        harness.Time.Advance(TimeSpan.FromMinutes(2));
        var late = harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext + 1);
        var reset = harness.TakeSent().Single();
        var fresh = harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, late);
        Assert.AreEqual(TcpFlags.Rst, reset.Flags);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, fresh);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_ANewSynWithAHigherSequenceInTimeWait_TakesTheConnectionsPlace()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 1);
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext + 1);
        harness.TakeSent();

        var outcome = harness.Send(TcpFlags.Syn, ClientNext + 1000, 0, null, 65535, 1460);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, outcome);
        Assert.AreEqual(ClientNext + 1001, harness.TakeSent().Single().Acknowledgement);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_BothSidesClosingAtOnce_PassesThroughClosingToTimeWait()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.TakeSent();

        var peerFin = harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext); // it did not see our FIN yet
        var ack = harness.TakeSent().Single();
        var finAcked = harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext + 1);
        var plainAck = harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext + 1);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, peerFin);
        Assert.AreEqual(ClientNext + 1, ack.Acknowledgement);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, finAcked);
        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, plainAck); // TIME-WAIT drops a plain ACK
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AFinThatAlsoAcknowledgesOurFin_GoesStraightToTimeWait()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.TakeSent();

        var outcome = harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext + 1);
        var plainAck = harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext + 1);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, outcome);
        Assert.AreEqual(ClientNext + 1, harness.TakeSent().Single().Acknowledgement);
        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, plainAck);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task DisposeAsync_ClosesGracefullyOnceAndAfterThePeersFinSendsTheLastFin()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext);
        harness.TakeSent();

        await connection.DisposeAsync();
        await connection.DisposeAsync();

        var fin = harness.TakeSent().Single();
        Assert.AreEqual(TcpFlags.Fin | TcpFlags.Ack, fin.Flags);
        harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext + 1);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task CompleteWritesAsync_BehindDataTheWindowHeldBack_SendsTheFinAfterTheLastDataByte()
    {
        var (harness, listener, connection) = await OpenAsync(clientWindow: 5);
        await using var _l = listener;
        await connection.WriteAsync(new byte[10], CancellationToken.None);
        var first = harness.TakeSent().Single();

        await connection.CompleteWritesAsync(CancellationToken.None);
        var noFinYet = harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 5, null, 100);
        var rest = harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 11, null, 100);

        Assert.AreEqual(5, first.Payload.Length);
        Assert.IsEmpty(noFinYet);
        Assert.HasCount(2, rest);
        Assert.AreEqual(5, rest[0].Payload.Length);
        Assert.AreEqual(ServerNext + 5, rest[0].Sequence);
        Assert.AreEqual(TcpFlags.Fin | TcpFlags.Ack, rest[1].Flags);
        Assert.AreEqual(ServerNext + 10, rest[1].Sequence);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AnAckOfOurFinInLastAckWithNothingElse_RemovesTheConnection()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, ServerNext);
        await connection.CompleteWritesAsync(CancellationToken.None);
        harness.TakeSent();

        var outcome = harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext + 1);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, outcome);
        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, harness.Send(TcpFlags.Ack, ClientNext + 1, ServerNext + 1));
    }
}
