using System.IO.Pipes;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2839: SurlServerOptions.NamedPipe is --named-pipe and SurlServer.BoundNamedPipe says where to connect (ADR-0217, decisions 5 and 7).
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task BoundNamedPipe_AListenerOnAPipe_IsThePipesFullNameAndBoundUrlsKeepsTheListenUrl()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.NamedPipe = "surl-test";
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        Assert.AreEqual(@"\\.\pipe\surl-test", server.BoundNamedPipe);
        Assert.AreEqual("http://localhost/", server.BoundUrl.ToString());
    }

    [TestMethod]
    public async Task BoundNamedPipe_NoPipe_IsNull()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);

        Assert.IsNull(server.BoundNamedPipe);
    }

    [TestMethod]
    public async Task StartAsync_NamedPipeWithAUnixSocket_IsRefusedAsSurlRefusesIt()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.NamedPipe = "surl-test";
        options.AdditionalArguments.Add("--unix-socket");
        options.AdditionalArguments.Add("surl.sock");
        var seams = new ApiTestSeams();

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, refusal.ExitCode);
        Assert.Contains("option --named-pipe: cannot be used with --unix-socket", refusal.Lines[0]);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task StartAsync_NamedPipeOffWindows_FailsWithTheBindFailure()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.NamedPipe = "*";

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.BindFailed, refusal.ExitCode);
        Assert.AreEqual("(45) Windows named pipes exist only on Windows", refusal.Lines[0]);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task BoundNamedPipe_AChosenNameOnWindows_AnswersHttpToANamedPipeClient()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.NamedPipe = "*";
        options.RecordExchanges = true;
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);
        var pipePath = server.BoundNamedPipe;

        Assert.IsNotNull(pipePath);
        Assert.StartsWith(@"\\.\pipe\surl-", pipePath);
        await using var client = new NamedPipeClientStream(".", pipePath[@"\\.\pipe\".Length..], PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(10_000, TestContext.CancellationToken);
        var request = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n");
        await client.WriteAsync(request, TestContext.CancellationToken);
        var buffer = new byte[12];
        await client.ReadExactlyAsync(buffer, TestContext.CancellationToken);

        Assert.AreEqual("HTTP/1.1 ", Encoding.ASCII.GetString(buffer, 0, 9));
        var exchange = await server.WaitForExchangeAsync(new SurlEventQuery(), TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        Assert.IsInstanceOfType<NamedPipePeer>(exchange.Client);
        Assert.AreEqual("npipe:" + pipePath[@"\\.\pipe\".Length..], exchange.Client.ToString());
    }
}
