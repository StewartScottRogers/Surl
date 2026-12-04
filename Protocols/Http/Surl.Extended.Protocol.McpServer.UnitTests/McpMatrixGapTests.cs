using System.Text;
using Surl.McpServing;
using static Surl.Extended.Protocol.McpServer.McpHttpHarness;

namespace Surl.Extended.Protocol.McpServer;

// The rows of Documentation/Conformance/Extended/McpServer.md that BL-2388 closes: MCP:Base-7, Base-8, Errors-2,
// Tools-11 (HTTP half), Surl-Http-5, Surl-Limits-2 and Surl-Auth-1. Messages are written from MCP 2025-06-18 and
// ADR-0111 decisions 4.2 and 7.3.
[TestClass]
public sealed class McpMatrixGapTests
{
    private const string Ping = """{"jsonrpc":"2.0","id":2,"method":"ping"}""";

    private static string Challenge => "Bearer resource_metadata=\"http://127.0.0.1:8080/.well-known/oauth-protected-resource/mcp\"";

    [TestMethod]
    public async Task ServeAsync_FullSession_WritesOnlyResponses()
    {
        McpHttpHarness harness = new();
        string initialized = await harness.PostAsync(InitializeMessage);
        string sessionId = FieldOf(initialized, "Mcp-Session-Id")!;
        string[] session = [$"Mcp-Session-Id: {sessionId}", "MCP-Protocol-Version: 2025-06-18"];

        string notified = await harness.PostAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""", session);
        string listed = await harness.PostAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""", session);
        string called = await harness.PostAsync("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"echo","arguments":{"text":"hi"}}}""", session);

