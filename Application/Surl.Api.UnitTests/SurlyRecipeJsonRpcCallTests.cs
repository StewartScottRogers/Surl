using System.Net;
using System.Text;

namespace Surl.Api;

/// <summary>
/// BL-2897: the Surly book's <c>jsonrpc-call-a-method-in-csharp</c> recipe posts a JSON-RPC 2.0 batch to <c>/rpc</c> and
/// reads back the batch answer, last call first. Here the stand-in is <see cref="SurlServer"/> on port 0 with scripted
/// routes in <see cref="SurlServerOptions.Seeds"/> and no <c>HttpListener</c>. Expected bytes come from JSON-RPC 2.0 and
/// from what the test seeds. Loopback only, so these are fast tests.
/// </summary>
[TestClass]
public sealed class SurlyRecipeJsonRpcCallTests
{
    private const string BatchRequest =
        """[{"jsonrpc":"2.0","method":"sum","params":[1,2,4],"id":1},{"jsonrpc":"2.0","method":"log","params":["hello"]},{"jsonrpc":"2.0","method":"subtract","params":[42,23],"id":2},{"jsonrpc":"2.0","method":"nope","id":3}]""";

    private const string BatchAnswer =
        """[{"jsonrpc":"2.0","error":{"code":-32601,"message":"Method not found"},"id":3},{"jsonrpc":"2.0","result":19,"id":2},{"jsonrpc":"2.0","result":7,"id":1}]""";

    private const string SingleRequest = """{"jsonrpc":"2.0","method":"subtract","params":[42,23],"id":1}""";
    private const string SingleAnswer = """{"jsonrpc":"2.0","result":19,"id":1}""";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task PostABatchToTheSeededRoute_AnswersTheSeededBodyWithItsStatusAndContentType()
    {
        await using var server = await StartAsync();

        using var response = await PostAsync(server, "/rpc", BatchRequest);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual(BatchAnswer, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task PostASingleCallToItsSeededRoute_AnswersItsSeededBody()
    {
        await using var server = await StartAsync();

        using var response = await PostAsync(server, "/rpc-single", SingleRequest);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(SingleAnswer, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task TheRecordedExchange_ShowsThePostTheRecipeSentAndTheBodyAnswered()
    {
        await using var server = await StartAsync();
        using var response = await PostAsync(server, "/rpc", BatchRequest);
        _ = await response.Content.ReadAsStringAsync(TestContext.CancellationToken);

        var exchange = await server.WaitForExchangeAsync(
            new SurlEventQuery { Scheme = "http" }, TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        var received = Encoding.UTF8.GetString(exchange.Received);
        StringAssert.StartsWith(received, "POST /rpc HTTP/1.1\r\n");
        StringAssert.Contains(received, "Content-Type: application/json");
        StringAssert.EndsWith(received, BatchRequest);
        StringAssert.EndsWith(Encoding.UTF8.GetString(exchange.Sent), BatchAnswer);
    }

    private async Task<SurlServer> StartAsync()
    {
        var options = new SurlServerOptions { AllowAnonymous = true, RecordExchanges = true };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.Seeds.Add("routes:add_route;method=POST;path=/rpc;status=200;content_type=application/json;body=" + BatchAnswer);
        options.Seeds.Add("routes:add_route;method=POST;path=/rpc-single;status=200;content_type=application/json;body=" + SingleAnswer);
        return await SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private async Task<HttpResponseMessage> PostAsync(SurlServer server, string path, string json)
    {
        using var client = new HttpClient();
        using var content = new StringContent(json, new UTF8Encoding(false), "application/json");
        return await client.PostAsync(new Uri(server.BoundUrl, path), content, TestContext.CancellationToken);
    }
}
