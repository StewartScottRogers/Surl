using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The relay of RFC 9298 sections 4 and 5, with no QUIC: when a tunnel ends, which datagrams it relays and what it counts.</summary>
[TestClass]
public sealed class MasqueUdpTunnelTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static ManualTimeProvider NewClock() => new(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));

    [TestMethod]
    public async Task RunAsync_RequestStreamEnds_EndsTheTunnel()
    {
        var stream = new UnitTestMasqueTunnelStream();
        var tunnel = new MasqueUdpTunnel(stream, new InMemoryUdpOriginFlow("h", 1), NewClock(), new RecordingExchangeLog());

        stream.EndCapsules();

        await tunnel.RunAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [TestMethod]
    public async Task RunAsync_SessionEnds_EndsTheTunnel()
    {
        var stream = new UnitTestMasqueTunnelStream();
        var tunnel = new MasqueUdpTunnel(stream, new InMemoryUdpOriginFlow("h", 1), NewClock(), new RecordingExchangeLog());

        stream.EndDatagrams();

        await tunnel.RunAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [TestMethod]
    public async Task RunAsync_FlowEnds_EndsTheTunnel()
    {
        var stream = new UnitTestMasqueTunnelStream();
        var flow = new InMemoryUdpOriginFlow("h", 1);
        var tunnel = new MasqueUdpTunnel(stream, flow, NewClock(), new RecordingExchangeLog());

        await flow.DisposeAsync();

        await tunnel.RunAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [TestMethod]
    public async Task RunAsync_ConnectionCancelled_EndsTheTunnel()
    {
        var stream = new UnitTestMasqueTunnelStream();
        var tunnel = new MasqueUdpTunnel(stream, new InMemoryUdpOriginFlow("h", 1), NewClock(), new RecordingExchangeLog());
        using var connection = new CancellationTokenSource();

        var running = tunnel.RunAsync(connection.Token);
        await connection.CancelAsync();

        await running.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [TestMethod]
    public async Task RunAsync_RelaysBothWaysAndCountsOnlyWhatItRelays()
    {
        var stream = new UnitTestMasqueTunnelStream();
        var flow = new InMemoryUdpOriginFlow("h", 1);
        var tunnel = new MasqueUdpTunnel(stream, flow, NewClock(), new RecordingExchangeLog());
        stream.QueueDatagram([0x00, 1, 2, 3]);
        stream.QueueDatagram([0x01, 9]);
        stream.QueueDatagram([]);
        stream.QueueCapsule(0x00, [0x00, 4]);
        stream.QueueCapsule(0x00, [0x00]);
        stream.QueueCapsule(0x21, [0x00, 5]);
        flow.DeliverFromOrigin(new byte[] { 7, 8 });
        flow.DeliverFromOrigin(new byte[] { });

        var running = tunnel.RunAsync(Token);
        while (flow.SentDatagrams.Count < 3 || stream.Sent.Count < 2)
        {
            await Task.Delay(1, Token);
        }

        stream.EndCapsules();
        await running.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.HasCount(3, flow.SentDatagrams);
        CollectionAssert.AreEquivalent(new[] { "010203", "04", string.Empty }, flow.SentDatagrams.Select(Convert.ToHexString).ToArray());
        CollectionAssert.AreEquivalent(new[] { "000708", "00" }, stream.Sent.Select(Convert.ToHexString).ToArray());
        Assert.AreEqual(3, tunnel.DatagramsFromClient);
        Assert.AreEqual(4, tunnel.BytesFromClient);
        Assert.AreEqual(2, tunnel.DatagramsToClient);
        Assert.AreEqual(2, tunnel.BytesToClient);
    }

    [TestMethod]
    public async Task RunAsync_ReplyThatCannotBeSent_IsNotCounted()
    {
        var stream = new UnitTestMasqueTunnelStream { Accepts = false };
        var flow = new InMemoryUdpOriginFlow("h", 1);
        var tunnel = new MasqueUdpTunnel(stream, flow, NewClock(), new RecordingExchangeLog());
        var running = tunnel.RunAsync(Token);

        flow.DeliverFromOrigin(new byte[] { 7 });
        while (stream.Attempts == 0)
        {
            await Task.Delay(1, Token);
        }

        Assert.AreEqual(0, tunnel.DatagramsToClient);
        Assert.AreEqual(0, tunnel.BytesToClient);
        stream.Accepts = true;
        flow.DeliverFromOrigin(new byte[] { 8, 9 });
        while (stream.Sent.Count == 0)
        {
            await Task.Delay(1, Token);
        }

        stream.EndCapsules();
        await running.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.AreEqual(1, tunnel.DatagramsToClient);
        Assert.AreEqual(2, tunnel.BytesToClient);
    }

    [TestMethod]
    public async Task RunAsync_UdpPayloadLongerThanTheLimit_IsDropped()
    {
        var stream = new UnitTestMasqueTunnelStream();
        var flow = new InMemoryUdpOriginFlow("h", 1);
        var tunnel = new MasqueUdpTunnel(stream, flow, NewClock(), new RecordingExchangeLog());
        stream.QueueDatagram(new byte[MasqueUdpTunnel.MaximumUdpPayloadLength + 2]);
        stream.QueueDatagram([0x00, 1]);

        var running = tunnel.RunAsync(Token);
        while (flow.SentDatagrams.Count == 0)
        {
            await Task.Delay(1, Token);
        }

        stream.EndCapsules();
        await running.WaitAsync(TimeSpan.FromSeconds(30), Token);

        CollectionAssert.AreEqual(new byte[] { 1 }, flow.SentDatagrams.Single());
    }

    [TestMethod]
    public async Task RunAsync_UdpPayloadOfExactlyTheLimit_IsRelayed()
    {
        var stream = new UnitTestMasqueTunnelStream();
        var flow = new InMemoryUdpOriginFlow("h", 1);
        var tunnel = new MasqueUdpTunnel(stream, flow, NewClock(), new RecordingExchangeLog());
        stream.QueueDatagram([0x00, .. new byte[MasqueUdpTunnel.MaximumUdpPayloadLength]]);

        var running = tunnel.RunAsync(Token);
        while (flow.SentDatagrams.Count == 0)
        {
            await Task.Delay(1, Token);
        }

        stream.EndCapsules();
        await running.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.AreEqual(MasqueUdpTunnel.MaximumUdpPayloadLength, flow.SentDatagrams.Single().Length);
    }

    [TestMethod]
    public void IdleTimeout_Is120Seconds()
    {
        Assert.AreEqual(TimeSpan.FromSeconds(120), MasqueUdpTunnel.IdleTimeout);
    }
}