        Assert.AreEqual(string.Empty, BodyOf(notified));
        foreach (string answer in new[] { initialized, listed, called })
        {
            string body = BodyOf(answer);
            Assert.DoesNotContain("\"method\"", body);
            Assert.Contains("\"result\"", body);
        }
    }

    [TestMethod]
    public async Task ServeAsync_FullSessionOverStdio_WritesOnlyResponses()
    {
        McpHttpHarness harness = new();
        using MemoryStream input = new(Encoding.UTF8.GetBytes(
            InitializeMessage + "\n"
            + """{"jsonrpc":"2.0","method":"notifications/initialized"}""" + "\n"
            + """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""" + "\n"
            + """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"echo","arguments":{"text":"hi"}}}""" + "\n"));
        using MemoryStream output = new();

        await McpStdioSession.RunAsync(input, output, harness.Store, "1.2.3", McpSessionOptions.DefaultMaximumMessageBytes, CancellationToken.None);

        string[] lines = Encoding.UTF8.GetString(output.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(3, lines);
        foreach (string line in lines)
        {
            Assert.DoesNotContain("\"method\"", line);
            Assert.Contains("\"result\"", line);
        }
    }

    [TestMethod]
    [DataRow("resources/read", """{"uri":"file:///a.txt"}""")]
    [DataRow("resources/list", "{}")]
    [DataRow("resources/templates/list", "{}")]
    [DataRow("resources/subscribe", """{"uri":"file:///a.txt"}""")]
    public async Task ServeAsync_ResourceRequest_IsMethodNotFoundAndNeverMinus32002(string method, string parameters)
    {
        McpHttpHarness harness = new();
        string sessionId = await harness.InitializeAsync();

        string response = await harness.PostAsync($$"""{"jsonrpc":"2.0","id":2,"method":"{{method}}","params":{{parameters}}}""", $"Mcp-Session-Id: {sessionId}");

        Assert.Contains("\"code\":-32601", BodyOf(response));
        Assert.DoesNotContain("-32002", BodyOf(response));
    }

    [TestMethod]
    public async Task ServeAsync_UnknownPathWithForeignOriginNoTokenAndWrongMethod_Gets404()
    {
        McpHttpHarness harness = new();

        string response = await harness.SendAsync("GET", "/other", null, "Origin: http://evil.example");

        Assert.AreEqual(EmptyAnswer("404 Not Found"), response);
    }

    [TestMethod]
    public async Task ServeAsync_ForeignOriginWithoutAToken_Gets403Not401()
    {
        McpHttpHarness harness = new();

        string response = await harness.SendAsync("POST", "/mcp", InitializeMessage, "Origin: http://evil.example", AcceptField, JsonField);

        Assert.AreEqual(EmptyAnswer("403 Forbidden"), response);
    }

    [TestMethod]
    public async Task ServeAsync_UnauthorizedWrongMethod_Gets401Not405()
    {
        McpHttpHarness harness = new();

        string response = await harness.SendAsync("GET", "/mcp", null);

        Assert.AreEqual(EmptyAnswer("401 Unauthorized", $"WWW-Authenticate: {Challenge}\r\n"), response);
    }

    [TestMethod]
    public async Task ServeAsync_WrongMethodWithoutAcceptOrContentType_Gets405Not406()
    {
        McpHttpHarness harness = new();

        string response = await harness.SendAsync("PUT", "/mcp", InitializeMessage, BearerField);

        Assert.AreEqual(EmptyAnswer("405 Method Not Allowed", "Allow: POST, DELETE\r\n"), response);
    }

    [TestMethod]
    public async Task ServeAsync_NoAcceptAndNoContentType_Gets406Not415()
    {
        McpHttpHarness harness = new();

        string response = await harness.SendAsync("POST", "/mcp", InitializeMessage, BearerField);

        Assert.AreEqual("HTTP/1.1 406 Not Acceptable", StatusLineOf(response));
    }

    [TestMethod]
    public async Task ServeAsync_WrongContentTypeAndNotJsonBody_Gets415NotAParseError()
    {
        McpHttpHarness harness = new();

        string response = await harness.SendAsync("POST", "/mcp", "not json", BearerField, AcceptField, "Content-Type: text/plain");

        Assert.AreEqual("HTTP/1.1 415 Unsupported Media Type", StatusLineOf(response));
    }

    [TestMethod]
    public async Task ServeAsync_NotJsonBodyWithAnUnknownSession_Gets400ParseErrorNot404()
    {
        McpHttpHarness harness = new();

        string response = await harness.PostAsync("not json", "Mcp-Session-Id: gone");

        Assert.AreEqual("HTTP/1.1 400 Bad Request", StatusLineOf(response));
        Assert.Contains("-32700", BodyOf(response));
    }

    [TestMethod]
    public async Task ServeAsync_BodyPastTheLimitWithoutASession_Gets413Not400()
    {
        McpHttpHarness harness = new();
        await harness.InitializeAsync();
        string body = new('x', McpSessionOptions.DefaultMaximumMessageBytes + 1);

        string response = await harness.PostAsync(body);

        Assert.AreEqual("HTTP/1.1 413 Content Too Large", StatusLineOf(response));
    }

    [TestMethod]
    public async Task ServeAsync_BadTokenUnderAllowAnonymous_Gets401InvalidTokenNotServedAsAnonymous()
    {
        McpHttpHarness harness = new(allowsAnonymous: true);

        string response = await harness.SendAsync("POST", "/mcp", InitializeMessage, "Authorization: Bearer wrong", AcceptField, JsonField);

        Assert.AreEqual(EmptyAnswer("401 Unauthorized", $"WWW-Authenticate: {Challenge}, error=\"invalid_token\"\r\n"), response);
    }

    [TestMethod]
    public async Task ServeAsync_MetaInPingParams_IsIgnored()
    {
        McpHttpHarness harness = new();
        string sessionId = await harness.InitializeAsync();

        string response = await harness.PostAsync("""{"jsonrpc":"2.0","id":2,"method":"ping","params":{"_meta":{"progressToken":"t","other":1}}}""", $"Mcp-Session-Id: {sessionId}");

        Assert.AreEqual(BodyAnswer("200 OK", "application/json", """{"jsonrpc":"2.0","id":2,"result":{}}"""), response);
    }

    [TestMethod]
    public async Task ServeAsync_MetaInToolsCallParams_IsIgnored()
    {
        McpHttpHarness harness = new();
        string sessionId = await harness.InitializeAsync();

        string response = await harness.PostAsync(
            """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"_meta":{"progressToken":7},"name":"echo","arguments":{"text":"hi"}}}""", $"Mcp-Session-Id: {sessionId}");

        Assert.AreEqual(
            EventStreamAnswer("data: {\"jsonrpc\":\"2.0\",\"id\":2,\"result\":{\"content\":[{\"type\":\"text\",\"text\":\"hi\"}],\"isError\":false}}\n\n"),
            response);
    }

    [TestMethod]
    public async Task AnswerRequestAsync_SeventeenRequests_RunsSixteenAndTheSeventeenthWaitsForASlot()
    {
        SlowToolSession slow = await SlowToolSession.OpenAsync();
        List<Task<byte[]?>> running = [];
        for (int id = 1; id <= McpHttpSession.MaximumConcurrentRequests; id++)
        {
            running.Add(slow.CallAsync(id));
        }

        await slow.WaitForStartsAsync(McpHttpSession.MaximumConcurrentRequests);
        Task<byte[]?> seventeenth = slow.CallAsync(McpHttpSession.MaximumConcurrentRequests + 1);
        Assert.AreEqual(McpHttpSession.MaximumConcurrentRequests, slow.Started);
        Assert.IsFalse(seventeenth.IsCompleted);

        slow.Release();
        await slow.WaitForStartsAsync(1);

        Assert.AreEqual(McpHttpSession.MaximumConcurrentRequests + 1, slow.Started);
        Assert.IsNotNull(await seventeenth);
        foreach (Task<byte[]?> call in running)
        {
            Assert.IsNotNull(await call);
        }
    }

    // A session whose one tool, "slow", starts, tells the test it has, and returns once the test releases every call.
    private sealed class SlowToolSession
    {
        private McpHttpSession? _session;

        private readonly SemaphoreSlim _starts = new(0);

        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _started;

        

        public int Started => Volatile.Read(ref _started);

        public static async Task<SlowToolSession> OpenAsync()
        {
            McpServerRegistry registry = new();
            SlowToolSession self = new();
            registry.AddTool(new McpTool(
                "slow", "Slow", "Runs until released.", """{"type":"object"}""",
                async (_, _) =>
                {
                    Interlocked.Increment(ref self._started);
                    self._starts.Release();
                    await self._release.Task;
                    return McpToolResult.FromText("done");
                }));
            McpServerSession core = new(registry, McpServerSession.CreateOptions("1.0", McpSessionOptions.DefaultMaximumMessageBytes));
            await core.AnswerAsync(Encoding.UTF8.GetBytes(InitializeMessage), CancellationToken.None);
            self._session = new McpHttpSession("id", null, core, Now);
            return self;
        }

        public Task<byte[]?> CallAsync(int id)
        {
            byte[] bytes = Encoding.UTF8.GetBytes($$$$"""{"jsonrpc":"2.0","id":{{{{id}}}},"method":"tools/call","params":{"name":"slow","arguments":{}}}""");
            return _session!.AnswerRequestAsync((JsonRpcRequest)JsonRpcMessageParser.Parse(bytes), bytes, CancellationToken.None);
        }

        public async Task WaitForStartsAsync(int count)
        {
            for (int start = 0; start < count; start++)
            {
                await _starts.WaitAsync();
            }
        }

        public void Release() => _release.TrySetResult();
    }
}
