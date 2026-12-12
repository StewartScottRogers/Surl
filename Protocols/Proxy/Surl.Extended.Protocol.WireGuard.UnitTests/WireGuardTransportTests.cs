using System.Buffers.Binary;
using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

[TestClass]
public sealed class WireGuardTransportTests
{
    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();
    private readonly RecordingWireGuardPacketSink sink = new();

    [TestMethod]
    public async Task Receive_PacketSealedByTheInitiator_IsDeliveredWithoutItsPaddingAndConfirmsTheKey()
    {
        var (server, keys, index) = await EstablishedAsync();
        byte[] packet = Ipv4Packet(40);

        var outcome = await ReceiveAsync(server, Transport(keys, index, 0, packet));

        Assert.AreEqual(WireGuardTransportOutcome.Delivered, outcome);
        Assert.HasCount(1, sink.Received);
        CollectionAssert.AreEqual(packet, sink.Received[0].Packet);
        CollectionAssert.AreEqual(ClientPublicKey(), sink.Received[0].PeerPublicKey);
        var established = (TunnelSessionEvent)events.Events.OfType<TunnelSessionEvent>().Single();
        Assert.AreEqual(TunnelSessionEvent.Established, established.State);
        Assert.AreEqual(Convert.ToBase64String(ClientPublicKey()), established.PeerPublicKey);
        Assert.AreEqual(1, established.PacketsReceived);
        Assert.AreEqual(40, established.BytesReceived);
        Assert.AreEqual("wireguard", established.Scheme);
    }

    [TestMethod]
    public async Task Receive_ReplayedCounter_IsDroppedAndDeliveredOnce()
    {
        var (server, keys, index) = await EstablishedAsync();
        byte[] message = Transport(keys, index, 3, Ipv4Packet(20));

        var first = await ReceiveAsync(server, message);
        var again = await ReceiveAsync(server, message);

        Assert.AreEqual(WireGuardTransportOutcome.Delivered, first);
        Assert.AreEqual(WireGuardTransportOutcome.CounterRefused, again);
        Assert.HasCount(1, sink.Received);
    }

    [TestMethod]
    public async Task Receive_CounterOlderThanTheWindow_IsDroppedButOneInsideIsTaken()
    {
        var (server, keys, index) = await EstablishedAsync();
        await ReceiveAsync(server, Transport(keys, index, 10000, Ipv4Packet(20)));

        var tooOld = await ReceiveAsync(server, Transport(keys, index, 10000 - 8192, Ipv4Packet(20)));
        var inside = await ReceiveAsync(server, Transport(keys, index, 10000 - 8191, Ipv4Packet(20)));

        Assert.AreEqual(WireGuardTransportOutcome.CounterRefused, tooOld);
        Assert.AreEqual(WireGuardTransportOutcome.Delivered, inside);
        Assert.HasCount(2, sink.Received);
    }

    [TestMethod]
    public async Task Receive_CounterAtTheMessageLimit_IsDropped()
    {
        var (server, keys, index) = await EstablishedAsync();

        var outcome = await ReceiveAsync(server, Transport(keys, index, WireGuardLimits.RejectAfterMessages, Ipv4Packet(20)));

        Assert.AreEqual(WireGuardTransportOutcome.CounterRefused, outcome);
        Assert.IsEmpty(sink.Received);
    }

    [TestMethod]
    [DataRow(16)]
    [DataRow(40)]
    public async Task Receive_TamperedTagOrBody_IsDroppedAndTakesNoCounter(int tamperedAt)
    {
        var (server, keys, index) = await EstablishedAsync();
        byte[] message = Transport(keys, index, 0, Ipv4Packet(20));
        byte[] tampered = [.. message];
        tampered[Math.Min(tamperedAt, message.Length - 1)] ^= 1;

        var bad = await ReceiveAsync(server, tampered);
        var good = await ReceiveAsync(server, message);

        Assert.AreEqual(WireGuardTransportOutcome.BadTag, bad);
        Assert.AreEqual(WireGuardTransportOutcome.Delivered, good);
    }

