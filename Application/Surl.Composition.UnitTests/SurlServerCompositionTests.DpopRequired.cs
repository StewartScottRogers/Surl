using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--dpop-required</c> reaching the composed HTTP server and HTTP/3 server through their one shared requirement (ADR-0223,
/// BL-2741), over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string BearerRequest = "GET / HTTP/1.1\r\nHost: x\r\nAuthorization: Bearer t0ken\r\nConnection: close\r\n\r\n";

    [TestMethod]
    public async Task ComposeAsync_HttpWithDpopRequired_RefusesABearerTokenAndOffersTheDpopScheme()
    {
        var reply = await ReplyToOneAuthenticatedHttpRequestAsync(BearerRequest, "--dpop-required");

        StringAssert.StartsWith(reply, "HTTP/1.1 401 ");
        StringAssert.Contains(reply, "WWW-Authenticate: DPoP error=\"invalid_token\", algs=\"ES256 PS256 RS256\"");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithoutDpopRequired_TakesABearerTokenAsBefore()
    {
        var reply = await ReplyToOneAuthenticatedHttpRequestAsync(BearerRequest);

        Assert.DoesNotContain("HTTP/1.1 401 ", reply);
        Assert.DoesNotContain("DPoP", reply);
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithDpopRequired_OffersTheDpopSchemeToAClientWithNoCredentials()
    {
        var fields = await ReplyFieldsToOneAuthenticatedHttp3RequestAsync("--dpop-required");

        CollectionAssert.Contains(fields, ":status: 401");
        Assert.IsTrue(fields.Any(field => field.StartsWith("www-authenticate: DPoP algs=", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithoutDpopRequired_OffersNoDpopScheme()
    {
        var fields = await ReplyFieldsToOneAuthenticatedHttp3RequestAsync();

        Assert.IsFalse(fields.Any(field => field.Contains("DPoP", StringComparison.Ordinal)));
    }

    private async Task<string> ReplyToOneAuthenticatedHttpRequestAsync(string request, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--user", ":t0ken", "http://127.0.0.1:0/"]),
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

    private async Task<List<string>> ReplyFieldsToOneAuthenticatedHttp3RequestAsync(params string[] options)
    {
        using var client = new CompositionHttp3QuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var seams = new StartTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--user", ":t0ken", "--self-signed", "--http3", "https://127.0.0.1:0"]),
            seams.Seams,
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        await client.GetAsync("/", patience.Token);
        var fields = await client.ResponseFieldsAsync(patience.Token);
        await stop.CancelAsync();
        await serve;

        return [.. fields.Where(field => field.Name != "date").Select(field => $"{field.Name}: {field.Value}")];
    }
}
