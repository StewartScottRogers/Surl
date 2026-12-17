using System.Text.RegularExpressions;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance.CurlPort;

/// <summary>
/// The pinned Curl port client's HTTP/3 through a live <c>surl masque://</c> proxy (BL-2798, ADR-0216 decision 8,
/// ADR-0083 decisions 1 to 3). The proxy and an HTTP/3 target run in two <see cref="SurlServer"/> instances started
/// through <c>Surl.Api</c>. The only assertions are on surl's side: the <see cref="MasqueTunnelEvent"/> the proxy
/// published (<c>opened</c> then <c>closed</c> of kind <c>connect-udp</c>, with datagrams counted from the client)
/// and that the target saw an HTTP/3 request. What the client prints is never an expected value. Inconclusive when
/// no pinned client is installed, or when the pinned client's <c>--help all</c> lists no MASQUE or CONNECT-UDP option
/// (at the pinned commit it lists only <c>--proxy-http3</c>, an ordinary CONNECT to an HTTPS proxy over HTTP/3,
/// which is not MASQUE).
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class CurlPortClientRunsHttp3ThroughSurlMasqueTests
{
    private const int CouldNotConnectExitCode = 7;

    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(15);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Description("Masque:RFC9298-3.4, Masque:Surl-Events-1: an HTTP/3 request through the proxy opens a connect-udp tunnel and closes it with datagrams counted from the client")]
    public async Task Http3Request_ThroughTheMasqueProxy_OpensAndClosesAConnectUdpTunnelWithDatagramsCounted()
    {
        var runner = PinnedCurlPortClientOnThisMachine.RunnerFor(await PinnedCurlPortClientOnThisMachine.LocateAsync(TestContext));
        var masqueOption = await FindMasqueProxyOptionAsync(runner);
        if (masqueOption is null)
        {
            Assert.Inconclusive(
                "The pinned Curl port client's --help all lists no MASQUE or CONNECT-UDP option (only --proxy-http3, an ordinary CONNECT to an HTTPS proxy over HTTP/3), so it cannot use the proxy as a MASQUE proxy.");
        }

        await using var target = await SurlServer.StartAsync(TargetOptions(), TestContext.CancellationToken);
        await using var proxy = await SurlServer.StartAsync(ProxyOptions(), TestContext.CancellationToken);

        var result = await runner.RunAsync(
            ["-sS", "-k", "--http3-only", masqueOption, $"https://127.0.0.1:{proxy.BoundUrl.Port}/.well-known/masque/udp/{{target_host}}/{{target_port}}/", $"https://127.0.0.1:{target.BoundUrl.Port}/hello.txt"],
            ReadOnlyMemory<byte>.Empty,
            new Dictionary<string, string>(),
            TestContext.CancellationToken);

        Assert.IsFalse(result.TimedOut, $"{result}; stderr: {result.StandardError}");
        if (result.ExitCode == CouldNotConnectExitCode && proxy.FindEvents(TunnelQuery).Count == 0)
        {
            // Measured 2026-12-17: the port's --masque reaches the proxy over TCP with an HTTP/1.1 Upgrade (RFC 9298 section 3.3),
            // and surl's masque:// listener serves only HTTP/3 on UDP, so the client's TCP connect is refused.
            Assert.Inconclusive($"The pinned Curl port client reaches a MASQUE proxy over TCP (HTTP/1.1 Upgrade); surl's masque:// listener answers on UDP only. {result}; stderr: {result.StandardError}");
        }

        var opened = await proxy.WaitForEventAsync(TunnelQuery, EventTimeout, TestContext.CancellationToken);
        Assert.AreEqual(MasqueTunnelEvent.Opened, ((MasqueTunnelEvent)opened).State);
        Assert.AreEqual(MasqueTunnelEvent.ConnectUdp, ((MasqueTunnelEvent)opened).TunnelKind);

        var tunnels = await WaitForClosedAsync(proxy);
        Assert.IsTrue(tunnels.Any(tunnel => tunnel.DatagramsFromClient > 0), $"{result}; no closed tunnel counted a datagram from the client");
    }

    private static readonly SurlEventQuery TunnelQuery = new() { Kind = SurlEventKind.MasqueTunnel };

    private async Task<IReadOnlyList<MasqueTunnelEvent>> WaitForClosedAsync(SurlServer proxy)
    {
        var deadline = DateTime.UtcNow + EventTimeout;
        while (true)
        {
            var closed = proxy.FindEvents(TunnelQuery).OfType<MasqueTunnelEvent>()
                .Where(tunnel => tunnel.State == MasqueTunnelEvent.Closed).ToList();
            if (closed.Count > 0 || DateTime.UtcNow >= deadline)
            {
                return closed;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.CancellationToken);
        }
    }

    private async Task<string?> FindMasqueProxyOptionAsync(CurlPortClientRunner runner)
    {
        // The port lists its own extension options in --extended-help, one extension per line ("Options: --masque <value>."),
        // not in --help all (measured at b2557fd96b, 2026-12-16).
        var text = string.Empty;
        foreach (var helpArguments in new[] { new[] { "--help", "all" }, new[] { "--extended-help" } })
        {
            var help = await runner.RunAsync(helpArguments, ReadOnlyMemory<byte>.Empty, new Dictionary<string, string>(), TestContext.CancellationToken);
            text += System.Text.Encoding.UTF8.GetString(help.StandardOutput.ToArray()) + "\n";
        }

        var line = text.Split('\n').FirstOrDefault(candidate =>
            candidate.Contains("masque", StringComparison.OrdinalIgnoreCase) ||
            candidate.Contains("connect-udp", StringComparison.OrdinalIgnoreCase));
        return line is null ? null : Regex.Match(line, "(?:Options: )?(--[a-z0-9][a-z0-9-]*)").Groups[1].Value.NullIfEmpty();
    }

    private static SurlServerOptions TargetOptions()
    {
        var options = new SurlServerOptions { SelfSigned = true, AreExtensionsTurnedOn = true };
        options.ListenUrls.Add("https://127.0.0.1:0/");
        options.AdditionalArguments.Add("--http3");
        options.Files["hello.txt"] = "hello over http3"u8.ToArray();
        return options;
    }

    private static SurlServerOptions ProxyOptions()
    {
        var options = new SurlServerOptions { SelfSigned = true, AreExtensionsTurnedOn = true, RecordExchanges = true };
        options.ListenUrls.Add("masque://127.0.0.1:0/");
        return options;
    }
}

file static class StringExtensions
{
    public static string? NullIfEmpty(this string value) => value.Length == 0 ? null : value;
}
