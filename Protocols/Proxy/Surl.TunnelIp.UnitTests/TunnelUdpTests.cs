using System.Net;

namespace Surl.TunnelIp;

/// <summary>Datagram listeners inside the tunnel (BL-2790): RFC 768 flows by inner endpoint, RFC 792 port unreachable for the rest.</summary>
[TestClass]
public sealed class TunnelUdpTests
{
    private static readonly byte[] Hi = [0x68, 0x69];

    private sealed class RecordingSink : ITunnelPacketSink
    {
        internal List<byte[]> Sent { get; } = [];

        public void Send(IPAddress destination, ReadOnlyMemory<byte> packet) => Sent.Add(packet.ToArray());
    }

    private static (TunnelEndpoint Endpoint, RecordingSink Sink) NewEndpoint(IPAddress? address = null)
    {
        var sink = new RecordingSink();
        return (new TunnelEndpoint(address ?? TunnelTestPackets.Tunnel, sink, new ManualTimeProvider(), new CountingIdentifierRandom()), sink);
    }

    /// <summary>An IPv4 packet from the client to the tunnel, written by the library's writers; the checksum bytes are pinned by hand elsewhere.</summary>
    private static byte[] Packet(ushort sourcePort, ushort destinationPort, byte[]? payload = null, byte sourceHost = 2)
    {
        var source = IPAddress.Parse($"10.77.0.{sourceHost}");
        var datagram = UdpDatagramWriter.Write(new UdpDatagram(sourcePort, destinationPort, payload ?? Hi), source, TunnelTestPackets.Tunnel);
        return Ipv4PacketWriter.Write(new Ipv4Packet(source, TunnelTestPackets.Tunnel, Ipv4Protocols.Udp, 1, 64, datagram));
    }

    [TestMethod]
    public async Task Receive_DatagramToServedPort_OpensAFlowWithTheClientsInnerEndPointAndTheFirstDatagram()
    {
        var (endpoint, sink) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);

