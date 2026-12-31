using Surl.Api;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build with the <c>ECH</c> feature offers a stale <c>ECHConfigList</c> to a live,
/// in-process <c>surl --self-signed --throwaway-ech-key</c> and verifies the throwaway certificate with
/// <c>--cacert</c> for the public name, so it ends with <c>ECH required</c> rather than a certificate error
/// (ADR-0240 decision 6). On Windows x64 each run uses the static 8.21.0 build, since the reference build
/// there has no ECH feature; on every other platform, the reference build. Inconclusive where that build is
/// not installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlRejectsStaleEchWithSurlTests
{
    // stunnel/static-curl's build of upstream curl's tag 8.21.0, pinned for Windows x64 (ADR-0030).
    private const string EchWindowsBuildSha256 = "589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648";

    // CURLE_ECH_REQUIRED: the server did not accept the offer curl required it to.
    private const int EchRequired = 101;

    private const string PublicName = "public.test";

    private const string InnerName = "inner.test";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task GetWithEchHardAndCacert_AStaleConfiguration_VerifiesThePublicNameAndExitsEchRequired()
    {
        // The configuration of a server whose throwaway key died with it.
        string staleConfigList;
        await using (var earlier = await StartSurlAsync())
        {
            staleConfigList = earlier.EchConfigListBase64!;
        }

        await using var surl = await StartSurlAsync();
        var directory = Directory.CreateTempSubdirectory("surl-conformance-ech-");
        try
        {
            var certificateFile = Path.Combine(directory.FullName, "surl.pem");
            await File.WriteAllTextAsync(certificateFile, surl.SelfSignedCertificatePem, TestContext.CancellationToken);
            var port = surl.BoundUrl.Port;

            // --ssl-no-revoke is for a Schannel build; the throwaway certificate has no revocation list.
            string[] arguments =
            [
                "-sS", "-v", "--ssl-no-revoke", "--cacert", certificateFile, "--ech", "hard", "--ech", $"ecl:{staleConfigList}",
                "--resolve", $"{InnerName}:{port}:127.0.0.1", $"https://{InnerName}:{port}/",
            ];

            var result = UpstreamCurlLocator.CurrentPlatform == "win-x64"
                ? await PinnedUpstreamCurl.RunSupplementaryBuildAsync(TestContext, EchWindowsBuildSha256, arguments)
                : await PinnedUpstreamCurl.RunAsync(TestContext, arguments);

            Assert.AreEqual(EchRequired, result.ExitCode, result.StandardError);
            Assert.IsEmpty(result.StandardOutput);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private Task<SurlServer> StartSurlAsync() =>
        SurlServer.StartAsync(
            new SurlServerOptions
            {
                ListenUrls = { "https://127.0.0.1:0" },
                SelfSigned = true,
                ThrowawayEchKeyPublicName = PublicName,
            },
            TestContext.CancellationToken);
}
