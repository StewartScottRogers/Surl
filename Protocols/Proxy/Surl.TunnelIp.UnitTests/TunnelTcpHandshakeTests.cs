using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

[TestClass]
public sealed class TunnelTcpHandshakeTests
{
    private const uint ClientNext = TcpHarness.ClientIsn + 1;
    private const uint ServerNext = TcpHarness.ServerIsn + 1;

    /// <summary>The SYN of RFC 9293 section 3.5 inside IPv4, field by field; both checksums were summed by hand.</summary>
    private static byte[] SynPacket() =>
    [
        0x45, 0x00, 0x00, 0x2C, // IPv4: version 4, header 5 words, TOS 0, total length 44 = 20 + 24
        0x00, 0x01,             // identification 1
        0x40, 0x00,             // Don't Fragment
        0x40, 0x06,             // time to live 64, protocol 6, TCP
        0x26, 0x2F,             // header checksum
        0x0A, 0x4D, 0x00, 0x02, // source 10.77.0.2
        0x0A, 0x4D, 0x00, 0x01, // destination 10.77.0.1
        0x9C, 0x40,             // TCP source port 40000
        0x00, 0x50,             // destination port 80
        0x00, 0x00, 0x03, 0xE8, // sequence number 1000
        0x00, 0x00, 0x00, 0x00, // acknowledgement number 0
        0x60,                   // data offset 6 words
        0x02,                   // flags: SYN
        0xFF, 0xFF,             // window 65535
        0xE3, 0x11,             // TCP checksum
        0x00, 0x00,             // urgent pointer 0
        0x02, 0x04, 0x05, 0xB4, // MSS option 1460
    ];

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_ASynToAListenedPort_SendsASynAckWithTheMssAndTheNextHandshakeAckGivesTheConnection()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);

        var synResult = harness.Endpoint.Receive(SynPacket());
        var synAck = harness.TakeSent().Single();

        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, synResult.Outcome);
        Assert.IsTrue(synAck.ChecksumsValid);
        Assert.AreEqual((ushort)80, synAck.SourcePort);
        Assert.AreEqual((ushort)40000, synAck.DestinationPort);
        Assert.AreEqual(TcpHarness.ServerIsn, synAck.Sequence);
        Assert.AreEqual(ClientNext, synAck.Acknowledgement);
        Assert.AreEqual(TcpFlags.Syn | TcpFlags.Ack, synAck.Flags);
        Assert.AreEqual((ushort)65535, synAck.Window);
        Assert.AreEqual((ushort)1380, synAck.MaxSegmentSize); // MTU 1420 less 40
        Assert.IsFalse(listener.AcceptAsync(new CancellationToken(true)).IsCompletedSuccessfully);

        var established = harness.Send(TcpFlags.Ack, ClientNext, ServerNext);
        var connection = await listener.AcceptAsync(CancellationToken.None);

        Assert.AreEqual(TunnelReceiveOutcome.TcpConnectionEstablished, established);
        Assert.IsEmpty(harness.TakeSent());
        Assert.AreEqual(new IPEndPoint(TunnelTestPackets.Client, 40000), connection.RemoteEndPoint);
        Assert.AreEqual(new IPEndPoint(TunnelTestPackets.Tunnel, 80), connection.LocalEndPoint);
        Assert.IsNull(connection.TlsSession);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_ASynToAnUnlistenedPort_IsAnsweredWithAResetThatAcknowledgesIt()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);

        var outcome = harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460, 40000, 81);
        var reset = harness.TakeSent().Single();

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, outcome);
        Assert.IsTrue(reset.ChecksumsValid);
        Assert.AreEqual((ushort)81, reset.SourcePort);
        Assert.AreEqual(0u, reset.Sequence);
        Assert.AreEqual(ClientNext, reset.Acknowledgement); // the SYN used one sequence number
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
        Assert.AreEqual((ushort)0, reset.Window);
    }

    [TestMethod]
    public void Receive_ASegmentWithAckToNoConnection_IsAnsweredWithAResetAtItsAcknowledgement()
    {
        var harness = new TcpHarness();

        var outcome = harness.Send(TcpFlags.Ack, 5, 777);
        var reset = harness.TakeSent().Single();

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, outcome);
        Assert.AreEqual(777u, reset.Sequence);
        Assert.AreEqual(TcpFlags.Rst, reset.Flags);
    }

    [TestMethod]
    public void Receive_AFinWithoutAckToNoConnection_IsAnsweredWithAResetThatAcknowledgesIt()
    {
        var harness = new TcpHarness();

        var outcome = harness.Send(TcpFlags.Fin, 10, 0, new byte[] { 1, 2, 3 });
        var reset = harness.TakeSent().Single();

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, outcome);
        Assert.AreEqual(14u, reset.Acknowledgement); // 3 data bytes and the FIN
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
    }

    [TestMethod]
    public async Task Receive_ASynAckToAListenedPort_IsAnsweredWithAReset()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);

        var outcome = harness.Send(TcpFlags.Syn | TcpFlags.Ack, 1, 2);

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, outcome);
        Assert.AreEqual(TcpFlags.Rst, harness.TakeSent().Single().Flags);
    }

    [TestMethod]
    public void Receive_AResetToNoConnection_IsDroppedInSilence()
    {
        var harness = new TcpHarness();

        var outcome = harness.Send(TcpFlags.Rst, 5, 0);

        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, outcome);
        Assert.IsEmpty(harness.TakeSent());
    }

    [TestMethod]
    public void Receive_BrokenSegments_GetNamedOutcomesAndNoAnswer()
    {
        var harness = new TcpHarness();
        var badChecksum = SynPacket();
        badChecksum[36] ^= 0x01; // the TCP checksum field
        var truncated = TcpWire.WrapInIp(TunnelTestPackets.Client, TunnelTestPackets.Tunnel, new byte[10]);

        Assert.AreEqual(TunnelReceiveOutcome.TcpBadChecksum, harness.Endpoint.Receive(badChecksum).Outcome);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentMalformed, harness.Endpoint.Receive(truncated).Outcome);
        Assert.IsEmpty(harness.TakeSent());
    }
    [TestMethod]
    public async Task Receive_ARepeatedSyn_RepeatsTheSynAck()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        var first = harness.TakeSent().Single();

        var outcome = harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, outcome);
        Assert.AreEqual(first.Sequence, harness.TakeSent().Single().Sequence);
    }

    [TestMethod]
    public async Task Receive_ASynOfAnotherSequenceOrWithAck_InAHandshakeIsDropped()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        harness.TakeSent();

        var otherSequence = harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn + 5, 0);
        var withAck = harness.Send(TcpFlags.Syn | TcpFlags.Ack, TcpHarness.ClientIsn, 1);

        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, otherSequence);
        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, withAck);
        Assert.IsEmpty(harness.TakeSent());
    }

    [TestMethod]
    public async Task Receive_InAHandshake_ASegmentWithoutAckIsDropped()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        harness.TakeSent();

        var outcome = harness.Send(TcpFlags.Psh, ClientNext, 0, new byte[] { 1 });

        Assert.AreEqual(TunnelReceiveOutcome.TcpDropped, outcome);
        Assert.IsEmpty(harness.TakeSent());
    }

    [TestMethod]
    public async Task Receive_InAHandshake_AWrongAcknowledgementIsAnsweredWithAReset()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        harness.TakeSent();

        var outcome = harness.Send(TcpFlags.Ack, ClientNext, 0x9999);
        var reset = harness.TakeSent().Single();

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, outcome);
        Assert.AreEqual(0x9999u, reset.Sequence);
        Assert.AreEqual(TcpFlags.Rst, reset.Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_InAHandshake_AnExactResetEndsItAndALaterAckGetsAReset()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        harness.TakeSent();

        var inexact = harness.Send(TcpFlags.Rst, ClientNext + 9, 0);
        var exact = harness.Send(TcpFlags.Rst, ClientNext, 0);
        var late = harness.Send(TcpFlags.Ack, ClientNext, ServerNext);

        Assert.AreEqual(TunnelReceiveOutcome.TcpOutsideWindowDropped, inexact);
        Assert.AreEqual(TunnelReceiveOutcome.TcpConnectionReset, exact);
        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, late);
        using var cancel = new CancellationTokenSource(50);
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await listener.AcceptAsync(cancel.Token));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_TheFinalAckWithData_YieldsTheConnectionWithItsBytesToRead()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        harness.TakeSent();

        var outcome = harness.Send(TcpFlags.Ack | TcpFlags.Psh, ClientNext, ServerNext, new byte[] { 0x68, 0x69 });
        var connection = await listener.AcceptAsync(CancellationToken.None);
        var buffer = new byte[10];
        var count = await connection.ReadAsync(buffer, CancellationToken.None);

        Assert.AreEqual(TunnelReceiveOutcome.TcpConnectionEstablished, outcome);
        Assert.AreEqual(2, count);
        Assert.AreEqual(ClientNext + 2, harness.TakeSent().Single().Acknowledgement);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AFinalAckWhenTheAcceptQueueIsFull_IsAnsweredWithAReset()
    {
        var harness = new TcpHarness(new TcpLimits(MaxPendingAccepts: 1));
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460, 40001);
        var firstSynAck = harness.TakeSent().Single();
        harness.Send(TcpFlags.Ack, ClientNext, firstSynAck.Sequence + 1, null, 65535, null, 40001);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460, 40002);
        var secondSynAck = harness.TakeSent().Single();

        var outcome = harness.Send(TcpFlags.Ack, ClientNext, secondSynAck.Sequence + 1, null, 65535, null, 40002);

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, outcome);
        var reset = harness.TakeSent().Single();
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
        Assert.AreEqual((ushort)40002, reset.DestinationPort);
    }

    [TestMethod]
    public void ListenTcp_APortTwice_Throws()
    {
        var harness = new TcpHarness();
        harness.Endpoint.ListenTcp(80);

        Assert.ThrowsExactly<InvalidOperationException>(() => harness.Endpoint.ListenTcp(80));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task DisposeAsync_OfTheListener_StopsListeningAndRefusesAccepts()
    {
        var harness = new TcpHarness();
        var listener = harness.Endpoint.ListenTcp(80);
        var accepted = await harness.ConnectAsync(listener);

        await listener.DisposeAsync();
        await listener.DisposeAsync();
        var afterDispose = harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460, 40003);

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, afterDispose);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await listener.AcceptAsync(CancellationToken.None));
        Assert.IsNotNull(accepted);
    }
    [TestMethod]
    [Timeout(10000)]
    public async Task DisposeAsync_OfTheListener_WithAConnectionNotYetAccepted_ResetsIt()
    {
        var harness = new TcpHarness();
        var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        var synAck = harness.TakeSent().Single();
        harness.Send(TcpFlags.Ack, ClientNext, synAck.Sequence + 1);

        await listener.DisposeAsync();

        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, harness.TakeSent().Single().Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task DisposeAsync_OfTheListener_BetweenSynAndFinalAck_ResetsTheFinalAck()
    {
        var harness = new TcpHarness();
        var listener = harness.Endpoint.ListenTcp(80);
        harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460);
        var synAck = harness.TakeSent().Single();
        await listener.DisposeAsync();

        var outcome = harness.Send(TcpFlags.Ack, ClientNext, synAck.Sequence + 1);

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, outcome);
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, harness.TakeSent().Single().Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task AcceptAsync_WaitingWhenTheListenerIsDisposed_ThrowsObjectDisposed()
    {
        var harness = new TcpHarness();
        var listener = harness.Endpoint.ListenTcp(80);
        var accept = listener.AcceptAsync(CancellationToken.None).AsTask();

        await listener.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await accept);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task ListenTcp_AfterTheListenerWasDisposed_TakesThePortAgain()
    {
        var harness = new TcpHarness();
        await harness.Endpoint.ListenTcp(80).DisposeAsync();

        await using var again = harness.Endpoint.ListenTcp(80);

        Assert.AreEqual((ushort)80, again.Port);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_ASynBeyondTheConnectionLimit_IsDroppedUntilATimeWaitExpires()
    {
        var harness = new TcpHarness(new TcpLimits(MaxConnections: 1, TimeWait: TimeSpan.FromSeconds(30)));
        await using var listener = harness.Endpoint.ListenTcp(80);
        var connection = await harness.ConnectAsync(listener, 40000);

        var refused = harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460, 40001);
        await connection.CompleteWritesAsync(CancellationToken.None);
        var fin = harness.TakeSent().Single();
        harness.Send(TcpFlags.Ack, ClientNext, fin.Sequence + 1);
        harness.Send(TcpFlags.Fin | TcpFlags.Ack, ClientNext, fin.Sequence + 1);
        harness.TakeSent();
        var stillFull = harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460, 40001);
        harness.Time.Advance(TimeSpan.FromSeconds(31));
        var freed = harness.Send(TcpFlags.Syn, TcpHarness.ClientIsn, 0, null, 65535, 1460, 40001);

        Assert.AreEqual(TunnelReceiveOutcome.TcpConnectionLimitReached, refused);
        Assert.AreEqual(TunnelReceiveOutcome.TcpConnectionLimitReached, stillFull);
        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, freed);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_TheSegmentSizeIsThePeersMssWithinOurOwnAndAFloor()
    {
        var harness = new TcpHarness();
        await using var listener = harness.Endpoint.ListenTcp(80);

        Assert.AreEqual(1380, await FirstSegmentSizeAsync(harness, listener, 40000, 9000)); // the peer asks for more than we offered
        Assert.AreEqual(1000, await FirstSegmentSizeAsync(harness, listener, 40001, 1000)); // the peer's smaller MSS wins
        Assert.AreEqual(536, await FirstSegmentSizeAsync(harness, listener, 40002, null)); // no option: RFC 9293 section 3.7.1's 536
        Assert.AreEqual(64, await FirstSegmentSizeAsync(harness, listener, 40003, 1)); // an absurd MSS is raised to the floor
    }

    private static async Task<int> FirstSegmentSizeAsync(TcpHarness harness, TunnelTcpListener listener, ushort sourcePort, ushort? peerMss)
    {
        var connection = await harness.ConnectAsync(listener, sourcePort, peerMss);
        await connection.WriteAsync(new byte[3000], CancellationToken.None);
        return harness.TakeSent().First().Payload.Length;
    }
}
