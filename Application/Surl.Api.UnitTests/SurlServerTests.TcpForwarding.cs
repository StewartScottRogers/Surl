using Surl.Cli;

namespace Surl.Api;

// BL-2666: SurlServerOptions.AllowTcpForwarding and TcpForwardingDestinations are --allow-tcp-forwarding and
// --tcp-forwarding-destination (ADR-0051 Amendment 3). The channel relay itself is tested in
// Surl.Protocol.Ssh.UnitTests (SshDirectTcpIpTests) and the composition in Surl.Composition.UnitTests.
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task StartAsync_SftpWithTcpForwardingAndADestination_StartsAndWritesBothWarnings()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("sftp://127.0.0.1:0");
        options.ThrowawayHostKey = true;
        options.AllowTcpForwarding = true;
        options.TcpForwardingDestinations = ["db.test:5432"];
        options.Log = new StringWriter();

        await using (await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken))
        {
        }

        var log = options.Log.ToString()!;
        StringAssert.Contains(log, "surl: warning: --allow-tcp-forwarding: a logged-in SSH client may open TCP connections to loopback");
        StringAssert.Contains(log, "surl: warning: --tcp-forwarding-destination db.test:5432:");
    }

    [TestMethod]
    public async Task StartAsync_SftpWithoutTcpForwarding_WritesNoForwardingWarning()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("sftp://127.0.0.1:0");
        options.ThrowawayHostKey = true;
        options.Log = new StringWriter();

        await using (await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken))
        {
        }

        Assert.DoesNotContain("forwarding", options.Log.ToString()!);
    }

    [TestMethod]
    public async Task StartAsync_DestinationsWithoutTheSwitch_ThrowsWithTheExitCodeAndTextSurlWrites()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("sftp://127.0.0.1:0");
        options.TcpForwardingDestinations = ["db.test:5432"];
        var expected = CommandLineParser.Parse(["sftp://127.0.0.1:0", "--tcp-forwarding-destination", "db.test:5432"]).Failure!;

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(expected.ExitCode, exception.ExitCode);
        Assert.AreEqual(expected.Message, exception.Lines[0]);
    }
}
