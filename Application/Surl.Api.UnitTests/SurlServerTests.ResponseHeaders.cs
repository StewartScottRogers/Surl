using System.Text;
using Surl.Cli;

namespace Surl.Api;

// BL-2619: SurlServerOptions.ResponseHeaders is --add-header, once per item (ADR-0209).
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task StartAsync_HttpWithAResponseHeader_AnswersGetWithThatField()
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            "GET /a.txt HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n"));
        var seams = new ApiTestSeams(new FakeListenerFactory { ConnectionToAccept = connection });
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        options.Files["a.txt"] = "hello"u8.ToArray();
        options.ResponseHeaders.Add("*=Repr-Digest: sha-256=:AAAA:");

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        var reply = Encoding.ASCII.GetString(connection.WrittenToClient);
        StringAssert.StartsWith(reply, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(reply, "Repr-Digest: sha-256=:AAAA:\r\n");
    }

    [TestMethod]
    public async Task StartAsync_ABadResponseHeader_ThrowsWithTheExitCodeAndTextSurlWritesForAddHeader()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.ResponseHeaders.Add("nocolon");
        var expected = CommandLineParser.Parse([Http, "--add-header", "nocolon"]).Failure!;

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(expected.ExitCode, exception.ExitCode);
        Assert.AreEqual(expected.Message, exception.Lines[0]);
    }
}
