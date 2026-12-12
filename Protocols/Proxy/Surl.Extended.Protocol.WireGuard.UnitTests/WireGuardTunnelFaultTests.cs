using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

[TestClass]
public sealed class WireGuardTunnelFaultTests
{
    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();
    private readonly ManualTimeProvider clock = new();
    private readonly SwitchableFaultPlan plan = new();

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_DropRule_DiscardsTheDatagramAndPublishesTheFault()
    {
        var (tunnel, client) = await EstablishedAsync();
        await using var _t = tunnel;
        plan.Rule = new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command };

        var outcome = await client.SendTcpAsync(new TcpSegment(40000, 81, 1000, 0, TcpFlags.Syn, 65535, null, default));

        Assert.AreEqual(WireGuardTransportOutcome.DroppedByFault, outcome);
        Assert.IsEmpty(client.TakePackets());
        Assert.AreEqual("f1", events.Events.OfType<FaultAppliedEvent>().Single().RuleId);
        FaultPoint asked = plan.Asked.Last();
        Assert.AreEqual(FaultStage.Command, asked.Stage);
        Assert.AreEqual(WireGuardProtocolServer.ReceiveCommand, asked.Command);
        Assert.AreEqual("wireguard", asked.Scheme);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_DelayRule_HoldsTheDatagramOnTheInjectedClockThenDeliversIt()
    {
        var (tunnel, client) = await EstablishedAsync();
        await using var _t = tunnel;
        plan.Rule = new FaultRule("f2", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 1500 };

        var pending = client.SendTcpAsync(new TcpSegment(40000, 81, 1000, 0, TcpFlags.Syn, 65535, null, default));
        Assert.IsFalse(pending.IsCompleted);
        Assert.IsEmpty(client.TakePackets());
        clock.Advance(TimeSpan.FromMilliseconds(1500));

        Assert.AreEqual(WireGuardTransportOutcome.Delivered, await pending);
        Assert.IsEmpty(client.TakePackets()); // the rule holds the answer, a send, for as long again
        clock.Advance(TimeSpan.FromMilliseconds(1500));
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, client.TakeSegments().Single().Flags);
        Assert.HasCount(2, events.Events.OfType<FaultAppliedEvent>().Where(applied => applied.Kind == FaultKind.Delay).ToList());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Send_DropRule_DiscardsThePacketAfterItTookACounter()
    {
        var (tunnel, client) = await EstablishedAsync();
        await using var _t = tunnel;
        plan.Rule = new FaultRule("f3", FaultKind.Drop) { Stage = FaultStage.Command };

        var outcome = await tunnel.Server.SendPacketAsync(client.PublicKey, TunnelClient.SamplePacket(), CancellationToken.None);

        Assert.AreEqual(WireGuardSendOutcome.DroppedByFault, outcome);
        Assert.IsEmpty(client.TakePackets());
        Assert.AreEqual(WireGuardProtocolServer.SendCommand, plan.Asked.Last().Command);
        Assert.AreEqual(1UL, tunnel.Server.FindSession(client.PeerIndex)!.NextSendCounter);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Send_DelayRule_SendsThePacketOnlyOnceTheDelayHasPassed()
    {
        var (tunnel, client) = await EstablishedAsync();
        await using var _t = tunnel;
        plan.Rule = new FaultRule("f4", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 400 };

        var pending = tunnel.Server.SendPacketAsync(client.PublicKey, TunnelClient.SamplePacket(), CancellationToken.None).AsTask();
        Assert.IsEmpty(client.TakePackets());
        clock.Advance(TimeSpan.FromMilliseconds(400));

        Assert.AreEqual(WireGuardSendOutcome.Sent, await pending);
        Assert.HasCount(1, client.TakePackets());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_RuleOfAnotherKind_DoesNotDropTheDatagram()
    {
        var (tunnel, client) = await EstablishedAsync();
        await using var _t = tunnel;
        plan.Rule = new FaultRule("f5", FaultKind.Error);

        var outcome = await client.SendTcpAsync(new TcpSegment(40000, 81, 1000, 0, TcpFlags.Syn, 65535, null, default));

        Assert.AreEqual(WireGuardTransportOutcome.Delivered, outcome);
        Assert.IsEmpty(events.Events.OfType<FaultAppliedEvent>());
    }

    private async Task<(WireGuardTunnel Tunnel, TunnelClient Client)> EstablishedAsync()
    {
        var address = IPAddress.Parse("10.77.0.2");
        var tunnel = new WireGuardTunnel(
            WireGuardTestKit.Key(7),
            [new WireGuardPeer(WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9)).StaticPublicKey, null, address)],
            new FixedWireGuardRandom(5),
            IPAddress.Parse("10.77.0.1"),
            clock,
            new CountingIdentifierRandom());
        var client = new TunnelClient(tunnel, 1, address, clock, log, events, plan);
        await client.HandshakeAsync();
        await client.SendIpAsync([]);

        return (tunnel, client);
    }

    /// <summary>A fault plan whose rule a test sets and clears, and which keeps every point it was asked at.</summary>
    private sealed class SwitchableFaultPlan : IFaultPlan
    {
        public FaultRule? Rule { get; set; }

        public List<FaultPoint> Asked { get; } = [];

        public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken)
        {
            Asked.Add(point);

            return ValueTask.FromResult(Rule);
        }
    }
}
