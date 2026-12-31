using System.Text;
using System.Text.RegularExpressions;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build with the <c>ECH</c> feature offers Encrypted Client Hello to a
/// live, in-process <c>surl --throwaway-ech-key</c> over <c>https</c> (ADR-0240). Where the offer is
/// not to be rejected, curl verifies the certificate against a <see cref="TestCertificateAuthority"/>.
/// On Windows x64 each run uses the static 8.21.0 build, since the reference build there has no ECH
/// feature; on every other platform, the reference build. Inconclusive where that build is not
/// installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed partial class UpstreamCurlUsesEncryptedClientHelloWithSurlTests
{
    // stunnel/static-curl's build of upstream curl's tag 8.21.0, pinned for Windows x64 (ADR-0030).
    private const string EchWindowsBuildSha256 = "589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648";

    // CURLE_ECH_REQUIRED: the server did not accept the offer curl required it to.
    private const int EchRequired = 101;

    private const string PublicName = "public.test";

    private const string InnerName = "inner.test";

    // curl's -v line for an offer the server accepted, naming both ClientHellos' server names.
    private const string Accepted = $"ECH: result: status is succeeded, inner is {InnerName}, outer is {PublicName}";

    // curl's -v line for each ServerHello it reads, a HelloRetryRequest being one.
    private const string ServerHelloRead = "(IN), TLS handshake, Server hello (2):";

    private static readonly byte[] Hello = "hello from surl\n"u8.ToArray();

    private readonly TestCertificateAuthority authority = TestCertificateAuthority.Create();

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DeleteCertificates() => authority.Dispose();

    [TestMethod]
    public async Task GetWithEchHard_TheReportedConfiguration_IsAcceptedAndReceivesTheFile()
    {
        await using var surl = await StartSurlAsync();
        var configList = await ReportedConfigListAsync(surl);

        var result = await GetAsync(surl, "--cacert", authority.CaCertificateFile, "--ech", "hard", "--ech", $"ecl:{configList}");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(Hello, result.StandardOutput);
        StringAssert.Contains(result.StandardError, Accepted);
        Assert.AreEqual(1, CountOf(result.StandardError, ServerHelloRead), result.StandardError);
    }

    [TestMethod]
    public async Task GetWithEchHard_AStaleConfiguration_ExitsEchRequired()
    {
        // The configuration of a server whose throwaway key died with it.
        string staleConfigList;
        await using (var earlier = await StartSurlAsync())
        {
            staleConfigList = await ReportedConfigListAsync(earlier);
        }

        await using var surl = await StartSurlAsync();

        var result = await GetAsync(surl, "-k", "--ech", "hard", "--ech", $"ecl:{staleConfigList}");

        Assert.AreEqual(EchRequired, result.ExitCode, result.StandardError);
        Assert.IsEmpty(result.StandardOutput);
    }

    [TestMethod]
    public async Task GetWithEchGrease_ServerWithAnEchKey_ReceivesTheFile()
    {
        await using var surl = await StartSurlAsync();

        var result = await GetAsync(surl, "--cacert", authority.CaCertificateFile, "--ech", "grease");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(Hello, result.StandardOutput);
    }

    [TestMethod]
    public async Task GetWithEchHard_AKeyShareSurlDoesNotServe_IsAcceptedThroughAHelloRetryRequest()
    {
        await using var surl = await StartSurlAsync();
        var configList = await ReportedConfigListAsync(surl);

        // curl sends a key share for the first curve only, and surl serves no ffdhe4096, so surl
        // must answer with a HelloRetryRequest naming x25519.
        var result = await GetAsync(surl, "--cacert", authority.CaCertificateFile, "--curves", "ffdhe4096:x25519", "--ech", "hard", "--ech", $"ecl:{configList}");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(Hello, result.StandardOutput);
        StringAssert.Contains(result.StandardError, Accepted);
        Assert.AreEqual(2, CountOf(result.StandardError, ServerHelloRead), result.StandardError);
    }

    private static int CountOf(string text, string part) => (text.Length - text.Replace(part, string.Empty).Length) / part.Length;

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
            ["--cert", authority.ServerCertificateFile, "--key", authority.ServerKeyFile, "--throwaway-ech-key", PublicName],
            TestContext.CancellationToken);

    // ECH hides a server name, so curl is given one and told where it is. --ssl-no-revoke is for a
    // Schannel build, which would ask a revocation list the test CA does not publish.
    private Task<UpstreamCurlRunResult> GetAsync(SurlOnLoopback surl, params string[] options)
    {
        var port = surl.BaseUrl.Port;
        string[] arguments =
            ["-sS", "-v", "--ssl-no-revoke", "--resolve", $"{InnerName}:{port}:127.0.0.1", .. options, $"https://{InnerName}:{port}/hello.txt"];

        return UpstreamCurlLocator.CurrentPlatform == "win-x64"
            ? PinnedUpstreamCurl.RunSupplementaryBuildAsync(TestContext, EchWindowsBuildSha256, arguments)
            : PinnedUpstreamCurl.RunAsync(TestContext, arguments);
    }
}
