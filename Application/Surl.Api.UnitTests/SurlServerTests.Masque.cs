using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2691 (ADR-0216 decision 7): the MASQUE proxy is an extended server, so Surl.Api starts it from a masque:// listen URL
// with AreExtensionsTurnedOn and a certificate. Its login and its allowed targets are options surl already has, which
// travel in AdditionalArguments. The fake listener factory never delivers a datagram flow, so what these tests prove is
// the start and the stop, the refusals, and the arguments; a tunnel event needs a QUIC client (BL-2801, BL-2866).
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task StartAsync_MasqueOnLoopbackPortZeroWithASelfSignedCertificate_BindsAndListsItsUrl()
    {
        var seams = new ApiTestSeams();

        await using var server = await SurlServer.StartAsync(MasqueOptions(), seams.Host, TestContext.CancellationToken);

        Assert.AreEqual(new Uri($"masque://127.0.0.1:{FakeListenerFactory.BoundPort}/"), server.BoundUrl);
        Assert.AreEqual(2, seams.ListenerFactory.OpenListenerCount, "The TCP and the UDP listener of one shared port.");
        Assert.IsNotNull(server.SelfSignedCertificatePem);
    }

    [TestMethod]
    public async Task StartAsync_MasqueWithAProxyAccountAndAnAllowedOrigin_StartsAndWarnsOfTheWidening()
    {
        var seams = new ApiTestSeams();
        var log = new StringWriter();
        var options = MasqueOptions();
        options.Log = log;
        options.AdditionalArguments.Add("-U");
        options.AdditionalArguments.Add("alice:secret");
        options.AdditionalArguments.Add("--proxy-allow-origin");
        options.AdditionalArguments.Add("*");

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        Assert.IsTrue(server.ProxyAccounts.HasAccounts);
        StringAssert.Contains(log.ToString(), "proxy-allow-origin");
    }

    [TestMethod]
    public async Task StartAsync_MasqueWithoutACertificate_IsRefusedAsCertificateProblemBeforeAnythingBinds()
    {
        var seams = new ApiTestSeams();
        var options = MasqueOptions();
        options.SelfSigned = false;

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(() => SurlServer.StartAsync(
            options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.CertificateProblem, exception.ExitCode);
        Assert.AreEqual(0, seams.ListenerFactory.OpenListenerCount);
    }

    [TestMethod]
    public async Task StartAsync_MasqueWithExtensionsOff_IsRefusedAsUnsupportedProtocol()
    {
        var seams = new ApiTestSeams();
        var options = MasqueOptions();
        options.AreExtensionsTurnedOn = false;

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(() => SurlServer.StartAsync(
            options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.UnsupportedProtocol, exception.ExitCode);
    }

    // BL-2797: the two address members are the --masque-* options, so a start takes them and surl's refusals hold.
    [TestMethod]
    public async Task StartAsync_MasqueWithBothAddresses_Starts()
    {
        var options = MasqueOptions();
        options.MasqueAddress = "10.99.0.1";
        options.MasqueClientAddress = "10.99.0.2";

        await using var server = await SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken);

        Assert.AreEqual(new Uri($"masque://127.0.0.1:{FakeListenerFactory.BoundPort}/"), server.BoundUrl);
    }

    [TestMethod]
    [DataRow("127.0.0.1", null)]
    [DataRow("10.99.0.1", "10.99.0.1")]
    public async Task StartAsync_MasqueWithAnUnusableOrEqualAddress_IsFailedInit(string address, string? client)
    {
        var options = MasqueOptions();
        options.MasqueAddress = address;
        options.MasqueClientAddress = client;

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(() => SurlServer.StartAsync(
            options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, exception.ExitCode);
    }

    [TestMethod]
    public async Task StartAsync_AMasqueAddressWithoutAMasqueListenUrl_IsFailedInit()
    {
        var options = ApiTestSeams.Options("http://127.0.0.1:0/");
        options.AreExtensionsTurnedOn = true;
        options.MasqueAddress = "10.99.0.1";

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(() => SurlServer.StartAsync(
            options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, exception.ExitCode);
    }

    private static SurlServerOptions MasqueOptions()
    {
        var options = ApiTestSeams.Options("masque://127.0.0.1:0/");
        options.AreExtensionsTurnedOn = true;
        options.SelfSigned = true;
        return options;
    }
}
