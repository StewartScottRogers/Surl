using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>Out-of-order segments inside the receive window are held until the gap fills, then delivered in order (RFC 9293 section 3.10.7.4).</summary>
[TestClass]
public sealed class TunnelTcpReassemblyTests
{
    private const uint ClientNext = TcpHarness.ClientIsn + 1;
    private const uint ServerNext = TcpHarness.ServerIsn + 1;

    private static byte[] Bytes(int count, byte start = 0) => Enumerable.Range(0, count).Select(index => (byte)(start + index)).ToArray();

    private static async Task<(TcpHarness Harness, TunnelTcpListener Listener, IConnection Connection)> OpenAsync(TcpLimits? limits = null)
    {
        var harness = new TcpHarness(limits);
        var listener = harness.Endpoint.ListenTcp(80);
        var connection = await harness.ConnectAsync(listener);
        return (harness, listener, connection);
    }

    private static async Task<byte[]> ReadAllAvailableAsync(IConnection connection, int expected)
    {
        var buffer = new byte[expected + 8];
        var count = await connection.ReadAsync(buffer, CancellationToken.None);
        return buffer[..count];
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_SegmentsOutOfOrder_AreDeliveredInOrderOnceTheGapFills()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;

        var third = harness.Send(TcpFlags.Ack, ClientNext + 8, ServerNext, Bytes(4, 8));
        var thirdAck = harness.TakeSent().Single();
        var second = harness.Send(TcpFlags.Ack, ClientNext + 4, ServerNext, Bytes(4, 4));
        var secondAck = harness.TakeSent().Single();
        var first = harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));
        var firstAck = harness.TakeSent().Single();

        Assert.AreEqual(TunnelReceiveOutcome.TcpOutOfOrderQueued, third);
        Assert.AreEqual(TunnelReceiveOutcome.TcpOutOfOrderQueued, second);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, first);
        Assert.AreEqual(ClientNext, thirdAck.Acknowledgement);
        Assert.AreEqual(ClientNext, secondAck.Acknowledgement);
        Assert.AreEqual(ClientNext + 12, firstAck.Acknowledgement);
        Assert.AreEqual((ushort)(65535 - 12), firstAck.Window);
        CollectionAssert.AreEqual(Bytes(12), await ReadAllAvailableAsync(connection, 12));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_HeldBytes_AreNotReadableBeforeTheGapFills()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Ack, ClientNext + 4, ServerNext, Bytes(4, 4));

        var read = connection.ReadAsync(new byte[16], CancellationToken.None).AsTask();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));

        Assert.AreEqual(8, await read);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AFinAheadOfTheGap_IsAcceptedOnceTheGapFills()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext + 4, ServerNext);
        harness.TakeSent();

        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));
        var ack = harness.TakeSent().Single();

        Assert.AreEqual(ClientNext + 5, ack.Acknowledgement);
        CollectionAssert.AreEqual(Bytes(4), await ReadAllAvailableAsync(connection, 4));
        Assert.AreEqual(0, await connection.ReadAsync(new byte[4], CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AFinWithDataAheadOfTheGap_DeliversTheDataThenTheEndOfStream()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext + 4, ServerNext, Bytes(2, 4));

        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));

        CollectionAssert.AreEqual(Bytes(6), await ReadAllAvailableAsync(connection, 6));
        Assert.AreEqual(0, await connection.ReadAsync(new byte[4], CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AnInOrderSegmentThatCoversAHeldRun_DropsTheRunAndTakesTheRest()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Ack, ClientNext + 4, ServerNext, Bytes(2, 4)); // wholly inside what the next segment covers
        harness.Send(TcpFlags.Ack, ClientNext + 12, ServerNext, Bytes(4, 12)); // starts inside what the next segment covers

        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(14));
        var ack = harness.TakeSent().Last();

        Assert.AreEqual(ClientNext + 16, ack.Acknowledgement);
        CollectionAssert.AreEqual(Bytes(16), await ReadAllAvailableAsync(connection, 16));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_HeldBytes_StayWithinTheReceiveWindowAndSoWithinTheLimit()
    {
        var (harness, listener, connection) = await OpenAsync(new TcpLimits(BufferBytes: 8));
        await using var _l = listener;

        harness.Send(TcpFlags.Ack, ClientNext + 6, ServerNext, Bytes(10, 6)); // two bytes fit in the window of eight
        harness.Send(TcpFlags.Ack, ClientNext + 3, ServerNext, Bytes(2, 3));
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(3));
        var ack = harness.TakeSent().Last();

        Assert.AreEqual(ClientNext + 5, ack.Acknowledgement);
        Assert.AreEqual((ushort)3, ack.Window);
        Assert.HasCount(5, await ReadAllAvailableAsync(connection, 5));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_ARetransmissionOfHeldBytes_ChangesNothing()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Ack, ClientNext + 4, ServerNext, Bytes(4, 4));
        harness.Send(TcpFlags.Ack, ClientNext + 4, ServerNext, Bytes(4, 4));
        harness.Send(TcpFlags.Ack, ClientNext + 5, ServerNext, Bytes(2, 5));

        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));

        CollectionAssert.AreEqual(Bytes(8), await ReadAllAvailableAsync(connection, 8));
    }
}
