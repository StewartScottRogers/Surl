using System.Buffers.Binary;
using System.Text;
using Surl.Cryptography.Blake2s;
using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

[TestClass]
public sealed class WireGuardProtocolServerTests
{
    private const uint ClientSenderIndex = 0xAABBCCDD;

    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();

    [TestMethod]
    public async Task Answer_ValidInitiationFromAllowedPeer_SendsA92ByteResponseWithValidMac1AndRecordsTheSession()
    {
        var (server, client) = ServerAndClient(out byte[] clientPublicKey);
        byte[] initiation = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, ClientSenderIndex, server.PublicKey);
        var flow = new ScriptedDatagramFlow(initiation);

        var outcome = await server.AnswerAsync(initiation, flow, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.Answered, outcome);
        byte[] response = flow.Sent.Single();
        Assert.HasCount(92, response);
        Assert.AreEqual(2, response[0]); // type 2: handshake response
        CollectionAssert.AreEqual(new byte[3], response[1..4]); // reserved
        uint senderIndex = BinaryPrimitives.ReadUInt32LittleEndian(response.AsSpan(4));
        Assert.AreEqual(ClientSenderIndex, BinaryPrimitives.ReadUInt32LittleEndian(response.AsSpan(8))); // receiver index
        byte[] mac1Key = Blake2s.Hash256([.. Encoding.ASCII.GetBytes("mac1----"), .. clientPublicKey]);
        CollectionAssert.AreEqual(Blake2s.Mac128(mac1Key, response.AsSpan(0, 60)), response[60..76]); // mac1 under the client's key
        CollectionAssert.AreEqual(new byte[16], response[76..92]); // mac2 is zero without a cookie
        var session = server.FindSession(senderIndex);
        Assert.IsNotNull(session);
        Assert.AreEqual(ClientSenderIndex, session.RemoteIndex);
        CollectionAssert.AreEqual(clientPublicKey, session.PeerPublicKey);
        Assert.AreEqual(1, server.SessionCount);
        var keys = client.ReadResponse(response.AsSpan(12, 48)).TransportKeys;
        Assert.IsNotNull(keys);
        CollectionAssert.AreEqual(keys.SendKey, session.TransportKeys.ReceiveKey);
        CollectionAssert.AreEqual(keys.ReceiveKey, session.TransportKeys.SendKey);
        var judged = (LoginJudgedEvent)events.Events.Single();
        Assert.IsTrue(judged.IsAccepted);
        Assert.IsFalse(judged.IsRefusedByFault);
        Assert.AreEqual(Convert.ToBase64String(clientPublicKey), judged.Account);
        Assert.AreEqual("wireguard", judged.Scheme);
        Assert.AreEqual("noise-ikpsk2", judged.Mechanism);
    }

    [TestMethod]
    public async Task Answer_PeerWithPresharedKey_AnswersAnInitiatorThatSharesIt()
    {
        byte[] psk = WireGuardTestKit.Key(9);
        var client = WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9), psk);
        var server = new WireGuardProtocolServer(WireGuardTestKit.Key(7), [new WireGuardPeer(client.StaticPublicKey, psk)], new FixedWireGuardRandom(5));
        var sharing = WireGuardTestKit.Initiator(1, server.PublicKey, psk);
        byte[] initiation = WireGuardTestKit.Initiation(sharing, WireGuardTestKit.Epoch, 1, server.PublicKey);
        var flow = new ScriptedDatagramFlow(initiation);

        await server.AnswerAsync(initiation, flow, Context());

        Assert.AreEqual(Surl.Cryptography.Noise.NoiseHandshakeStatus.Succeeded, sharing.ReadResponse(flow.Sent.Single().AsSpan(12, 48)).Status);
    }

    [TestMethod]
    public async Task Answer_UnknownStaticKey_IsSilentAndPublishesARefusedLogin()
    {
        var (server, _) = ServerAndClient(out _);
        var stranger = WireGuardTestKit.Initiator(2, server.PublicKey);
        byte[] initiation = WireGuardTestKit.Initiation(stranger, WireGuardTestKit.Epoch, 1, server.PublicKey);
        var flow = new ScriptedDatagramFlow(initiation);

        var outcome = await server.AnswerAsync(initiation, flow, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.UnknownPeer, outcome);
        Assert.IsEmpty(flow.Sent);
        Assert.AreEqual(0, server.SessionCount);
        var judged = (LoginJudgedEvent)events.Events.Single();
        Assert.IsFalse(judged.IsAccepted);
        Assert.IsFalse(judged.IsRefusedByFault);
        Assert.AreEqual(Convert.ToBase64String(stranger.StaticPublicKey), judged.Account);
    }

    [TestMethod]
    public async Task Answer_BadMac1_IsSilentAndPublishesNothing()
    {
        var (server, client) = ServerAndClient(out _);
        byte[] initiation = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 1, server.PublicKey);
        initiation[130] ^= 1; // last byte of mac1
        var flow = new ScriptedDatagramFlow(initiation);

        var outcome = await server.AnswerAsync(initiation, flow, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.BadMac1, outcome);
        Assert.IsEmpty(flow.Sent);
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task Answer_Mac1KeyedByAnotherPublicKey_IsABadMac1()
    {
        var (server, client) = ServerAndClient(out _);
        byte[] initiation = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 1, WireGuardTestKit.Key(3));

        var outcome = await server.AnswerAsync(initiation, new ScriptedDatagramFlow(initiation), Context());

        Assert.AreEqual(WireGuardInitiationOutcome.BadMac1, outcome);
    }

    [TestMethod]
    public async Task Answer_TimestampNotNewerThanTheLastOne_IsSilentAndRefused()
    {
        var (server, client) = ServerAndClient(out _);
        var taken = new ScriptedDatagramFlow([]);
        await server.AnswerAsync(WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 1, server.PublicKey), taken, Context());
        var replayFlow = new ScriptedDatagramFlow([]);

        var same = await server.AnswerAsync(WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 2, server.PublicKey), replayFlow, Context());
        var older = await server.AnswerAsync(
            WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch.AddSeconds(-1), 3, server.PublicKey), replayFlow, Context());
        var newer = await server.AnswerAsync(
            WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch.AddSeconds(1), 4, server.PublicKey), replayFlow, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.ReplayedTimestamp, same);
        Assert.AreEqual(WireGuardInitiationOutcome.ReplayedTimestamp, older);
        Assert.AreEqual(WireGuardInitiationOutcome.Answered, newer);
        Assert.HasCount(1, replayFlow.Sent);
        Assert.HasCount(2, server.SessionCount == 2 ? events.Events.Where(e => e is LoginJudgedEvent { IsAccepted: true }).ToList() : []);
        Assert.AreEqual(2, events.Events.OfType<LoginJudgedEvent>().Count(judged => !judged.IsAccepted) + 0);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(147)]
    [DataRow(149)]
    [DataRow(92)]
    public async Task Answer_WrongLength_IsDroppedWithoutAnAnswer(int length)
    {
        var (server, _) = ServerAndClient(out _);
        var flow = new ScriptedDatagramFlow([]);

        var outcome = await server.AnswerAsync(new byte[length], flow, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.WrongLength, outcome);
        Assert.IsEmpty(flow.Sent);
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(2, 0)]
    [DataRow(3, 0)]
    [DataRow(4, 0)]
    [DataRow(1, 1)]
    [DataRow(1, 2)]
    [DataRow(1, 3)]
    public async Task Answer_WrongTypeOrReservedByte_IsDroppedWithoutAnAnswer(int type, int reservedIndex)
    {
        var (server, client) = ServerAndClient(out _);
        byte[] initiation = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 1, server.PublicKey);
        initiation[0] = (byte)type;
        initiation[reservedIndex == 0 ? 1 : reservedIndex] |= reservedIndex == 0 ? (byte)0 : (byte)1;
        var flow = new ScriptedDatagramFlow([]);

        var outcome = await server.AnswerAsync(initiation, flow, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.NotAnInitiation, outcome);
        Assert.IsEmpty(flow.Sent);
    }

    [TestMethod]
    public async Task Answer_InitiationForAnotherResponderKeyWithAValidMac1_IsNotAuthentic()
    {
        var (server, _) = ServerAndClient(out _);
        var other = WireGuardTestKit.Initiator(1, WireGuardTestKit.Initiator(8, WireGuardTestKit.Key(4)).StaticPublicKey);
        byte[] initiation = WireGuardTestKit.Initiation(other, WireGuardTestKit.Epoch, 1, server.PublicKey);
        var flow = new ScriptedDatagramFlow([]);

        var outcome = await server.AnswerAsync(initiation, flow, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.NotAuthentic, outcome);
        Assert.IsEmpty(flow.Sent);
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task Answer_RefuseLoginFault_IsSilentPublishesTheRefusalAndLeavesTheTimestampFree()
    {
        var (server, client) = ServerAndClient(out byte[] clientPublicKey);
        byte[] initiation = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 1, server.PublicKey);
        var plan = new SingleRuleFaultPlan(new FaultRule("f1", FaultKind.RefuseLogin));
        var flow = new ScriptedDatagramFlow([]);

        var refused = await server.AnswerAsync(initiation, flow, Context(plan));
        var retry = await server.AnswerAsync(initiation, flow, Context());

        Assert.AreEqual(WireGuardInitiationOutcome.RefusedByFault, refused);
        Assert.AreEqual(WireGuardInitiationOutcome.Answered, retry);
        var point = plan.Asked.Single();
        Assert.AreEqual(FaultStage.Login, point.Stage);
        Assert.AreEqual("wireguard", point.Scheme);
        Assert.AreEqual(Convert.ToBase64String(clientPublicKey), point.Account);
        var applied = (FaultAppliedEvent)events.Events[0];
        Assert.AreEqual("f1", applied.RuleId);
        var judged = (LoginJudgedEvent)events.Events[1];
        Assert.IsFalse(judged.IsAccepted);
        Assert.IsTrue(judged.IsRefusedByFault);
    }

    [TestMethod]
    public async Task Answer_FaultOfAnotherKind_DoesNotRefuse()
    {
        var (server, client) = ServerAndClient(out _);
        byte[] initiation = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 1, server.PublicKey);
        var plan = new SingleRuleFaultPlan(new FaultRule("f1", FaultKind.Delay));

        var outcome = await server.AnswerAsync(initiation, new ScriptedDatagramFlow([]), Context(plan));

        Assert.AreEqual(WireGuardInitiationOutcome.Answered, outcome);
    }

    [TestMethod]
    public async Task Answer_TakenIndexDrawn_GivesTheNextFreeIndex()
    {
        var client = WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9));
        var server = new WireGuardProtocolServer(WireGuardTestKit.Key(7), [new WireGuardPeer(client.StaticPublicKey)], new FixedWireGuardRandom(42, 42));
        var sharing = WireGuardTestKit.Initiator(1, server.PublicKey);
        var flow = new ScriptedDatagramFlow([]);

        await server.AnswerAsync(WireGuardTestKit.Initiation(sharing, WireGuardTestKit.Epoch, 1, server.PublicKey), flow, Context());
        await server.AnswerAsync(WireGuardTestKit.Initiation(sharing, WireGuardTestKit.Epoch.AddSeconds(1), 2, server.PublicKey), flow, Context());

        Assert.AreEqual(42u, BinaryPrimitives.ReadUInt32LittleEndian(flow.Sent[0].AsSpan(4)));
        Assert.AreEqual(43u, BinaryPrimitives.ReadUInt32LittleEndian(flow.Sent[1].AsSpan(4)));
        Assert.AreEqual(2, server.SessionCount);
    }

    [TestMethod]
    public async Task Answer_MoreHandshakesThanTheCapacity_ForgetsTheOldestSession()
    {
        var client = WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9));
        var server = new WireGuardProtocolServer(
            WireGuardTestKit.Key(7), [new WireGuardPeer(client.StaticPublicKey)], new FixedWireGuardRandom(10, 11, 12), 2);
        var sharing = WireGuardTestKit.Initiator(1, server.PublicKey);
        var flow = new ScriptedDatagramFlow([]);

        for (int second = 0; second < 3; second++)
        {
            await server.AnswerAsync(
                WireGuardTestKit.Initiation(sharing, WireGuardTestKit.Epoch.AddSeconds(second), 1, server.PublicKey), flow, Context());
        }

        Assert.AreEqual(2, server.SessionCount);
        Assert.IsNull(server.FindSession(10));
        Assert.IsNotNull(server.FindSession(11));
        Assert.IsNotNull(server.FindSession(12));
    }

    [TestMethod]
    public async Task ServeAsync_FirstDatagramThenAnother_AnswersBothAndEndsWhenTheExchangeIsCancelled()
    {
        var (server, client) = ServerAndClient(out _);
        byte[] first = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 1, server.PublicKey);
        byte[] second = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch.AddSeconds(1), 2, server.PublicKey);
        var flow = new ScriptedDatagramFlow(first, [1, 2, 3], second);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => server.ServeAsync(flow, Context()));

        Assert.HasCount(2, flow.Sent);
        Assert.AreEqual(2, server.SessionCount);
        Assert.HasCount(1, log.Notes);
        Assert.AreEqual("WireGuard datagram dropped: WrongLength.", log.Notes[0]);
    }

    [TestMethod]
    public async Task ServeAsync_NullArguments_Throw()
    {
        var (server, _) = ServerAndClient(out _);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(null!, Context()));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(new ScriptedDatagramFlow([]), null!));
    }

    [TestMethod]
    public void Constructor_BadArguments_Throw()
    {
        byte[] key = WireGuardTestKit.Key(7);
        var peer = new WireGuardPeer(WireGuardTestKit.Key(1));
        var random = new FixedWireGuardRandom();
        var tooMany = Enumerable.Range(0, WireGuardProtocolServer.MaxPeers + 1).Select(n => new WireGuardPeer(BitConverter.GetBytes(n).Concat(new byte[28]).ToArray()));

        Assert.ThrowsExactly<ArgumentException>(() => new WireGuardProtocolServer(new byte[31], [peer], random));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WireGuardProtocolServer(key, null!, random));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WireGuardProtocolServer(key, [peer], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WireGuardProtocolServer(key, [null!], random));
        Assert.ThrowsExactly<ArgumentException>(() => new WireGuardProtocolServer(key, [peer, peer], random));
        Assert.ThrowsExactly<ArgumentException>(() => new WireGuardProtocolServer(key, tooMany, random));
    }

    [TestMethod]
    public void Constructor_FullPeerList_IsAccepted()
    {
        var exactlyMax = Enumerable.Range(0, WireGuardProtocolServer.MaxPeers).Select(n => new WireGuardPeer(BitConverter.GetBytes(n).Concat(new byte[28]).ToArray()));

        var server = new WireGuardProtocolServer(WireGuardTestKit.Key(7), exactlyMax, new CryptographicWireGuardRandom());

        CollectionAssert.AreEqual(new[] { "wireguard" }, server.Schemes.ToArray());
        Assert.HasCount(32, server.PublicKey);
    }

    private (WireGuardProtocolServer Server, NoiseIkPsk2Initiator Client) ServerAndClient(out byte[] clientPublicKey)
    {
        clientPublicKey = WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(3)).StaticPublicKey;
        var server = new WireGuardProtocolServer(WireGuardTestKit.Key(7), [new WireGuardPeer(clientPublicKey)], new FixedWireGuardRandom(5, 6, 7, 8));

        return (server, WireGuardTestKit.Initiator(1, server.PublicKey));
    }

    private ExchangeContext Context(IFaultPlan? faults = null) => WireGuardTestKit.Context(log, events, faults);
}
