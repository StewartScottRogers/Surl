using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2539: a test scripts HTTP answers through the generic store operations of the routes store (ADR-0201).
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task RunStoreOperationAsync_AddRoute_MakesAPostAnswer201AndReadRequestsGivesTheBodyBack()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(AnonymousHookOptions(), seams.Host, TestContext.CancellationToken);
        var token = TestContext.CancellationToken;
        await server.RunStoreOperationAsync(
            new StoreName("routes"),
            "add_route",
            StoreArguments(
                ("method", StoreArgumentValue.Text("POST")),
                ("path", StoreArgumentValue.Text("/orders")),
                ("status", StoreArgumentValue.Integer(201)),
                ("body", StoreArgumentValue.Text("{\"id\":1}")),
                ("content_type", StoreArgumentValue.Text("application/json"))),
            token);

        var reply = await ServeAsync(
            seams, "http", "POST /orders HTTP/1.1\r\nHost: x\r\nContent-Length: 5\r\nConnection: close\r\n\r\nhello");
        var read = await server.RunStoreOperationAsync(new StoreName("routes"), "read_requests", StoreArguments(), token);

        StringAssert.StartsWith(reply, "HTTP/1.1 201 Created\r\n");
        StringAssert.EndsWith(reply, "{\"id\":1}");
        var request = read.Json.GetProperty("requests")[0];
        Assert.AreEqual("hello", request.GetProperty("body").GetString());
        Assert.AreEqual("r1", request.GetProperty("route").GetString());
    }

    [TestMethod]
    public async Task ResetAsync_AfterAddRoute_AnswersAsEverAgain()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(HookOptions(), seams.Host, TestContext.CancellationToken);
        await server.RunStoreOperationAsync(
            new StoreName("routes"),
            "add_route",
            StoreArguments(("method", StoreArgumentValue.Text("GET")), ("path", StoreArgumentValue.Text("/hello.txt")), ("status", StoreArgumentValue.Integer(418))),
            TestContext.CancellationToken);
        var scripted = await ServeAsync(seams, "http", HttpGet("/hello.txt", null));

        await server.ResetAsync(TestContext.CancellationToken);
        var after = await ServeAsync(seams, "http", HttpGet("/hello.txt", null));

        StringAssert.StartsWith(scripted, "HTTP/1.1 418 I'm a Teapot\r\n");
        StringAssert.StartsWith(after, "HTTP/1.1 200 OK\r\n");
    }

    [TestMethod]
    public async Task RunStoreOperationAsync_ARouteTheStoreCannotHold_ThrowsSurlStoreOperationRefusedException()
    {
        await using var server = await SurlServer.StartAsync(HookOptions(), new ApiTestSeams().Host, TestContext.CancellationToken);

        var refused = await Assert.ThrowsAsync<SurlStoreOperationRefusedException>(() => server.RunStoreOperationAsync(
            new StoreName("routes"),
            "add_route",
            StoreArguments(("method", StoreArgumentValue.Text("GET")), ("path", StoreArgumentValue.Text("/x")), ("status", StoreArgumentValue.Integer(99))),
            TestContext.CancellationToken));

        Assert.AreEqual("The status must be 200 to 599. (Parameter 'status')", refused.Refusal);
    }

    [TestMethod]
    public async Task SeedOption_AddRoute_ScriptsTheAnswerFromStart()
    {
        var seams = new ApiTestSeams();
        var options = AnonymousHookOptions();
        options.AdditionalArguments.Add("--seed");
        options.AdditionalArguments.Add("routes:add_route;method=DELETE;path=/orders/*;status=204");
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = await ServeAsync(seams, "http", "DELETE /orders/7 HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");

        StringAssert.StartsWith(reply, "HTTP/1.1 204 No Content\r\n");
        Assert.IsFalse(Encoding.ASCII.GetBytes(reply).AsSpan().IndexOf("Content-Length"u8) >= 0);
    }

    [TestMethod]
    public async Task SeedOption_AddRouteWithBodyBase64_AnswersTheDecodedBytes()
    {
        var seams = new ApiTestSeams();
        var options = AnonymousHookOptions();
        options.AdditionalArguments.Add("--seed");
        options.AdditionalArguments.Add("routes:add_route;method=POST;path=/x;body_base64=AAEC/w==");
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = await ServeBytesAsync(seams, "http", Encoding.ASCII.GetBytes("POST /x HTTP/1.1\r\nHost: x\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));

        StringAssert.Contains(Encoding.ASCII.GetString(reply), "Content-Type: application/octet-stream");
        Assert.IsTrue(reply.AsSpan().EndsWith(new byte[] { 0, 1, 2, 255 }));
    }

    [TestMethod]
    public async Task SeedOption_AddRouteWithInterim_SendsTheInterimHeadsBeforeTheAnswer()
    {
        var seams = new ApiTestSeams();
        var options = AnonymousHookOptions();
        options.AdditionalArguments.Add("--seed");
        options.AdditionalArguments.Add("routes:add_route;method=GET;path=/p;status=200;interim=103%0ALink: </s.css>%3B rel%3Dpreload%0A%0A104%0AUpload-Draft-Interop-Version: 6");
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = await ServeAsync(seams, "http", "GET /p HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");

        StringAssert.StartsWith(reply, "HTTP/1.1 103 Early Hints\r\nLink: </s.css>; rel=preload\r\n\r\nHTTP/1.1 104 Upload Resumption Supported\r\nUpload-Draft-Interop-Version: 6\r\n\r\nHTTP/1.1 200 OK\r\n");
    }

    // Scripted answers sit behind the login like every answer: without an account the test lets anonymous clients in.
    private static SurlServerOptions AnonymousHookOptions()
    {
        var options = HookOptions();
        options.AllowAnonymous = true;
        return options;
    }
}
