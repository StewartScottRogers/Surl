using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2847: SurlServerOptions.VmSocket is --vm-socket and SurlServer.BoundVmSocket says where to connect (ADR-0218, decisions 6 to 8).
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task BoundVmSocket_AListenerOnAVsock_IsTheEndpointAndBoundUrlsKeepsTheListenUrl()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = "vsock:local:5000";
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        Assert.AreEqual("vsock:local:5000", server.BoundVmSocket);
        Assert.AreEqual("http://localhost/", server.BoundUrl.ToString());
    }

    [TestMethod]
    public async Task BoundVmSocket_AHyperVService_IsWrittenWithTheServiceAsAGuid()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = "hyperv:Loopback:2761";
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        Assert.AreEqual($"hyperv:loopback:{VmSocketAddress.ServiceIdForPort(2761):D}", server.BoundVmSocket);
    }

    [TestMethod]
    public async Task BoundVmSocket_NoVmSocket_IsNull()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);

        Assert.IsNull(server.BoundVmSocket);
    }

    [TestMethod]
    public async Task StartAsync_AVmSocketThatDoesNotParse_IsRefusedAsSurlRefusesIt()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = "vsock:0:5000";
        var seams = new ApiTestSeams();

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, refusal.ExitCode);
        Assert.Contains("option --vm-socket: the context id cannot be 0, the hypervisor", refusal.Lines[0]);
    }

    [TestMethod]
    public async Task StartAsync_VmSocketWithANamedPipe_IsRefusedAsSurlRefusesIt()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = "vsock:local:5000";
        options.NamedPipe = "surl-test";
        var seams = new ApiTestSeams();

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, refusal.ExitCode);
        Assert.Contains("option --vm-socket: cannot be used with --named-pipe", refusal.Lines[0]);
    }

    [TestMethod]
    public async Task StartAsync_VmSocketWithAUnixSocket_IsRefusedAsSurlRefusesIt()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = "vsock:local:5000";
        options.AdditionalArguments.Add("--unix-socket");
        options.AdditionalArguments.Add("surl.sock");
        var seams = new ApiTestSeams();

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, refusal.ExitCode);
        Assert.Contains("option --vm-socket: cannot be used with --unix-socket", refusal.Lines[0]);
    }

    [TestMethod]
    public async Task StartAsync_AnEndpointForEveryPartition_WarnsOnTheLog()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = "vsock:any:5000";
        var log = new StringWriter();
        options.Log = log;
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        Assert.Contains("surl: warning: --vm-socket vsock:any:5000 accepts connections from every partition", log.ToString());
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Linux)]
    public async Task StartAsync_VsockOffLinux_FailsWithTheBindFailure()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = "vsock:local:*";

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.BindFailed, refusal.ExitCode);
        Assert.AreEqual("(45) vsock sockets exist only on Linux", refusal.Lines[0]);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task StartAsync_HyperVOffWindows_FailsWithTheBindFailure()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = "hyperv:loopback:2761";

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.BindFailed, refusal.ExitCode);
        Assert.AreEqual("(45) Hyper-V sockets exist only on Windows", refusal.Lines[0]);
    }
}
