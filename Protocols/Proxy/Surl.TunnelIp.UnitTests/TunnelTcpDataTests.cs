using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

[TestClass]
public sealed class TunnelTcpDataTests
{
    private const uint ClientNext = TcpHarness.ClientIsn + 1;
    private const uint ServerNext = TcpHarness.ServerIsn + 1;

    private static byte[] Bytes(int count, byte start = 0) => Enumerable.Range(0, count).Select(index => (byte)(start + index)).ToArray();

    private static async Task<(TcpHarness Harness, TunnelTcpListener Listener, IConnection Connection)> OpenAsync(TcpLimits? limits = null, ushort clientWindow = 65535, ushort? clientMss = 1460)
    {
        var harness = new TcpHarness(limits);
        var listener = harness.Endpoint.ListenTcp(80);
        var connection = await harness.ConnectAsync(listener, 40000, clientMss, clientWindow);
        return (harness, listener, connection);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_InOrderData_IsReadAndAcknowledged()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        byte[] packet =
        [
            0x45, 0x00, 0x00, 0x2A, // IPv4: version 4, header 5 words, TOS 0, total length 42 = 20 + 20 + 2
            0x00, 0x02,             // identification 2
            0x40, 0x00,             // Don't Fragment
            0x40, 0x06,             // time to live 64, protocol 6, TCP
            0x26, 0x30,             // header checksum
            0x0A, 0x4D, 0x00, 0x02, // source 10.77.0.2
            0x0A, 0x4D, 0x00, 0x01, // destination 10.77.0.1
            0x9C, 0x40,             // TCP source port 40000
            0x00, 0x50,             // destination port 80
            0x00, 0x00, 0x03, 0xE9, // sequence number 1001, the first data byte
            0x00, 0x00, 0x10, 0x01, // acknowledgement number 4097, the server's next
            0x50,                   // data offset 5 words
            0x18,                   // flags: PSH and ACK
            0xFF, 0xFF,             // window 65535
            0x82, 0x4A,             // TCP checksum
            0x00, 0x00,             // urgent pointer 0
            0x68, 0x69,             // data "hi"
        ];

        var result = harness.Endpoint.Receive(packet);
        var buffer = new byte[16];
        var count = await connection.ReadAsync(buffer, CancellationToken.None);
        var ack = harness.TakeSent().Single();

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, result.Outcome);
        Assert.AreEqual(2, count);
        CollectionAssert.AreEqual(new byte[] { 0x68, 0x69 }, buffer[..2]);
        Assert.IsTrue(ack.ChecksumsValid);
        Assert.AreEqual(TcpFlags.Ack, ack.Flags);
        Assert.AreEqual(ServerNext, ack.Sequence);
        Assert.AreEqual(ClientNext + 2, ack.Acknowledgement);
        Assert.AreEqual((ushort)65533, ack.Window); // two bytes were queued when the ACK left
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task ReadAsync_WithASmallBuffer_ReturnsTheDataInPiecesInOrder()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(5));
        harness.Send(TcpFlags.Ack, ClientNext + 5, ServerNext, Bytes(3, 5));
        var buffer = new byte[6];

        var first = await connection.ReadAsync(buffer, CancellationToken.None);
        var firstBytes = buffer.ToArray();
        var second = await connection.ReadAsync(buffer, CancellationToken.None);

        Assert.AreEqual(6, first);
        Assert.AreEqual(2, second);
        CollectionAssert.AreEqual(new byte[] { 0, 1, 2, 3, 4, 5 }, firstBytes);
        CollectionAssert.AreEqual(new byte[] { 6, 7 }, buffer[..2]);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task ReadAsync_WaitsForDataThatArrivesLater()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        var buffer = new byte[4];

        var read = connection.ReadAsync(buffer, CancellationToken.None).AsTask();
        Assert.IsFalse(read.IsCompleted);
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, new byte[] { 9 });

        Assert.AreEqual(1, await read);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task ReadAsync_CutOffByItsToken_ThrowsOperationCanceled()
    {
        var (_, listener, connection) = await OpenAsync();
        await using var _l = listener;
        using var cancel = new CancellationTokenSource(50);

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await connection.ReadAsync(new byte[4], cancel.Token));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task ReadAsync_WithAnEmptyBuffer_Throws()
    {
        var (_, listener, connection) = await OpenAsync();
        await using var _l = listener;

        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await connection.ReadAsync(Memory<byte>.Empty, CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_DataAheadOfTheNextExpectedByte_IsHeldAndTheLastAckRepeated()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;

        var outcome = harness.Send(TcpFlags.Ack, ClientNext + 10, ServerNext, Bytes(4));
        var repeated = harness.TakeSent().Single();
        var inOrder = harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));

        Assert.AreEqual(TunnelReceiveOutcome.TcpOutOfOrderQueued, outcome);
        Assert.AreEqual(ClientNext, repeated.Acknowledgement);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, inOrder);
        Assert.AreEqual(4, await connection.ReadAsync(new byte[16], CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AFinAheadOfTheNextExpectedByte_WaitsForTheGapAndTheLastAckIsRepeated()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;

        var outcome = harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext + 3, ServerNext);

        Assert.AreEqual(TunnelReceiveOutcome.TcpOutOfOrderQueued, outcome);
        Assert.AreEqual(ClientNext, harness.TakeSent().Single().Acknowledgement);
        Assert.IsFalse(connection.ReadAsync(new byte[1], CancellationToken.None).AsTask().IsCompleted);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_ARetransmissionOfDataAlreadyReceived_IsDroppedAndAckedAgain()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));
        await connection.ReadAsync(new byte[16], CancellationToken.None);
        harness.TakeSent();

        var outcome = harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));

        Assert.AreEqual(TunnelReceiveOutcome.TcpOutsideWindowDropped, outcome);
        Assert.AreEqual(ClientNext + 4, harness.TakeSent().Single().Acknowledgement);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_ARetransmissionThatOverlapsWhatWasReceived_KeepsOnlyTheNewBytes()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));

        var outcome = harness.Send(TcpFlags.Ack, ClientNext + 2, ServerNext, Bytes(4, 2));
        var buffer = new byte[16];
        var count = await connection.ReadAsync(buffer, CancellationToken.None);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, outcome);
        Assert.AreEqual(6, count);
        CollectionAssert.AreEqual(Bytes(6), buffer[..6]);
    }

    [TestMethod]
    [Timeout(10000)]
    [DataRow(-100, 1, TunnelReceiveOutcome.TcpOutsideWindowDropped)] // starts and ends before the window: an old duplicate
    [DataRow(-1, 1, TunnelReceiveOutcome.TcpOutsideWindowDropped)] // the last byte before the window
    [DataRow(-1, 2, TunnelReceiveOutcome.TcpSegmentAccepted)] // the first byte is old, the second is the next expected
    [DataRow(3, 1, TunnelReceiveOutcome.TcpOutOfOrderQueued)] // a hole before it: acceptable in the window, so held
    [DataRow(8, 1, TunnelReceiveOutcome.TcpOutsideWindowDropped)] // starts at the end of the window of 8 bytes
    [DataRow(7, 4, TunnelReceiveOutcome.TcpOutOfOrderQueued)] // starts in the window and ends past it: the byte inside is held
    public async Task Receive_DataAtVariousOffsets_GetsTheRightOutcome(int offset, int length, TunnelReceiveOutcome expected)
    {
        var (harness, listener, connection) = await OpenAsync(new TcpLimits(BufferBytes: 8));
        await using var _l = listener;
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(1));
        await connection.ReadAsync(new byte[8], CancellationToken.None);
        harness.TakeSent();

        var outcome = harness.Send(TcpFlags.Ack, (uint)(ClientNext + 1 + offset), ServerNext, Bytes(length));

        Assert.AreEqual(expected, outcome);
    }
    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_DataBeyondTheReceiveBuffer_KeepsWhatFitsAndAdvertisesTheWindow()
    {
        var (harness, listener, connection) = await OpenAsync(new TcpLimits(BufferBytes: 4));
        await using var _l = listener;

        var outcome = harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(6));
        var ack = harness.TakeSent().Single();

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, outcome);
        Assert.AreEqual(ClientNext + 4, ack.Acknowledgement);
        Assert.AreEqual((ushort)0, ack.Window);
        Assert.AreEqual(4, await connection.ReadAsync(new byte[16], CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task ReadAsync_AfterTheWindowClosed_SendsAWindowUpdateOnce()
    {
        var (harness, listener, connection) = await OpenAsync(new TcpLimits(BufferBytes: 4));
        await using var _l = listener;
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(4));
        harness.TakeSent();

        var count = await connection.ReadAsync(new byte[2], CancellationToken.None);
        var update = harness.TakeSent().Single();
        await connection.ReadAsync(new byte[2], CancellationToken.None);

        Assert.AreEqual(2, count);
        Assert.AreEqual(TcpFlags.Ack, update.Flags);
        Assert.AreEqual((ushort)2, update.Window);
        Assert.IsEmpty(harness.TakeSent());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AtAZeroWindow_OnlyASegmentAtTheNextByteIsAcceptable()
    {
        var (harness, listener, _) = await OpenAsync(new TcpLimits(BufferBytes: 2));
        await using var _l = listener;
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, Bytes(2));
        harness.TakeSent();

        var data = harness.Send(TcpFlags.Ack, ClientNext + 2, ServerNext, Bytes(1));
        var pureAckAtNext = harness.Send(TcpFlags.Ack, ClientNext + 2, ServerNext);
        var pureAckElsewhere = harness.Send(TcpFlags.Ack, ClientNext + 3, ServerNext);

        Assert.AreEqual(TunnelReceiveOutcome.TcpOutsideWindowDropped, data);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, pureAckAtNext);
        Assert.AreEqual(TunnelReceiveOutcome.TcpOutsideWindowDropped, pureAckElsewhere);
    }

    [TestMethod]
    [Timeout(10000)]
    [DataRow(0, true)] // a pure ACK at the next byte
    [DataRow(5000, true)] // the peer has sent more than we took; its ACKs carry its newer sequence
    [DataRow(65535, false)] // at the window's end
    [DataRow(-1, false)] // before the window
    public async Task Receive_APureAckAtVariousOffsets_IsAcceptableOnlyInsideTheWindow(int offset, bool accepted)
    {
        var (harness, listener, _) = await OpenAsync();
        await using var _l = listener;

        var outcome = harness.Send(TcpFlags.Ack, (uint)(ClientNext + offset), ServerNext);

        Assert.AreEqual(accepted ? TunnelReceiveOutcome.TcpSegmentAccepted : TunnelReceiveOutcome.TcpOutsideWindowDropped, outcome);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_WithoutTheAckFlag_IsDropped()
    {
        var (harness, listener, _) = await OpenAsync();
        await using var _l = listener;

        var outcome = harness.Send(TcpFlags.Psh, ClientNext, 0, Bytes(2));

        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, outcome);
        Assert.IsEmpty(harness.TakeSent());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AnAcknowledgementOfBytesNeverSent_IsDroppedAndAnsweredWithAnAck()
    {
        var (harness, listener, _) = await OpenAsync();
        await using var _l = listener;

        var outcome = harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 1);

        Assert.AreEqual(TunnelReceiveOutcome.TcpOutsideWindowDropped, outcome);
        Assert.AreEqual(TcpFlags.Ack, harness.TakeSent().Single().Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_ASynInAnOpenConnection_GetsAChallengeAck()
    {
        var (harness, listener, _) = await OpenAsync();
        await using var _l = listener;

        var outcome = harness.Send(TcpFlags.Syn, ClientNext + 100, 0);

        Assert.AreEqual(TunnelReceiveOutcome.TcpChallengeAckSent, outcome);
        Assert.AreEqual(ClientNext, harness.TakeSent().Single().Acknowledgement);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AnExactReset_EndsTheConnectionAndItsReadsAndWritesThrow()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        var pendingRead = connection.ReadAsync(new byte[4], CancellationToken.None).AsTask();

        var outcome = harness.Send(TcpFlags.Rst, ClientNext, 0);

        Assert.AreEqual(TunnelReceiveOutcome.TcpConnectionReset, outcome);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await pendingRead);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await connection.ReadAsync(new byte[4], CancellationToken.None));
        await Assert.ThrowsExactlyAsync<IOException>(async () => await connection.WriteAsync(new byte[1], CancellationToken.None));
        await Assert.ThrowsExactlyAsync<IOException>(async () => await connection.CompleteWritesAsync(CancellationToken.None));
        await connection.DisposeAsync();
        connection.Abort();
        Assert.IsEmpty(harness.TakeSent());
        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AResetInTheWindowButNotNext_GetsAChallengeAckAndOneOutsideIsDropped()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;

        var inWindow = harness.Send(TcpFlags.Rst, ClientNext + 10, 0);
        var ack = harness.TakeSent().Single();
        var beyond = harness.Send(TcpFlags.Rst, ClientNext + 70000, 0);
        var before = harness.Send(TcpFlags.Rst, ClientNext - 5, 0);

        Assert.AreEqual(TunnelReceiveOutcome.TcpChallengeAckSent, inWindow);
        Assert.AreEqual(ClientNext, ack.Acknowledgement);
        Assert.AreEqual(TunnelReceiveOutcome.TcpOutsideWindowDropped, beyond);
        Assert.AreEqual(TunnelReceiveOutcome.TcpOutsideWindowDropped, before);
        Assert.IsEmpty(harness.TakeSent());
        Assert.IsNotNull(connection);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Abort_SendsAResetAndEndsTheConnection()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;

        connection.Abort();
        connection.Abort();
        var reset = harness.TakeSent().Single();

        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
        Assert.AreEqual(ServerNext, reset.Sequence);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await connection.ReadAsync(new byte[1], CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task AbortConnections_ResetsEveryConnectionAndEndsItsReads()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;

        harness.Endpoint.AbortConnections();
        var reset = harness.TakeSent().Single();

        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await connection.ReadAsync(new byte[1], CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task WriteAsync_SendsSegmentsOfAtMostTheMssWithinThePeersWindow()
    {
        var (harness, listener, connection) = await OpenAsync(clientMss: 1000);
        await using var _l = listener;

        await connection.WriteAsync(Bytes(2500), CancellationToken.None);
        var sent = harness.TakeSent();

        Assert.HasCount(3, sent);
        Assert.IsTrue(sent.All(segment => segment.ChecksumsValid && segment.Flags == (TcpFlags.Psh | TcpFlags.Ack)));
        CollectionAssert.AreEqual(new[] { 1000, 1000, 500 }, sent.Select(segment => segment.Payload.Length).ToArray());
        CollectionAssert.AreEqual(new[] { ServerNext, ServerNext + 1000, ServerNext + 2000 }, sent.Select(segment => segment.Sequence).ToArray());
        CollectionAssert.AreEqual(Bytes(2500), sent.SelectMany(segment => segment.Payload).ToArray());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task WriteAsync_HoldsBackWhatThePeersWindowDoesNotAllowAndSendsItWhenTheWindowOpens()
    {
        var (harness, listener, connection) = await OpenAsync(clientWindow: 10);
        await using var _l = listener;

        await connection.WriteAsync(Bytes(25), CancellationToken.None);
        var first = harness.TakeSent().Single();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 10, null, 20);
        var second = harness.TakeSent().Single();

        Assert.AreEqual(10, first.Payload.Length);
        Assert.AreEqual(15, second.Payload.Length);
        Assert.AreEqual(ServerNext + 10, second.Sequence);
        CollectionAssert.AreEqual(Bytes(15, 10), second.Payload);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task WriteAsync_WithAPeerWindowThatShrankBelowWhatIsInFlight_SendsNothingMore()
    {
        var (harness, listener, connection) = await OpenAsync(clientWindow: 10);
        await using var _l = listener;
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext, null, 4);

        await connection.WriteAsync(Bytes(5), CancellationToken.None);

        Assert.IsEmpty(harness.TakeSent());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task WriteAsync_PastTheSendBuffer_WaitsForAcknowledgementsAndThenFinishes()
    {
        var (harness, listener, connection) = await OpenAsync(new TcpLimits(BufferBytes: 8));
        await using var _l = listener;

        var write = connection.WriteAsync(Bytes(20), CancellationToken.None).AsTask();
        var firstSent = (await harness.TakeSentAsync(1)).Single();
        Assert.IsFalse(write.IsCompleted);
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 8);
        var secondSent = (await harness.TakeSentAsync(1)).Single();
        harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 16);
        var thirdSent = (await harness.TakeSentAsync(1)).Single();
        await write;

        Assert.AreEqual(8, firstSent.Payload.Length);
        CollectionAssert.AreEqual(Bytes(8, 8), secondSent.Payload);
        CollectionAssert.AreEqual(Bytes(4, 16), thirdSent.Payload);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task WriteAsync_WaitingForSpace_CutOffByItsToken_ThrowsOperationCanceled()
    {
        var (_, listener, connection) = await OpenAsync(new TcpLimits(BufferBytes: 4));
        await using var _l = listener;
        using var cancel = new CancellationTokenSource(50);

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await connection.WriteAsync(Bytes(9), cancel.Token));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task WriteAsync_AfterCompleteWrites_Throws()
    {
        var (_, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.CompleteWritesAsync(CancellationToken.None);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await connection.WriteAsync(new byte[1], CancellationToken.None));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AnAckOfSomeBytes_FreesTheSendBufferAndAnOldAckChangesNothing()
    {
        var (harness, listener, connection) = await OpenAsync();
        await using var _l = listener;
        await connection.WriteAsync(Bytes(10), CancellationToken.None);
        harness.TakeSent();

        var acked = harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 10, null, 500);
        var old = harness.Send(TcpFlags.Ack, ClientNext, ServerNext + 3, null, 7);
        await connection.WriteAsync(Bytes(600), CancellationToken.None);
        var sent = harness.TakeSent();

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, acked);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentAccepted, old);
        Assert.AreEqual(500, sent.Sum(segment => segment.Payload.Length)); // the old ACK's window of 7 was not taken
    }

    [TestMethod]
    public async Task Connection_UpgradeToTls_WithoutAnUpgrader_IsNotSupported()
    {
        var (_, listener, connection) = await OpenAsync();
        await using var _l = listener;

        await Assert.ThrowsExactlyAsync<NotSupportedException>(async () => await connection.UpgradeToTlsAsync(CancellationToken.None));
    }
}