    [TestMethod]
    public async Task Receive_MessageForAnotherKey_IsDropped()
    {
        var (server, keys, index) = await EstablishedAsync();
        var wrongKeys = new NoiseTransportKeys(WireGuardTestKit.Key(1), keys.ReceiveKey);

        var outcome = await ReceiveAsync(server, Transport(wrongKeys, index, 0, Ipv4Packet(20)));

        Assert.AreEqual(WireGuardTransportOutcome.BadTag, outcome);
    }

    [TestMethod]
    public async Task Receive_UnknownReceiverIndex_IsDropped()
    {
        var (server, keys, index) = await EstablishedAsync();

        var outcome = await ReceiveAsync(server, Transport(keys, index + 1000, 0, Ipv4Packet(20)));

        Assert.AreEqual(WireGuardTransportOutcome.UnknownSession, outcome);
    }

    [TestMethod]
    public async Task Receive_NotTransportFrames_AreDropped()
    {
        var (server, keys, index) = await EstablishedAsync();
        byte[] good = Transport(keys, index, 0, Ipv4Packet(20));
        byte[] wrongType = [.. good];
        wrongType[0] = 3;
        byte[] reserved = [.. good];
        reserved[2] = 1;

        Assert.AreEqual(WireGuardTransportOutcome.NotTransportData, await ReceiveAsync(server, good[..31]));
        Assert.AreEqual(WireGuardTransportOutcome.NotTransportData, await ReceiveAsync(server, wrongType));
        Assert.AreEqual(WireGuardTransportOutcome.NotTransportData, await ReceiveAsync(server, reserved));
        Assert.IsEmpty(sink.Received);
    }

    [TestMethod]
    public async Task Receive_EmptyPacket_IsAKeepaliveThatConfirmsTheKeyAndIsNotHandedOn()
    {
        var (server, keys, index) = await EstablishedAsync();

        var outcome = await ReceiveAsync(server, Transport(keys, index, 0, []));

        Assert.AreEqual(WireGuardTransportOutcome.KeepaliveReceived, outcome);
        Assert.HasCount(32, Transport(keys, index, 0, []));
        Assert.IsEmpty(sink.Received);
        Assert.AreEqual(TunnelSessionEvent.Established, events.Events.OfType<TunnelSessionEvent>().Single().State);
    }

    [TestMethod]
    public async Task Receive_AfterRejectAfterTime_IsDroppedAndTheEndIsPublished()
    {
        var (server, keys, index) = await EstablishedAsync();
        await ReceiveAsync(server, Transport(keys, index, 0, Ipv4Packet(20)));
        DateTimeOffset almost = WireGuardTestKit.Epoch.AddSeconds(179).AddMilliseconds(999);

        var before = await ReceiveAsync(server, Transport(keys, index, 1, Ipv4Packet(20)), almost);
        var after = await ReceiveAsync(server, Transport(keys, index, 2, Ipv4Packet(20)), WireGuardTestKit.Epoch.AddSeconds(180));

        Assert.AreEqual(WireGuardTransportOutcome.Delivered, before);
        Assert.AreEqual(WireGuardTransportOutcome.UnknownSession, after);
        Assert.AreEqual(0, server.SessionCount);
        var ended = events.Events.OfType<TunnelSessionEvent>().Last();
        Assert.AreEqual(TunnelSessionEvent.Ended, ended.State);
        Assert.AreEqual(2, ended.PacketsReceived);
    }

    [TestMethod]
    public async Task Receive_ExpiredSessionThatWasNeverConfirmed_EndsWithoutAnEvent()
    {
        var (server, _, _) = await EstablishedAsync();

        var outcome = await ReceiveAsync(server, new byte[40].Select((_, n) => n == 0 ? (byte)4 : (byte)0).ToArray(), WireGuardTestKit.Epoch.AddSeconds(181));

        Assert.AreEqual(WireGuardTransportOutcome.UnknownSession, outcome);
        Assert.AreEqual(0, server.SessionCount);
        Assert.IsEmpty(events.Events.OfType<TunnelSessionEvent>());
    }

