using System.Text;
using System.Text.RegularExpressions;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build with the <c>ECH</c> and <c>HTTP3</c> features offers Encrypted Client Hello over QUIC
/// to a live, in-process <c>surl --http3 --throwaway-ech-key</c> (ADR-0240 decision 8). On Windows each run uses the
/// static 8.21.0 build, since the reference build there has neither feature; on every other platform, the reference
/// build. Inconclusive where that build is not installed.
/// </summary>
/// <remarks>
/// Over QUIC curl 8.21.0 writes no <c>ECH: result</c> line and ends a rejected offer with exit 60, not the 101 it ends
/// one over TCP with. So an accepted offer is shown by what a rejected one cannot do: <c>--ech hard</c> receives the
/// file, against a certificate that names <c>inner.test</c> and not <c>public.test</c>.
/// </remarks>
[TestClass]
[TestCategory("Integration")]
public sealed partial class UpstreamCurlUsesEncryptedClientHelloOverQuicWithSurlTests
{
    // stunnel/static-curl's build of upstream curl's tag 8.21.0, pinned for Windows x64 (ADR-0030).
    private const string EchWindowsBuildSha256 = "589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648";

    // CURLE_PEER_FAILED_VERIFICATION: what curl ends a failed QUIC TLS handshake with, its ECH rejection included.
    private const int PeerFailedVerification = 60;

    private const string PublicName = "public.test";

    private const string InnerName = "inner.test";

    // curl's -w variable for the HTTP version it spoke: "3" for HTTP/3.
    private const string HttpVersion = "%{http_version}";

    private static readonly byte[] Hello = "hello from surl\n"u8.ToArray();

    private readonly TestCertificateAuthority authority = TestCertificateAuthority.Create();

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DeleteCertificates() => authority.Dispose();

    [TestMethod]
    public async Task GetWithHttp3OnlyAndEchHard_TheReportedConfiguration_IsAcceptedAndReceivesTheFile()
    {
        await using var surl = await StartSurlAsync();
        var configList = await ReportedConfigListAsync(surl);

        var result = await GetAsync(surl, "--cacert", authority.CaCertificateFile, "--ech", "hard", "--ech", $"ecl:{configList}");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual((byte[])[.. Hello, (byte)'3'], result.StandardOutput);
    }

    [TestMethod]
    public async Task GetWithHttp3OnlyAndEchHard_AStaleConfiguration_IsRefusedWhereTheCurrentOneIsNot()
    {
        // The configuration of a server whose throwaway key died with it.
        string staleConfigList;
        await using (var earlier = await StartSurlAsync())
        {
            staleConfigList = await ReportedConfigListAsync(earlier);
        }

        await using var surl = await StartSurlAsync();

        var current = await GetAsync(surl, "-k", "--ech", "hard", "--ech", $"ecl:{await ReportedConfigListAsync(surl)}");
        var stale = await GetAsync(surl, "-k", "--ech", "hard", "--ech", $"ecl:{staleConfigList}");

        // -k verifies no certificate, so the stale configuration alone is what fails.
        Assert.AreEqual(0, current.ExitCode, current.StandardError);
        Assert.AreEqual(PeerFailedVerification, stale.ExitCode, stale.StandardError);
    }

    [TestMethod]
    public async Task GetWithHttp3OnlyAndEchGrease_ServerWithAnEchKey_ReceivesTheFile()
    {
        await using var surl = await StartSurlAsync();

        var result = await GetAsync(surl, "--cacert", authority.CaCertificateFile, "--ech", "grease");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual((byte[])[.. Hello, (byte)'3'], result.StandardOutput);
    }

    [GeneratedRegex(@"surl: ECH configuration list \(public name public\.test\): (?<list>[A-Za-z0-9+/=]+)\r?\n")]
    private static partial Regex ConfigListLine();

    private async Task<string> ReportedConfigListAsync(SurlOnLoopback surl)
    {
        await SurlOnLoopback.WaitUntilAsync(
            () => ConfigListLine().IsMatch(surl.Log), () => $"surl reported no ECH configuration list. {surl.Diagnosis}", TestContext.CancellationToken);

        return ConfigListLine().Match(surl.Log).Groups["list"].Value;
    }

    private Task<SurlOnLoopback> StartSurlAsync() =>
        SurlOnLoopback.StartAsync(
            "https",
            new Dictionary<string, byte[]> { ["hello.txt"] = Hello },
            [],
            ["--http3", "--cert", authority.ServerCertificateFile, "--key", authority.ServerKeyFile, "--throwaway-ech-key", PublicName],
            TestContext.CancellationToken);

    // ECH hides a server name, so curl is given one and told where it is.
    private Task<UpstreamCurlRunResult> GetAsync(SurlOnLoopback surl, params string[] options)
    {
        var port = surl.BaseUrl.Port;
        string[] arguments =
            ["-sS", "-v", "--http3-only", "--resolve", $"{InnerName}:{port}:127.0.0.1", "-w", HttpVersion, .. options, $"https://{InnerName}:{port}/hello.txt"];

        return UpstreamCurlLocator.CurrentPlatform == "win-x64"
            ? PinnedUpstreamCurl.RunSupplementaryBuildAsync(TestContext, EchWindowsBuildSha256, arguments)
            : PinnedUpstreamCurl.RunAsync(TestContext, arguments);
    }
}
