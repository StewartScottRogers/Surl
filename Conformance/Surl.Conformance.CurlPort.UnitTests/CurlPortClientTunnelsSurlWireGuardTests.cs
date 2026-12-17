using System.Text.RegularExpressions;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance.CurlPort;

/// <summary>
/// The pinned Curl port client's WireGuard tunnel to a live <c>surl wireguard://</c> peer (BL-2793, ADR-0219, ADR-0210
/// decision 2, ADR-0083 decisions 1 to 3). The peer, with an inner <c>http</c> listener, runs in a <see cref="SurlServer"/>
/// started through <c>Surl.Api</c> and accepts any client key (<c>--wireguard-accept-any-peer</c>), since the client's
/// own key is made by the client. The only assertions are on surl's side: the accepted <see cref="LoginJudgedEvent"/> of
/// scheme <c>wireguard</c> and the <see cref="TunnelSessionEvent"/> <c>established</c> with packets
/// received, then, once the peer is stopped, the <c>ended</c> event of the same peer key (BL-2915). What the client prints and the tunnelled HTTP bytes are never asserted. Inconclusive when no pinned client
/// is installed, or when the pinned client lists no WireGuard option in <c>--help all</c> or <c>--extended-help</c>.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class CurlPortClientTunnelsSurlWireGuardTests
{
    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(15);

    private static readonly SurlEventQuery LoginQuery = new() { Kind = SurlEventKind.LoginJudged };

    private static readonly SurlEventQuery TunnelQuery = new() { Kind = SurlEventKind.TunnelSession };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Description("WireGuard:Noise-IKpsk2, WireGuard:Surl-Events-1: a client tunnel is judged accepted and established with packets received")]
    public async Task WireGuardClient_TunnelsToThePeer_IsJudgedAcceptedAndEstablishedWithPacketsReceived()
    {
        var runner = PinnedCurlPortClientOnThisMachine.RunnerFor(await PinnedCurlPortClientOnThisMachine.LocateAsync(TestContext));
        var wireGuardOption = await FindWireGuardOptionAsync(runner);
        if (wireGuardOption is null)
        {
            Assert.Inconclusive(
                "The pinned Curl port client's --help all lists no WireGuard option, so it cannot open a WireGuard tunnel to the peer.");
        }

        await using var peer = await SurlServer.StartAsync(PeerOptions(), TestContext.CancellationToken);
        var peerPublicKey = peer.WireGuardPublicKey;
        Assert.IsNotNull(peerPublicKey);
        var configurationPath = Path.Combine(Path.GetTempPath(), $"surl-wireguard-client-{Guid.NewGuid():N}.conf");
        try
        {
            await File.WriteAllTextAsync(
                configurationPath,
                $"[Interface]\nPrivateKey = {Convert.ToBase64String(new byte[32].Select((_, index) => (byte)(index + 1)).ToArray())}\nAddress = 10.77.0.2/32\n\n"
                + $"[Peer]\nPublicKey = {peerPublicKey}\nEndpoint = 127.0.0.1:{peer.BoundUrl.Port}\nAllowedIPs = 10.77.0.1/32\n",
                TestContext.CancellationToken);

            var result = await runner.RunAsync(
                ["-sS", wireGuardOption, configurationPath, "http://10.77.0.1/hello.txt"],
                ReadOnlyMemory<byte>.Empty,
                new Dictionary<string, string>(),
                TestContext.CancellationToken);

            Assert.IsFalse(result.TimedOut, $"{result}; stderr: {result.StandardError}");
            var login = (LoginJudgedEvent)await peer.WaitForEventAsync(LoginQuery, EventTimeout, TestContext.CancellationToken);
            Assert.AreEqual("wireguard", login.Scheme);
            Assert.IsTrue(login.IsAccepted);

            var established = (TunnelSessionEvent)await peer.WaitForEventAsync(TunnelQuery, EventTimeout, TestContext.CancellationToken);
            Assert.AreEqual(TunnelSessionEvent.Established, established.State);

            Assert.IsGreaterThan(0, established.PacketsReceived, $"{result}; stderr: {result.StandardError}");

            // Stopping the peer ends every confirmed session and publishes "ended" with its packet counts (BL-2915).
            await peer.StopAsync(TestContext.CancellationToken);
            var ended = peer.FindEvents(TunnelQuery).Cast<TunnelSessionEvent>().Single(session => session.State == TunnelSessionEvent.Ended);
            Assert.AreEqual(established.PeerPublicKey, ended.PeerPublicKey);
            Assert.IsGreaterThanOrEqualTo(established.PacketsReceived, ended.PacketsReceived);
        }
        finally
        {
            File.Delete(configurationPath);
        }
    }

    private async Task<string?> FindWireGuardOptionAsync(CurlPortClientRunner runner)
    {
        // The port lists its own extension options in --extended-help ("Options: --wireguard <value>."), not in --help all.
        var text = string.Empty;
        foreach (var helpArguments in new[] { new[] { "--help", "all" }, new[] { "--extended-help" } })
        {
            var help = await runner.RunAsync(helpArguments, ReadOnlyMemory<byte>.Empty, new Dictionary<string, string>(), TestContext.CancellationToken);
            text += System.Text.Encoding.UTF8.GetString(help.StandardOutput.ToArray()) + "\n";
        }

        var line = text.Split('\n').FirstOrDefault(candidate => candidate.Contains("wireguard", StringComparison.OrdinalIgnoreCase));
        var option = line is null ? string.Empty : Regex.Match(line, "(?:Options: )?(--[a-z0-9][a-z0-9-]*)").Groups[1].Value;
        return option.Length == 0 ? null : option;
    }

    private static SurlServerOptions PeerOptions()
    {
        var options = new SurlServerOptions { AreExtensionsTurnedOn = true, WireGuardAcceptAnyPeer = true, RecordExchanges = true };
        options.ListenUrls.Add("wireguard://127.0.0.1:0/");
        options.ListenUrls.Add("http://10.77.0.1:80/");
        options.Files["hello.txt"] = "hello through wireguard"u8.ToArray();
        return options;
    }
}