    [TestMethod]
    public async Task Send_ConfirmedSession_PadsTheSealedPacketAndTheInitiatorOpensIt()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        await server.ReceiveTransportAsync(Transport(keys, index, 0, Ipv4Packet(20)), flow, Context());
        byte[] packet = Ipv4Packet(33);

        var first = await server.SendPacketAsync(ClientPublicKey(), packet, CancellationToken.None);
        var second = await server.SendPacketAsync(ClientPublicKey(), Array.Empty<byte>(), CancellationToken.None);

        Assert.AreEqual(WireGuardSendOutcome.Sent, first);
        Assert.AreEqual(WireGuardSendOutcome.Sent, second);
        byte[] message = flow.Sent[0];
        Assert.AreEqual(4, message[0]);
        CollectionAssert.AreEqual(new byte[3], message[1..4]);
        Assert.AreEqual(ClientIndex, BinaryPrimitives.ReadUInt32LittleEndian(message.AsSpan(4)));
        Assert.AreEqual(0UL, BinaryPrimitives.ReadUInt64LittleEndian(message.AsSpan(8)));
        Assert.AreEqual(16 + 48 + 16, message.Length); // 33 bytes padded to 48, plus the tag
        byte[]? opened = TestAead.OpenCounter(keys.ReceiveKey, 0, message[16..]);
        CollectionAssert.AreEqual((byte[])[.. packet, .. new byte[15]], opened);
        Assert.HasCount(32, flow.Sent[1]); // a keepalive: the header and the tag alone
        Assert.AreEqual(1UL, BinaryPrimitives.ReadUInt64LittleEndian(flow.Sent[1].AsSpan(8)));
        CollectionAssert.AreEqual(Array.Empty<byte>(), TestAead.OpenCounter(keys.ReceiveKey, 1, flow.Sent[1][16..]));
    }

    [TestMethod]
    public async Task Send_SessionNotYetConfirmedOrUnknownClient_HasNoSession()
    {
        var (server, _, _) = await EstablishedAsync();

        Assert.AreEqual(WireGuardSendOutcome.NoSession, await server.SendPacketAsync(ClientPublicKey(), Ipv4Packet(20), CancellationToken.None));
        Assert.AreEqual(WireGuardSendOutcome.NoSession, await server.SendPacketAsync(WireGuardTestKit.Key(9), Ipv4Packet(20), CancellationToken.None));
    }

    [TestMethod]
    public async Task Send_AfterRejectAfterTime_HasNoSessionAndEndsIt()
    {
        var (server, keys, index) = await EstablishedAsync();
        await server.ReceiveTransportAsync(
            Transport(keys, index, 0, []), new ScriptedDatagramFlow([]), Context(WireGuardTestKit.Epoch));
        server.FindSession(index)!.ReplyPath = new WireGuardReplyPath(new ScriptedDatagramFlow([]), Context(WireGuardTestKit.Epoch.AddSeconds(180)));

        var outcome = await server.SendPacketAsync(ClientPublicKey(), Ipv4Packet(20), CancellationToken.None);

        Assert.AreEqual(WireGuardSendOutcome.NoSession, outcome);
        Assert.AreEqual(TunnelSessionEvent.Ended, events.Events.OfType<TunnelSessionEvent>().Last().State);
    }

    [TestMethod]
    public async Task Send_PastTheMessageLimit_IsRefused()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        await server.ReceiveTransportAsync(Transport(keys, index, 0, []), flow, Context());
        server.FindSession(index)!.NextSendCounter = WireGuardLimits.RejectAfterMessages - 1;

        var last = await server.SendPacketAsync(ClientPublicKey(), Ipv4Packet(20), CancellationToken.None);
        var over = await server.SendPacketAsync(ClientPublicKey(), Ipv4Packet(20), CancellationToken.None);

        Assert.AreEqual(WireGuardSendOutcome.Sent, last);
        Assert.AreEqual(WireGuardSendOutcome.CounterExhausted, over);
        Assert.HasCount(1, flow.Sent);
        Assert.AreEqual(WireGuardLimits.RejectAfterMessages, server.FindSession(index)!.NextSendCounter);
    }

    [TestMethod]
    public async Task Rekey_SecondHandshakeConfirmed_KeepsThePreviousSessionAndPublishesRekeyed()
    {
        var (server, first, firstIndex) = await EstablishedAsync();
        await ReceiveAsync(server, Transport(first, firstIndex, 0, Ipv4Packet(20)));
        var (second, secondIndex) = await HandshakeAsync(server, WireGuardTestKit.Epoch.AddSeconds(10), 2);

        var confirmed = await ReceiveAsync(server, Transport(second, secondIndex, 0, Ipv4Packet(20)));
        var previous = await ReceiveAsync(server, Transport(first, firstIndex, 1, Ipv4Packet(20)));

        Assert.AreEqual(WireGuardTransportOutcome.Delivered, confirmed);
        Assert.AreEqual(WireGuardTransportOutcome.Delivered, previous);
        Assert.AreEqual(2, server.SessionCount);
        Assert.HasCount(2, events.Events.OfType<TunnelSessionEvent>().ToList());
        Assert.AreEqual(TunnelSessionEvent.Rekeyed, events.Events.OfType<TunnelSessionEvent>().Last().State);
    }

    [TestMethod]
    public async Task Rekey_ThirdSessionConfirmed_ForgetsTheOldestAndPublishesItsEnd()
    {
        var (server, first, firstIndex) = await EstablishedAsync();
        await ReceiveAsync(server, Transport(first, firstIndex, 0, Ipv4Packet(20)));
        var (second, secondIndex) = await HandshakeAsync(server, WireGuardTestKit.Epoch.AddSeconds(10), 2);
        await ReceiveAsync(server, Transport(second, secondIndex, 0, Ipv4Packet(20)));
        var (third, thirdIndex) = await HandshakeAsync(server, WireGuardTestKit.Epoch.AddSeconds(20), 3);

        await ReceiveAsync(server, Transport(third, thirdIndex, 0, Ipv4Packet(20)));
        var dropped = await ReceiveAsync(server, Transport(first, firstIndex, 5, Ipv4Packet(20)));

        Assert.AreEqual(WireGuardTransportOutcome.UnknownSession, dropped);
        Assert.AreEqual(2, server.SessionCount);
        var ended = events.Events.OfType<TunnelSessionEvent>().Single(e => e.State == TunnelSessionEvent.Ended);
        Assert.AreEqual(1, ended.PacketsReceived);
    }

    [TestMethod]
    public async Task Rekey_ConfirmingANewSession_ForgetsOlderUnconfirmedAnswersToo()
    {
        var (server, _, _) = await EstablishedAsync();
        var (second, secondIndex) = await HandshakeAsync(server, WireGuardTestKit.Epoch.AddSeconds(10), 2);

        await ReceiveAsync(server, Transport(second, secondIndex, 0, Ipv4Packet(20)));

        Assert.AreEqual(1, server.SessionCount);
        Assert.IsEmpty(events.Events.OfType<TunnelSessionEvent>().Where(e => e.State == TunnelSessionEvent.Ended));
    }

    [TestMethod]
    public async Task Handshake_PastTheSessionCapacity_PublishesTheEndOfAConfirmedSessionItEvicts()
    {
        var client = WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9));
        var server = new WireGuardProtocolServer(
            WireGuardTestKit.Key(7), [new WireGuardPeer(client.StaticPublicKey)], new FixedWireGuardRandom(10, 11), sink, 1);
        var (keys, index) = await HandshakeAsync(server, WireGuardTestKit.Epoch, 1);
        await ReceiveAsync(server, Transport(keys, index, 0, []));

        await HandshakeAsync(server, WireGuardTestKit.Epoch.AddSeconds(1), 2);

        Assert.AreEqual(1, server.SessionCount);
        Assert.AreEqual(TunnelSessionEvent.Ended, events.Events.OfType<TunnelSessionEvent>().Last().State);
    }

    [TestMethod]
    public async Task Cookie_UnderLoadWithoutMac2_GetsACookieReplyAndARetryWithTheRightMac2IsAnswered()
    {
        var server = NewServer(out _);
        await TakeSeventeenInitiationsAsync(server);
        var (initiation, flow) = await LateInitiationAsync(server, 100);

        var outcome = await server.AnswerAsync(initiation, flow, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.CookieReplied, outcome);
        byte[] reply = flow.Sent.Single();
        Assert.HasCount(64, reply);
        Assert.AreEqual(3, reply[0]);
        CollectionAssert.AreEqual(new byte[3], reply[1..4]);
        Assert.AreEqual(100u, BinaryPrimitives.ReadUInt32LittleEndian(reply.AsSpan(4)));
        byte[] cookie = OpenCookie(server, reply, initiation);
        Assert.HasCount(16, cookie);
        byte[] retry = WithMac2(initiation, cookie);
        var retryFlow = new ScriptedDatagramFlow([]);
        var answered = await server.AnswerAsync(retry, retryFlow, Context());
        Assert.AreEqual(WireGuardInitiationOutcome.Answered, answered);
        Assert.HasCount(92, retryFlow.Sent.Single());
    }

    [TestMethod]
    public async Task Cookie_WrongMac2OrACookieForAnotherEndpoint_GetsAnotherCookieReply()
    {
        var server = NewServer(out _);
        await TakeSeventeenInitiationsAsync(server);
        var (initiation, flow) = await LateInitiationAsync(server, 100);
        await server.AnswerAsync(initiation, flow, Context());
        byte[] cookie = OpenCookie(server, flow.Sent.Single(), initiation);
        var otherEndpoint = new ScriptedDatagramFlow([]) { RemoteEndPoint = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 40001) };
        byte[] wrong = WithMac2(initiation, new byte[16]);

        var wrongOutcome = await server.AnswerAsync(wrong, new ScriptedDatagramFlow([]), Context());
        var otherOutcome = await server.AnswerAsync(WithMac2(initiation, cookie), otherEndpoint, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.CookieReplied, wrongOutcome);
        Assert.AreEqual(WireGuardInitiationOutcome.CookieReplied, otherOutcome);
        Assert.HasCount(1, otherEndpoint.Sent);
    }

    [TestMethod]
    public async Task Cookie_OnceTheBurstAgesOut_NoMac2IsNeeded()
    {
        var server = NewServer(out _);
        await TakeSeventeenInitiationsAsync(server);
        var (initiation, flow) = await LateInitiationAsync(server, 100);

        var outcome = await server.AnswerAsync(initiation, flow, Context(WireGuardTestKit.Epoch.AddSeconds(1)));

        Assert.AreEqual(WireGuardInitiationOutcome.Answered, outcome);
    }

    [TestMethod]
    public async Task Cookie_SecretRotatesAfterOneHundredTwentySeconds_SoAnOldCookieNoLongerFits()
    {
        var server = NewServer(out _);
        await TakeSeventeenInitiationsAsync(server);
        var (initiation, flow) = await LateInitiationAsync(server, 100);
        await server.AnswerAsync(initiation, flow, Context());
        byte[] oldCookie = OpenCookie(server, flow.Sent.Single(), initiation);
        DateTimeOffset later = WireGuardTestKit.Epoch.AddSeconds(121);
        await TakeSeventeenInitiationsAsync(server, later, 100);
        var (next, nextFlow) = await LateInitiationAsync(server, 101, 200);

        var outcome = await server.AnswerAsync(WithMac2(next, oldCookie), nextFlow, Context(later));

        Assert.AreEqual(WireGuardInitiationOutcome.CookieReplied, outcome);
        byte[] newCookie = OpenCookie(server, nextFlow.Sent.Single(), next);
        CollectionAssert.AreNotEqual(oldCookie, newCookie);
        var again = await server.AnswerAsync(WithMac2(next, newCookie), new ScriptedDatagramFlow([]), Context(later));
        Assert.AreEqual(WireGuardInitiationOutcome.Answered, again);
    }

    [TestMethod]
    public async Task ServeAsync_TransportDatagrams_AreHandledAndOnlyRefusedOnesAreNoted()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow(
            Transport(keys, index, 0, []),
            Transport(keys, index, 1, Ipv4Packet(20)),
            Transport(keys, index, 1, Ipv4Packet(20)));

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => server.ServeAsync(flow, Context()));

        Assert.HasCount(1, sink.Received);
        Assert.HasCount(1, log.Notes);
        Assert.AreEqual("WireGuard datagram dropped: CounterRefused.", log.Notes[0]);
    }

    [TestMethod]
    public async Task ServeAsync_CookieReply_IsNotNotedAsADrop()
    {
        var server = NewServer(out _);
        await TakeSeventeenInitiationsAsync(server);
        var (_, flow) = await LateInitiationAsync(server, 100);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => server.ServeAsync(flow, Context()));

        Assert.IsEmpty(log.Notes);
        Assert.AreEqual(3, flow.Sent.Single()[0]);
    }

    [TestMethod]
    public async Task Rekey_ConfirmingOneClient_LeavesAnotherClientsSessionsAlone()
    {
        byte[] otherKey = WireGuardTestKit.Initiator(2, WireGuardTestKit.Key(3)).StaticPublicKey;
        var server = new WireGuardProtocolServer(
            WireGuardTestKit.Key(7), [new WireGuardPeer(ClientPublicKey()), new WireGuardPeer(otherKey)], new FixedWireGuardRandom(5), sink);
        var (firstKeys, firstIndex) = await HandshakeAsync(server, WireGuardTestKit.Epoch, 1);
        var other = WireGuardTestKit.Initiator(2, server.PublicKey);
        byte[] initiation = WireGuardTestKit.Initiation(other, WireGuardTestKit.Epoch, 7, server.PublicKey);
        var otherFlow = new ScriptedDatagramFlow([]);
        await server.AnswerAsync(initiation, otherFlow, Context());
        var (secondKeys, secondIndex) = await HandshakeAsync(server, WireGuardTestKit.Epoch.AddSeconds(5), 2);

        await ReceiveAsync(server, Transport(secondKeys, secondIndex, 0, []));

        Assert.AreEqual(2, server.SessionCount);
        Assert.IsNotNull(server.FindSession(BinaryPrimitives.ReadUInt32LittleEndian(otherFlow.Sent.Single().AsSpan(4))));
        Assert.IsNotNull(firstKeys);
        Assert.IsNull(server.FindSession(firstIndex));
    }

    [TestMethod]
    public async Task ServeAsync_EmptyDatagram_IsNotedAsAWrongLengthInitiation()
    {
        var server = NewServer(out _);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => server.ServeAsync(new ScriptedDatagramFlow([]), Context()));

        Assert.AreEqual("WireGuard datagram dropped: WrongLength.", log.Notes.Single());
    }

    [TestMethod]
    public void Constructor_NullSink_Throws() =>        Assert.ThrowsExactly<ArgumentNullException>(
            () => new WireGuardProtocolServer(WireGuardTestKit.Key(7), [], new FixedWireGuardRandom(), (IWireGuardPacketSink)null!));

    private const uint ClientIndex = 0xAABBCCDD;

    private static byte[] ClientPublicKey() => WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(3)).StaticPublicKey;

    private static byte[] Ipv4Packet(int length)
    {
        byte[] packet = new byte[length];
        Array.Fill(packet, (byte)0xAB);
        packet[0] = 0x45;
        packet[1] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2), (ushort)length);

        return packet;
    }

    private static byte[] Transport(NoiseTransportKeys keys, uint receiverIndex, ulong counter, byte[] packet)
    {
        byte[] padded = [.. packet, .. new byte[(16 - packet.Length % 16) % 16]];
        byte[] sealedPacket = TestAead.SealCounter(keys.SendKey, counter, padded);
        byte[] header = new byte[16];
        header[0] = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), receiverIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), counter);

        return [.. header, .. sealedPacket];
    }

    private WireGuardProtocolServer NewServer(out byte[] clientPublicKey)
    {
        clientPublicKey = ClientPublicKey();

        return new WireGuardProtocolServer(
            WireGuardTestKit.Key(7), [new WireGuardPeer(clientPublicKey)], new FixedWireGuardRandom(5), sink);
    }

    private async Task<(WireGuardProtocolServer Server, NoiseTransportKeys Keys, uint Index)> EstablishedAsync()
    {
        var server = NewServer(out _);
        var (keys, index) = await HandshakeAsync(server, WireGuardTestKit.Epoch, 1);

        return (server, keys, index);
    }

    /// <summary>A whole handshake with a fresh initiator, giving the client's transport keys and the index the peer gave the session.</summary>
    private async Task<(NoiseTransportKeys Keys, uint Index)> HandshakeAsync(WireGuardProtocolServer server, DateTimeOffset stamp, byte ephemeralStart)
    {
        var client = WireGuardTestKit.Initiator(1, server.PublicKey, ephemeralStart: (byte)(100 + ephemeralStart));
        byte[] initiation = WireGuardTestKit.Initiation(client, stamp, ClientIndex, server.PublicKey);
        var flow = new ScriptedDatagramFlow([]);

        await server.AnswerAsync(initiation, flow, Context());

        byte[] response = flow.Sent.Single();

        return (client.ReadResponse(response.AsSpan(12, 48)).TransportKeys!, BinaryPrimitives.ReadUInt32LittleEndian(response.AsSpan(4)));
    }

    private async Task TakeSeventeenInitiationsAsync(WireGuardProtocolServer server, DateTimeOffset? at = null, int firstSecond = 0)
    {
        for (int number = 0; number < 17; number++)
        {
            var client = WireGuardTestKit.Initiator(1, server.PublicKey, ephemeralStart: (byte)(50 + number));
            byte[] initiation = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch.AddSeconds(firstSecond + number), 1, server.PublicKey);
            var outcome = await server.AnswerAsync(initiation, new ScriptedDatagramFlow([]), Context(at));
            Assert.AreEqual(WireGuardInitiationOutcome.Answered, outcome);
        }
    }

    private static async Task<(byte[] Initiation, ScriptedDatagramFlow Flow)> LateInitiationAsync(WireGuardProtocolServer server, uint senderIndex, int second = 90)
    {
        var client = WireGuardTestKit.Initiator(1, server.PublicKey, ephemeralStart: 200);
        byte[] initiation = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch.AddSeconds(second), senderIndex, server.PublicKey);

        return await Task.FromResult((initiation, new ScriptedDatagramFlow(initiation)));
    }

    private static byte[] OpenCookie(WireGuardProtocolServer server, byte[] reply, byte[] initiation)
    {
        byte[] key = Surl.Cryptography.Blake2s.Blake2s.Hash256([.. System.Text.Encoding.ASCII.GetBytes("cookie--"), .. server.PublicKey]);

        return TestAead.OpenExtended(key, reply[8..32], reply[32..64], initiation[116..132])!;
    }

    private static byte[] WithMac2(byte[] initiation, byte[] cookie)
    {
        byte[] message = [.. initiation];
        Surl.Cryptography.Blake2s.Blake2s.Mac128(cookie, message.AsSpan(0, 132)).CopyTo(message, 132);

        return message;
    }

    private async Task<WireGuardTransportOutcome> ReceiveAsync(WireGuardProtocolServer server, byte[] datagram, DateTimeOffset? now = null) =>
        await server.ReceiveTransportAsync(datagram, new ScriptedDatagramFlow([]), Context(now));

    private ExchangeContext Context(DateTimeOffset? now = null) => WireGuardTestKit.Context(log, events, now: now);
}
