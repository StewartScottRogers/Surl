using System.Text.RegularExpressions;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance.CurlPort;

/// <summary>
/// The pinned Curl port client's Oblivious DNS over HTTPS (<c>--odoh-proxy</c> with <c>--odoh-target</c>) against a
/// live <c>surl</c> proxy and target (BL-2737, ADR-0222, ADR-0083 decisions 1 to 3, RFC 9230). The target, the proxy
/// and an HTTP listener are three <see cref="SurlServer"/> instances started through <c>Surl.Api</c>; the target's
/// zone names the HTTP listener's address, so the client resolves a name through the proxy and then fetches a file
/// from the address it was told. The only assertions are on surl's side: the <see cref="ObliviousDnsEvent"/> the
/// target published (the name asked, answered <c>NOERROR</c>), the one the proxy published (the target it relayed to,
/// no name), the file's bytes in what the HTTP listener served, and the client's exit code. What the client prints is
/// never an expected value. Inconclusive when no pinned client is installed, or when the pinned client does not
/// accept <c>--odoh-proxy</c> and <c>--odoh-target</c> (they are absent from its <c>--help all</c>, so the options
/// are probed by running them).
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class CurlPortClientResolvesThroughSurlObliviousDohTests
{
    private const string Zone = "$TTL 3600\n@ IN SOA ns.test. host.test. 1 7200 3600 1209600 300\nfiles IN A 127.0.0.1\n";

    private static readonly byte[] FileBytes = "bytes served after an oblivious lookup\n"u8.ToArray();

    private const int CouldNotResolveHostExitCode = 6;

    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(15);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Description("DnsQuery:RFC9230-6.2, DnsQuery:RFC9230-4.1, DnsQuery:Surl-Odoh-Events-1: a name resolved through the proxy reaches the target sealed, the file is fetched from the answered address")]
    public async Task NameResolvedThroughTheProxy_IsAskedOfTheTargetByNameAndTheFileIsFetchedFromTheAnswer()
    {
        var runner = PinnedCurlPortClientOnThisMachine.RunnerFor(await PinnedCurlPortClientOnThisMachine.LocateAsync(TestContext));
        await AssertClientAcceptsObliviousOptionsAsync(runner);

        await using var web = await SurlServer.StartAsync(WebOptions(), TestContext.CancellationToken);
        await using var target = await SurlServer.StartAsync(TargetOptions(), TestContext.CancellationToken);
        await using var proxy = await SurlServer.StartAsync(ProxyOptions(), TestContext.CancellationToken);
        var targetPort = target.BoundUrl.Port;

        var result = await runner.RunAsync(
            [
                "-sS", "-k", "-m", "30",
                "--odoh-proxy", $"https://127.0.0.1:{proxy.BoundUrl.Port}/odoh-proxy",
                "--odoh-target", $"https://127.0.0.1:{targetPort}/dns-query",
                $"http://files.test:{web.BoundUrl.Port}/hello.txt",
            ],
            ReadOnlyMemory<byte>.Empty,
            new Dictionary<string, string>(),
            TestContext.CancellationToken);

        var diagnostics = $"{result}; stderr: {result.StandardError}; target exchanges: {target.Exchanges.Count}, proxy exchanges: {proxy.Exchanges.Count}";
        Assert.IsFalse(result.TimedOut, diagnostics);
        if (result.ExitCode == CouldNotResolveHostExitCode && target.FindEvents(ObliviousQuery).Count == 0 && proxy.FindEvents(ObliviousQuery).Count == 0)
        {
            // Measured 2026-12-12: the pinned commit (2026-11-16) predates the port's BL-6389, which routes the ODoH hops'
            // TLS through -k, --cacert and --capath. The client reached surl's target, its handshake was refused (it
            // verified the throwaway certificate against the system store) and it never sent a query. Not a surl result.
            Assert.Inconclusive(
                "The pinned Curl port client does not apply -k or --cacert to its --odoh-proxy and --odoh-target connections (they were added to the port after the pinned commit, BL-6389), so it cannot reach a surl target with a throwaway certificate. " + diagnostics);
        }

        Assert.AreEqual(0, result.ExitCode, diagnostics);
        var asked = (ObliviousDnsEvent)await target.WaitForEventAsync(ObliviousQuery, EventTimeout, TestContext.CancellationToken);
        Assert.AreEqual(ObliviousDnsEvent.Target, asked.Role, diagnostics);
        Assert.AreEqual("files.test", asked.Name?.TrimEnd('.'), diagnostics);
        Assert.AreEqual("NOERROR", asked.ResponseCode, diagnostics);
        Assert.AreEqual(200, asked.Status, diagnostics);

        var relayed = (ObliviousDnsEvent)await proxy.WaitForEventAsync(ObliviousQuery, EventTimeout, TestContext.CancellationToken);
        Assert.AreEqual(ObliviousDnsEvent.Proxy, relayed.Role, diagnostics);
        Assert.IsNull(relayed.Name, "a proxy cannot read the question");
        StringAssert.Contains(relayed.TargetHost, targetPort.ToString(System.Globalization.CultureInfo.InvariantCulture), diagnostics);
        Assert.AreEqual(200, relayed.Status, diagnostics);

        var fileFetch = web.FindExchanges(new SurlEventQuery { Scheme = "http" });
        Assert.IsTrue(fileFetch.Count > 0, $"{diagnostics}; the HTTP listener saw no request");
        CollectionAssert.AreEqual(FileBytes, result.StandardOutput.ToArray(), diagnostics);
    }

    private static readonly SurlEventQuery ObliviousQuery = new() { Kind = SurlEventKind.ObliviousDns };

    private async Task AssertClientAcceptsObliviousOptionsAsync(CurlPortClientRunner runner)
    {
        var probe = await runner.RunAsync(
            ["-sS", "-m", "5", "--odoh-proxy", "https://127.0.0.1:1/", "--odoh-target", "https://127.0.0.1:2/", "http://oblivious.test/"],
            ReadOnlyMemory<byte>.Empty,
            new Dictionary<string, string>(),
            TestContext.CancellationToken);
        if (Regex.IsMatch(probe.StandardError, "option --odoh-(proxy|target): is unknown"))
        {
            Assert.Inconclusive("The pinned Curl port client does not accept --odoh-proxy and --odoh-target, so it cannot resolve through an Oblivious DoH proxy.");
        }
    }

    private static SurlServerOptions WebOptions()
    {
        var options = new SurlServerOptions { AllowAnonymous = true, RecordExchanges = true };
        options.ListenUrls.Add("http://127.0.0.1:0/");
        options.Files["hello.txt"] = FileBytes;
        return options;
    }

    private static SurlServerOptions TargetOptions()
    {
        var options = DnsOptions();
        options.OdohTarget = true;
        options.DnsZones = [new SurlDnsZone("test", Zone)];
        return options;
    }

    private static SurlServerOptions ProxyOptions()
    {
        var options = DnsOptions();
        options.OdohProxy = true;
        options.OdohProxyInsecure = true;
        return options;
    }

    private static SurlServerOptions DnsOptions()
    {
        var options = new SurlServerOptions { SelfSigned = true, AreExtensionsTurnedOn = true, AllowAnonymous = true, RecordExchanges = true };
        options.ListenUrls.Add("dns://127.0.0.1:0/");
        options.AdditionalArguments.Add("--dns-transport");
        options.AdditionalArguments.Add("https");
        return options;
    }
}
