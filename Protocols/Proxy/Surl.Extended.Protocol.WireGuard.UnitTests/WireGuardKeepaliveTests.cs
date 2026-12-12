using System.Buffers.Binary;
using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The passive keepalive of whitepaper section 6.5 (<c>KEEPALIVE_TIMEOUT</c>, 10 s): a peer that received a data message and has sent
/// nothing for 10 s sends an empty transport message. Expected bytes are the section's: type 4, receiver index, counter, and a 16-byte tag.
/// </summary>
[TestClass]
public sealed class WireGuardKeepaliveTests
{
    private static readonly TimeSpan KeepaliveWait = TimeSpan.FromSeconds(10);
    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();
    private readonly ManualTimeProvider clock = new();

    [TestMethod]
    public async Task Data_ThenTenSecondsWithNothingSent_SendsOneEmptyTransportMessageOnTheFlow()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        await ReceiveAsync(server, flow, Transport(keys, index, 0, Ipv4Packet(20)));

        clock.Advance(KeepaliveWait - TimeSpan.FromMilliseconds(1));
        Assert.IsEmpty(flow.Sent);
        clock.Advance(TimeSpan.FromMilliseconds(1));

        byte[] message = flow.Sent.Single();
        Assert.HasCount(32, message);
        Assert.AreEqual(4, message[0]);
        Assert.AreEqual(ClientIndex, BinaryPrimitives.ReadUInt32LittleEndian(message.AsSpan(4)));
        Assert.AreEqual(0UL, BinaryPrimitives.ReadUInt64LittleEndian(message.AsSpan(8)));
        CollectionAssert.AreEqual(Array.Empty<byte>(), TestAead.OpenCounter(keys.ReceiveKey, 0, message[16..]));
        Assert.AreEqual(0, clock.TimerCount);
    }

    [TestMethod]
    public async Task Keepalive_IsNotResentUntilDataArrivesAgain()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        await ReceiveAsync(server, flow, Transport(keys, index, 0, Ipv4Packet(20)));
        clock.Advance(KeepaliveWait);

        clock.Advance(TimeSpan.FromSeconds(100));
        Assert.HasCount(1, flow.Sent);

        await ReceiveAsync(server, flow, Transport(keys, index, 1, Ipv4Packet(20)));
        clock.Advance(KeepaliveWait);

        Assert.HasCount(2, flow.Sent);
        Assert.AreEqual(1UL, BinaryPrimitives.ReadUInt64LittleEndian(flow.Sent[1].AsSpan(8)));
    }

    [TestMethod]
    public async Task Data_ArrivingWhileTheTimerRuns_DoesNotPostponeIt()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        await ReceiveAsync(server, flow, Transport(keys, index, 0, Ipv4Packet(20)));
        clock.Advance(TimeSpan.FromSeconds(6));
        await ReceiveAsync(server, flow, Transport(keys, index, 1, Ipv4Packet(20)));

        Assert.AreEqual(1, clock.TimerCount);
        clock.Advance(TimeSpan.FromSeconds(4));

        Assert.HasCount(1, flow.Sent);
    }

    [TestMethod]
    public async Task APacketSentWithinTheTenSeconds_SchedulesNoKeepalive()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        await ReceiveAsync(server, flow, Transport(keys, index, 0, Ipv4Packet(20)));
        clock.Advance(TimeSpan.FromSeconds(9));

        await server.SendPacketAsync(ClientPublicKey(), Ipv4Packet(20), CancellationToken.None);

        Assert.AreEqual(0, clock.TimerCount);
        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.HasCount(1, flow.Sent);
    }

    [TestMethod]
    public async Task APacketDroppedByAFaultOnSend_LeavesTheKeepaliveScheduled()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        var faults = new SingleRuleFaultPlan(new FaultRule("drop-send", FaultKind.Drop));
        await ReceiveAsync(server, flow, Transport(keys, index, 0, Ipv4Packet(20)));
        server.FindSession(index)!.ReplyPath = new WireGuardReplyPath(flow, WireGuardTestKit.Context(log, events, faults, timeProvider: clock));

        var outcome = await server.SendPacketAsync(ClientPublicKey(), Ipv4Packet(20), CancellationToken.None);

        Assert.AreEqual(WireGuardSendOutcome.DroppedByFault, outcome);
        Assert.AreEqual(1, clock.TimerCount);
    }

    [TestMethod]
    public async Task AKeepaliveReceivedAndNotData_SchedulesNone()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);

        var outcome = await ReceiveAsync(server, flow, Transport(keys, index, 0, []));

        Assert.AreEqual(WireGuardTransportOutcome.KeepaliveReceived, outcome);
        Assert.AreEqual(0, clock.TimerCount);
        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.IsEmpty(flow.Sent);
    }

    [TestMethod]
    public async Task EndSessions_StopsTheTimer()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        await ReceiveAsync(server, flow, Transport(keys, index, 0, Ipv4Packet(20)));

        server.EndSessions();

        Assert.AreEqual(0, clock.TimerCount);
        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.IsEmpty(flow.Sent);
    }

    [TestMethod]
    public async Task ASessionForgottenAtRejectAfterTime_StopsTheTimer()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        await ReceiveAsync(server, flow, Transport(keys, index, 0, Ipv4Packet(20)));
        server.FindSession(index)!.ReplyPath = new WireGuardReplyPath(flow, WireGuardTestKit.Context(log, events, now: WireGuardTestKit.Epoch.AddSeconds(180)));

        await server.SendPacketAsync(ClientPublicKey(), Ipv4Packet(20), CancellationToken.None);
        server.EndSessions();

        Assert.AreEqual(0, clock.TimerCount);
        Assert.IsEmpty(flow.Sent);
    }

    [TestMethod]
    public async Task ASessionTheTableForgets_NeverArmsATimerAgain()
    {
        var (server, _, index) = await EstablishedAsync();
        WireGuardSession session = server.FindSession(index)!;
        server.EndSessions();

        session.ArmKeepalive(clock, KeepaliveWait, () => Assert.Fail("An ended session must not arm a timer."));

        Assert.AreEqual(0, clock.TimerCount);
    }

    [TestMethod]
    public async Task ATimerThatFiresWithNothingArmed_SendsNothing()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ScriptedDatagramFlow([]);
        await ReceiveAsync(server, flow, Transport(keys, index, 0, []));

        await server.SendKeepaliveAsync(server.FindSession(index)!);

        Assert.IsEmpty(flow.Sent);
    }

    [TestMethod]
    public async Task AKeepaliveThatCannotBeSent_IsLostWithoutAnError()
    {
        var (server, keys, index) = await EstablishedAsync();
        var flow = new ThrowingSendFlow();
        await ReceiveAsync(server, flow, Transport(keys, index, 0, Ipv4Packet(20)));

        clock.Advance(KeepaliveWait);

        Assert.AreEqual(0, clock.TimerCount);
    }

    [TestMethod]
    public void KeepaliveTimeout_IsTenSeconds() => Assert.AreEqual(TimeSpan.FromSeconds(10), WireGuardLimits.KeepaliveTimeout);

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

    private async Task<(WireGuardProtocolServer Server, NoiseTransportKeys Keys, uint Index)> EstablishedAsync()
    {
        var server = new WireGuardProtocolServer(
            WireGuardTestKit.Key(7), [new WireGuardPeer(ClientPublicKey())], new FixedWireGuardRandom(5), new RecordingWireGuardPacketSink());
        var client = WireGuardTestKit.Initiator(1, server.PublicKey, ephemeralStart: 101);
        byte[] initiation = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, ClientIndex, server.PublicKey);
        var flow = new ScriptedDatagramFlow([]);
        await server.AnswerAsync(initiation, flow, WireGuardTestKit.Context(log, events, timeProvider: clock));
        byte[] response = flow.Sent.Single();

        return (server, client.ReadResponse(response.AsSpan(12, 48)).TransportKeys!, BinaryPrimitives.ReadUInt32LittleEndian(response.AsSpan(4)));
    }

    private async Task<WireGuardTransportOutcome> ReceiveAsync(WireGuardProtocolServer server, IDatagramFlow flow, byte[] datagram) =>
        await server.ReceiveTransportAsync(datagram, flow, WireGuardTestKit.Context(log, events, timeProvider: clock));
}
