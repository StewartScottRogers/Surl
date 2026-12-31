using Surl.Protocol.Abstractions;
using Surl.Tls13;

namespace Surl.Api;

// BL-3106: a test reads the ECHConfigList to hand to its client (ADR-0240 decision 4).
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task EchConfigListBase64_ThrowawayEchKeyOnPortZero_IsTheListForThePublicName()
    {
        var options = ApiTestSeams.Options("https://127.0.0.1:0");
        options.SelfSigned = true;
        options.ThrowawayEchKeyPublicName = "public.test";
        using var log = new StringWriter();
        options.Log = log;
        var seams = new ApiTestSeams();

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var list = server.EchConfigListBase64!;
        var config = Assert.ContainsSingle(EchConfigList.Read(Convert.FromBase64String(list)));
        Assert.AreEqual("public.test", config.Contents!.PublicName);
        StringAssert.Contains(log.ToString(), $"surl: ECH configuration list (public name public.test): {list}");
    }

    [TestMethod]
    public async Task EchConfigListBase64_WithoutAnEchOption_IsNull()
    {
        var options = ApiTestSeams.Options("https://127.0.0.1:0");
        options.SelfSigned = true;
        var seams = new ApiTestSeams();

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        Assert.IsNull(server.EchConfigListBase64);
    }

    [TestMethod]
    public async Task StartAsync_MissingEchKeyFile_IsRefusedWithCertificateProblem()
    {
        var options = ApiTestSeams.Options("https://127.0.0.1:0");
        options.SelfSigned = true;
        options.EchKeyFiles.Add("absent.pem");

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.CertificateProblem, refusal.ExitCode);
    }
}