        var result = endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);

        Assert.AreEqual(TunnelReceiveOutcome.UdpDelivered, result.Outcome);
        Assert.AreEqual(new IPEndPoint(TunnelTestPackets.Client, 40000), flow.RemoteEndPoint);
        Assert.AreEqual(new IPEndPoint(TunnelTestPackets.Tunnel, 5353), flow.LocalEndPoint);
        CollectionAssert.AreEqual(Hi, flow.FirstDatagram.ToArray());
        Assert.AreEqual(5353, listener.Port);
        Assert.IsEmpty(sink.Sent);
    }

    [TestMethod]
    public async Task SendAsync_WritesTheReplyFromTheServedPortWithTheRfc768ChecksumSummedByHand()
    {
        var (endpoint, sink) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);

        await flow.SendAsync(Hi, CancellationToken.None);

        var packet = sink.Sent.Single();
        byte[] expectedUdp = [0x14, 0xE9, 0x9C, 0x40, 0x00, 0x0A, 0xD1, 0xAA, 0x68, 0x69];
        CollectionAssert.AreEqual(expectedUdp, packet[20..]);
        var ip = Ipv4PacketReader.Read(packet).Packet!;
        Assert.AreEqual(Ipv4Protocols.Udp, ip.Protocol);
        Assert.AreEqual(TunnelTestPackets.Client, ip.Destination);
        Assert.AreEqual(TunnelTestPackets.Tunnel, ip.Source);
    }

    [TestMethod]
    public async Task Receive_SecondDatagramFromTheSameEndPoint_ReachesTheFlowAndOpensNoOther()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);

        var waiting = flow.ReceiveAsync(CancellationToken.None);
        var second = endpoint.Receive(Packet(40000, 5353, [1, 2, 3]));

        Assert.AreEqual(TunnelReceiveOutcome.UdpDelivered, second.Outcome);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, (await waiting).ToArray());
        using var none = new CancellationTokenSource();
        await none.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await listener.AcceptFlowAsync(none.Token));
    }

    [TestMethod]
    public async Task Receive_DatagramsFromTwoInnerEndPoints_OpenTwoFlowsThatNeverSeeEachOther()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);

        endpoint.Receive(Packet(40000, 5353, [1]));
        endpoint.Receive(Packet(40001, 5353, [2]));
        endpoint.Receive(Packet(40000, 5353, [3], sourceHost: 3));
        await using var first = await listener.AcceptFlowAsync(CancellationToken.None);
        await using var second = await listener.AcceptFlowAsync(CancellationToken.None);
        await using var third = await listener.AcceptFlowAsync(CancellationToken.None);
        endpoint.Receive(Packet(40001, 5353, [4]));

        Assert.AreEqual(new IPEndPoint(TunnelTestPackets.Client, 40000), first.RemoteEndPoint);
        Assert.AreEqual(new IPEndPoint(TunnelTestPackets.Client, 40001), second.RemoteEndPoint);
        Assert.AreEqual(new IPEndPoint(IPAddress.Parse("10.77.0.3"), 40000), third.RemoteEndPoint);
        CollectionAssert.AreEqual(new byte[] { 4 }, (await second.ReceiveAsync(CancellationToken.None)).ToArray());
        using var none = new CancellationTokenSource();
        await none.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await first.ReceiveAsync(none.Token));
    }

    [TestMethod]
    public void Receive_DatagramToAnUnservedPort_GetsPortUnreachableThatQuotesTheHeaderAndEightBytes()
    {
        var (endpoint, sink) = NewEndpoint();
        var offending = Packet(40000, 5353, [0x68, 0x69, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);

        var result = endpoint.Receive(offending);

        Assert.AreEqual(TunnelReceiveOutcome.UdpPortUnreachableSent, result.Outcome);
        var icmp = Ipv4PacketReader.Read(sink.Sent.Single()).Packet!.Payload.ToArray();
        Assert.AreEqual((byte)3, icmp[0]);
        Assert.AreEqual((byte)3, icmp[1]);
        Assert.AreEqual(0, InternetChecksum.Compute(icmp));
        CollectionAssert.AreEqual(offending[..28], icmp[8..]);
    }

    [TestMethod]
    public async Task Receive_AfterTheListenerIsDisposed_TheDatagramGetsPortUnreachableAgain()
    {
        var (endpoint, sink) = NewEndpoint();
        var listener = endpoint.ListenUdp(5353);
        await listener.DisposeAsync();
        await listener.DisposeAsync();

        var result = endpoint.Receive(TunnelTestPackets.UdpPacket());

        Assert.AreEqual(TunnelReceiveOutcome.UdpPortUnreachableSent, result.Outcome);
        Assert.HasCount(1, sink.Sent);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await listener.AcceptFlowAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task Receive_BadUdpChecksum_IsDroppedAndOpensNoFlow()
    {
        var (endpoint, sink) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        var packet = TunnelTestPackets.UdpPacket();
        packet[26] ^= 0x01;

        var result = endpoint.Receive(packet);

        Assert.AreEqual(TunnelReceiveOutcome.UdpRejected, result.Outcome);
        Assert.IsEmpty(sink.Sent);
        using var none = new CancellationTokenSource();
        await none.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await listener.AcceptFlowAsync(none.Token));
    }

    [TestMethod]
    public async Task Receive_ZeroChecksumOverIpv4_IsAcceptedBecauseRfc768MakesItOptional()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        var packet = TunnelTestPackets.UdpPacket();
        packet[26] = 0;
        packet[27] = 0;

        var result = endpoint.Receive(packet);

        Assert.AreEqual(TunnelReceiveOutcome.UdpDelivered, result.Outcome);
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);
        CollectionAssert.AreEqual(Hi, flow.FirstDatagram.ToArray());
    }

    [TestMethod]
    public async Task Receive_MoreThan64DatagramsWaiting_DropsTheOnesBeyondTheInbox()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);

        var outcomes = Enumerable.Range(0, 65).Select(_ => endpoint.Receive(Packet(40000, 5353)).Outcome).ToList();

        Assert.AreEqual(64, outcomes.Count(outcome => outcome == TunnelReceiveOutcome.UdpDelivered));
        Assert.AreEqual(TunnelReceiveOutcome.UdpDropped, outcomes[^1]);
        await flow.ReceiveAsync(CancellationToken.None);
    }

    [TestMethod]
    public async Task Receive_MoreThan128FlowsNotYetAccepted_DropsTheDatagramThatWouldOpenTheNext()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);

        var outcomes = Enumerable.Range(0, 129).Select(index => endpoint.Receive(Packet((ushort)(1000 + index), 5353)).Outcome).ToList();

        Assert.AreEqual(128, outcomes.Count(outcome => outcome == TunnelReceiveOutcome.UdpDelivered));
        Assert.AreEqual(TunnelReceiveOutcome.UdpDropped, outcomes[^1]);
        await using var accepted = await listener.AcceptFlowAsync(CancellationToken.None);
        Assert.AreEqual(TunnelReceiveOutcome.UdpDelivered, endpoint.Receive(Packet(5000, 5353)).Outcome);
    }

    [TestMethod]
    public async Task Receive_MoreThan1024FlowEntries_DropsTheDatagramThatWouldOpenAnother()
    {
        var (endpoint, _) = NewEndpoint();
        List<TunnelUdpListener> listeners = [];
        for (ushort port = 6000; port < 6009; port++)
        {
            listeners.Add(endpoint.ListenUdp(port));
        }

        var outcomes = new List<TunnelReceiveOutcome>();
        for (int index = 0; index < 1025; index++)
        {
            outcomes.Add(endpoint.Receive(Packet((ushort)(1000 + index % 128), (ushort)(6000 + index / 128))).Outcome);
        }

        Assert.AreEqual(1024, outcomes.Count(outcome => outcome == TunnelReceiveOutcome.UdpDelivered));
        Assert.AreEqual(TunnelReceiveOutcome.UdpDropped, outcomes[^1]);
        foreach (var listener in listeners)
        {
            await listener.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task MoveToNewLocalPortAsync_SendsFromAndReceivesOnTheNewPortAndDropsTheListenPort()
    {
        var (endpoint, sink) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);

        await flow.MoveToNewLocalPortAsync(CancellationToken.None);

        var moved = (IPEndPoint)flow.LocalEndPoint;
        Assert.AreEqual(49152, moved.Port);
        await flow.SendAsync(Hi, CancellationToken.None);
        Assert.AreEqual((ushort)49152, System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(sink.Sent.Single().AsSpan(20)));
        Assert.AreEqual(TunnelReceiveOutcome.UdpDelivered, endpoint.Receive(Packet(40000, 49152, [9])).Outcome);
        CollectionAssert.AreEqual(new byte[] { 9 }, (await flow.ReceiveAsync(CancellationToken.None)).ToArray());
        Assert.AreEqual(TunnelReceiveOutcome.UdpDropped, endpoint.Receive(Packet(40000, 5353)).Outcome);
        Assert.AreEqual(TunnelReceiveOutcome.UdpDropped, endpoint.Receive(Packet(40000, 49152, [1], sourceHost: 3)).Outcome);
    }

    [TestMethod]
    public async Task MoveToNewLocalPortAsync_AgainReleasesThePreviousPortAndSkipsServedPorts()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        await using var taken = endpoint.ListenUdp(49153);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);

        await flow.MoveToNewLocalPortAsync(CancellationToken.None);
        await flow.MoveToNewLocalPortAsync(CancellationToken.None);

        Assert.AreEqual(49154, ((IPEndPoint)flow.LocalEndPoint).Port);
        Assert.AreEqual(TunnelReceiveOutcome.UdpPortUnreachableSent, endpoint.Receive(Packet(40000, 49152)).Outcome);
    }

    [TestMethod]
    public async Task MoveToNewLocalPortAsync_EveryEphemeralPortServed_FailsWithIOException()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);
        for (int port = 49152; port <= ushort.MaxValue; port++)
        {
            endpoint.ListenUdp((ushort)port);
        }

        await Assert.ThrowsExactlyAsync<IOException>(async () => await flow.MoveToNewLocalPortAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task DisposeAsync_OnAFlowThatMoved_EndsItAndFreesBothPorts()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        var flow = await listener.AcceptFlowAsync(CancellationToken.None);
        await flow.MoveToNewLocalPortAsync(CancellationToken.None);

        await flow.DisposeAsync();
        await flow.DisposeAsync();

        Assert.AreEqual(TunnelReceiveOutcome.UdpPortUnreachableSent, endpoint.Receive(Packet(40000, 49152)).Outcome);
        Assert.AreEqual(TunnelReceiveOutcome.UdpDelivered, endpoint.Receive(Packet(40000, 5353)).Outcome);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await flow.ReceiveAsync(CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await flow.SendAsync(Hi, CancellationToken.None));
    }

    [TestMethod]
    public async Task EndDatagramFlows_EndsEveryFlowIncludingAWaitingReceive()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        endpoint.Receive(Packet(40001, 5353));
        var first = await listener.AcceptFlowAsync(CancellationToken.None);
        var second = await listener.AcceptFlowAsync(CancellationToken.None);
        await second.MoveToNewLocalPortAsync(CancellationToken.None);
        var waiting = first.ReceiveAsync(CancellationToken.None).AsTask();

        endpoint.EndDatagramFlows();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await waiting);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await second.ReceiveAsync(CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await second.SendAsync(Hi, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await second.MoveToNewLocalPortAsync(CancellationToken.None));
        await first.DisposeAsync();
        await second.DisposeAsync();
    }

    [TestMethod]
    public async Task DisposeAsync_OnTheListener_EndsFlowsStillWaitingToBeAcceptedButNotAcceptedOnes()
    {
        var (endpoint, _) = NewEndpoint();
        var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var accepted = await listener.AcceptFlowAsync(CancellationToken.None);
        endpoint.Receive(Packet(40001, 5353));

        await listener.DisposeAsync();

        Assert.AreEqual(TunnelReceiveOutcome.UdpDelivered, endpoint.Receive(Packet(40000, 5353)).Outcome);
        Assert.AreEqual(TunnelReceiveOutcome.UdpPortUnreachableSent, endpoint.Receive(Packet(40001, 5353)).Outcome);
    }

    [TestMethod]
    public void ListenUdp_PortAlreadyServed_Throws()
    {
        var (endpoint, _) = NewEndpoint();
        _ = endpoint.ListenUdp(5353);

        Assert.ThrowsExactly<InvalidOperationException>(() => endpoint.ListenUdp(5353));
    }

    [TestMethod]
    public async Task FlowCalls_WithACancelledToken_ThrowOperationCanceled()
    {
        var (endpoint, _) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await flow.ReceiveAsync(cancelled.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await flow.SendAsync(Hi, cancelled.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await flow.MoveToNewLocalPortAsync(cancelled.Token));
    }

    [TestMethod]
    public async Task SendAsync_LargestDatagramThatFitsOneIpv4Packet_IsSentAndOneByteMoreIsAnIOException()
    {
        var (endpoint, sink) = NewEndpoint();
        await using var listener = endpoint.ListenUdp(5353);
        endpoint.Receive(TunnelTestPackets.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);

        await flow.SendAsync(new byte[65507], CancellationToken.None);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await flow.SendAsync(new byte[65508], CancellationToken.None));

        Assert.HasCount(1, sink.Sent);
    }

    [TestMethod]
    public async Task Ipv6_DatagramFlow_AnswersFromTheServedPortWithTheIpv6PseudoHeaderChecksum()
    {
        var harness = new Ipv6Harness();
        await using var listener = harness.Endpoint.ListenUdp(5353);

        var result = harness.Endpoint.Receive(Ipv6Wire.UdpPacket());
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);
        await flow.SendAsync(Hi, CancellationToken.None);

        Assert.AreEqual(TunnelReceiveOutcome.UdpDelivered, result.Outcome);
        Assert.AreEqual(new IPEndPoint(Ipv6Wire.Client, 40000), flow.RemoteEndPoint);
        var packet = harness.TakePackets().Single();
        Assert.AreEqual((byte)17, packet[6]);
        var udp = packet[40..];
        Assert.AreEqual(0, Ipv6Wire.PseudoChecksum(Ipv6Wire.Tunnel, Ipv6Wire.Client, 17, udp));
        CollectionAssert.AreEqual(Hi, udp[8..]);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await flow.SendAsync(new byte[65528], CancellationToken.None));
    }
}
