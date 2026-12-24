using System.Threading.Channels;
using Surl.Composition;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2714 (ADR-0219 decision 7): the WireGuard peer starts from a wireguard:// listen URL, its keys held in memory, and a test initiator
// handshakes through the fake listener's datagram flow and fetches a file over HTTP inside the tunnel.
public sealed partial class SurlServerTests
{
    private static readonly byte[] WireGuardClientPrivateKey = [.. Enumerable.Repeat((byte)1, 32)];
    private static readonly byte[] WireGuardPeerPrivateKey = [.. Enumerable.Repeat((byte)7, 32)];

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task StartAsync_WireGuardPeerWithAKeyHeldInMemory_LetsAnInitiatorFetchAFileOverHttpInsideTheTunnel()
    {
        var datagramFlows = Channel.CreateUnbounded<IDatagramFlow>();
        var seams = new ApiTestSeams(new FakeListenerFactory { DatagramFlows = datagramFlows });
        var log = new StringWriter();
        var options = WireGuardOptions("http://10.77.0.1:80/");
        options.AllowAnonymous = true;
        options.Log = log;
        options.WireGuardPrivateKey = Convert.ToBase64String(WireGuardPeerPrivateKey);
        options.WireGuardPeers[0] = new SurlWireGuardPeer(options.WireGuardPeers[0].PublicKey) { ClientAddress = "10.77.0.2" };
        options.Files["a.txt"] = "hello through the tunnel"u8.ToArray();
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var client = new WireGuardTestClient(WireGuardClientPrivateKey, Convert.FromBase64String(server.WireGuardPublicKey!));

        await datagramFlows.Writer.WriteAsync(client.Flow, TestContext.CancellationToken);
        await client.FinishHandshakeAsync(TestContext.CancellationToken);
        var reply = await client.RequestAsync(80, "GET /a.txt HTTP/1.1\r\nHost: 10.77.0.1\r\nConnection: close\r\n\r\n", "hello through the tunnel", TestContext.CancellationToken);

        StringAssert.StartsWith(reply, "HTTP/1.1 200");
        Assert.DoesNotContain(Convert.ToBase64String(WireGuardPeerPrivateKey), log.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("wireguard public key:", log.ToString(), StringComparison.Ordinal);
    }

    // BL-2915: stopping the server ends every confirmed session, and the recording still holds the ended events.
    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task StopAsync_WireGuardSessionConfirmed_RecordsTheSessionEndedWithItsPacketCounts()
    {
        var datagramFlows = Channel.CreateUnbounded<IDatagramFlow>();
        var seams = new ApiTestSeams(new FakeListenerFactory { DatagramFlows = datagramFlows });
        var options = WireGuardOptions("http://10.77.0.1:80/");
        options.AllowAnonymous = true;
        options.RecordExchanges = true;
        options.WireGuardPrivateKey = Convert.ToBase64String(WireGuardPeerPrivateKey);
        options.WireGuardPeers[0] = new SurlWireGuardPeer(options.WireGuardPeers[0].PublicKey) { ClientAddress = "10.77.0.2" };
        options.Files["a.txt"] = "hello through the tunnel"u8.ToArray();
        var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var client = new WireGuardTestClient(WireGuardClientPrivateKey, Convert.FromBase64String(server.WireGuardPublicKey!));
        await datagramFlows.Writer.WriteAsync(client.Flow, TestContext.CancellationToken);
        await client.FinishHandshakeAsync(TestContext.CancellationToken);
        await client.RequestAsync(80, "GET /a.txt HTTP/1.1\r\nHost: 10.77.0.1\r\nConnection: close\r\n\r\n", "hello through the tunnel", TestContext.CancellationToken);

        await server.StopAsync(TestContext.CancellationToken);

        var states = server.FindEvents(new SurlEventQuery { Kind = SurlEventKind.TunnelSession }).Cast<TunnelSessionEvent>().ToList();
        CollectionAssert.AreEqual(new[] { TunnelSessionEvent.Established, TunnelSessionEvent.Ended }, states.Select(session => session.State).ToArray());
        Assert.IsGreaterThan(0, states[1].PacketsReceived);
    }

    [TestMethod]
    public async Task StartAsync_WireGuardPeerWithNoKeyGiven_MakesOneAndNamesItsPublicKeyOnTheLogAndTheServer()
    {
        var log = new StringWriter();
        var options = WireGuardOptions();
        options.Log = log;

        await using var server = await SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken);

        Assert.AreEqual(44, server.WireGuardPublicKey!.Length);
        StringAssert.Contains(log.ToString(), "wireguard public key: " + server.WireGuardPublicKey);
    }

