using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--webdav</c> reaching the composed HTTP server and HTTP/3 server through their one shared answerer (ADR-0213, BL-2653),
/// over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string PropfindDepthZero = "PROPFIND / HTTP/1.1\r\nHost: x\r\nDepth: 0\r\nConnection: close\r\n\r\n";

    [TestMethod]
    public async Task ComposeAsync_HttpWithWebDav_AnswersPropfindWithAMultiStatus()
    {
        var reply = await ReplyToOneHttpRequestAsync(PropfindDepthZero, "--webdav");

        StringAssert.StartsWith(reply, "HTTP/1.1 207 ");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithoutWebDav_AnswersPropfindNotImplemented()
    {
        var reply = await ReplyToOneHttpRequestAsync(PropfindDepthZero);

        StringAssert.StartsWith(reply, "HTTP/1.1 501 ");
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithWebDav_AnswersPropfindWithoutADepthAsTheFiniteDepthRefusal()
    {
        var fields = await ReplyFieldsToOneHttp3RequestAsync("PROPFIND", "--webdav");

        CollectionAssert.Contains(fields, ":status: 403");
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithoutWebDav_AnswersPropfindNotImplemented()
    {
        var fields = await ReplyFieldsToOneHttp3RequestAsync("PROPFIND");

        CollectionAssert.Contains(fields, ":status: 501");
    }

    [TestMethod]
    public async Task ServeAsync_WebDavWithoutListDirectories_WritesTheListingWarningToTheLog()
    {
        var log = await StartAndReadLogAsync("--webdav");

        StringAssert.Contains(log, WebDavComposition.ListingWarning);
    }

    [TestMethod]
    public async Task ServeAsync_WebDavWithListDirectories_WritesNoListingWarning()
    {
        var log = await StartAndReadLogAsync("--webdav", "--list-directories");

        Assert.DoesNotContain("--webdav lists folders", log);
    }

    private async Task<string> StartAndReadLogAsync(params string[] options)
    {
        var seams = new StartTestSeams(new FakeListenerFactory());
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]), seams.Seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        await stop.CancelAsync();

        await serving.ServeAsync(StartTestSeams.Outputs(log), stop.Token);

        return log.ToString();
    }

    private async Task<string> ReplyToOneHttpRequestAsync(string request, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]),
            seams.Seams with { TimeProvider = new SteppingTimeProvider() },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return Encoding.ASCII.GetString(connection.WrittenBytes);
    }

    private async Task<List<string>> ReplyFieldsToOneHttp3RequestAsync(string method, params string[] options)
    {
        using var client = new CompositionHttp3QuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var seams = new StartTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "--self-signed", "--http3", "https://127.0.0.1:0"]),
            seams.Seams,
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        await client.GetAsync("/", patience.Token, method);
        var fields = await client.ResponseFieldsAsync(patience.Token);
        await stop.CancelAsync();
        await serve;

        return [.. fields.Where(field => field.Name != "date").Select(field => $"{field.Name}: {field.Value}")];
    }
}
