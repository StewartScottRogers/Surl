using System.Text;
using Surl.Cli;

namespace Surl.Api;

// BL-2612: SurlServerOptions.Seeds is --seed, once per item (ADR-0201 amendment 2026-12-11).
public sealed partial class SurlServerTests
{
    private const string GraphQlRouteSeed =
        "routes:add_route;method=POST;path=/graphql;status=200;content_type=application/json;body={\"data\":1}";

    [TestMethod]
    public async Task StartAsync_HttpWithARoutesSeed_AnswersAPostWithTheSeededJsonBody()
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            "POST /graphql HTTP/1.1\r\nHost: x\r\nContent-Type: application/json\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}"));
        var seams = new ApiTestSeams(new FakeListenerFactory { ConnectionToAccept = connection });
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        options.Seeds.Add(GraphQlRouteSeed);

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        var reply = Encoding.ASCII.GetString(connection.WrittenToClient);
        StringAssert.StartsWith(reply, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(reply, "application/json");
        StringAssert.EndsWith(reply, "{\"data\":1}");
    }

    [TestMethod]
    public async Task StartAsync_AMalformedSeed_ThrowsWithTheExitCodeAndTextSurlWritesForSeed()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.Seeds.Add("nocolon");
        var expected = CommandLineParser.Parse([Http, "--seed", "nocolon"]).Failure!;

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(expected.ExitCode, exception.ExitCode);
        Assert.AreEqual(expected.Message, exception.Lines[0]);
        Assert.AreEqual(0, seams.ListenerFactory.OpenListenerCount);
    }
}