    [TestMethod]
    public async Task StartAsync_WireGuardSeedGivenTwice_MakesTheSamePublicKeyAndWarns()
    {
        var log = new StringWriter();
        var options = WireGuardOptions();
        options.WireGuardSeed = 1;
        options.Log = log;
        await using var first = await SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken);
        var secondOptions = WireGuardOptions();
        secondOptions.WireGuardSeed = 1;

        await using var second = await SurlServer.StartAsync(secondOptions, new ApiTestSeams().Host, TestContext.CancellationToken);

        Assert.AreEqual(first.WireGuardPublicKey, second.WireGuardPublicKey);
        StringAssert.Contains(log.ToString(), "--wireguard-seed");
    }

    [TestMethod]
    public async Task StartAsync_WireGuardWithABadMtuOrNoPeer_IsFailedInit()
    {
        var badMtu = WireGuardOptions();
        badMtu.WireGuardMtu = 100;
        var noPeer = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        noPeer.AreExtensionsTurnedOn = true;
        noPeer.WireGuardMtu = 1400;

        var first = await Assert.ThrowsExactlyAsync<SurlServerStartException>(() => SurlServer.StartAsync(badMtu, new ApiTestSeams().Host, TestContext.CancellationToken));
        var second = await Assert.ThrowsExactlyAsync<SurlServerStartException>(() => SurlServer.StartAsync(noPeer, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, first.ExitCode);
        Assert.AreEqual(SurlExitCode.FailedInit, second.ExitCode);
    }

    [TestMethod]
    public async Task StartAsync_WireGuardWithNoPeerAndNothingElseSet_IsFailedInitNamingBothWaysIn()
    {
        var noPeer = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        noPeer.AreExtensionsTurnedOn = true;

        var refused = await Assert.ThrowsExactlyAsync<SurlServerStartException>(() => SurlServer.StartAsync(noPeer, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, refused.ExitCode);
        StringAssert.Contains(refused.Message, "the wireguard peer needs a --wireguard-peer or --wireguard-accept-any-peer");
    }

    [TestMethod]
    public async Task StartAsync_ServerWithoutAWireGuardListenUrl_HasNoWireGuardPublicKey()
    {
        var options = ApiTestSeams.Options("http://127.0.0.1:0/");

        await using var server = await SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken);

        Assert.IsNull(server.WireGuardPublicKey);
    }

    [TestMethod]
    public async Task StartAsync_WireGuardPeerWithAPresharedKeyHeldInMemory_Starts()
    {
        var options = WireGuardOptions();
        options.WireGuardPeers[0] = new SurlWireGuardPeer(options.WireGuardPeers[0].PublicKey) { PresharedKey = Convert.ToBase64String(WireGuardPeerPrivateKey) };

        await using var server = await SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken);

        Assert.IsNotNull(server.WireGuardPublicKey);
    }

    private static SurlServerOptions WireGuardOptions(params string[] otherListenUrls)
    {
        var options = ApiTestSeams.Options(["wireguard://127.0.0.1:0/", .. otherListenUrls]);
        options.AreExtensionsTurnedOn = true;
        options.WireGuardPeers.Add(new SurlWireGuardPeer(Convert.ToBase64String(WireGuardTestClient.PublicKeyOf(WireGuardClientPrivateKey))));
        return options;
    }
}
