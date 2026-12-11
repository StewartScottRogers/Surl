using System.Text;

namespace Surl.McpServing;

// BL-2531: a tool or resource handler that throws is answered -32603 on the wire and named on the host's failure report.
[TestClass]
public sealed class McpHandlerFailureReportTests
{
    private const string Initialize =
        """{"jsonrpc":"2.0","id":0,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{}}}""";

    [TestMethod]
    public async Task AnswerCall_HandlerThrows_ReportsMethodToolNameExceptionTypeAndMessage()
    {
        List<string> reports = [];
        McpServerRegistry registry = new();
        registry.AddTool(new McpTool("start_server", null, "d", """{"type":"object"}""", (_, _) => throw new InvalidOperationException("the port is gone")));
        McpRequestDispatcher dispatcher = await InitializedAsync(registry, reports.Add);

        string response = await AnswerAsync(dispatcher, """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"start_server"}}""");

        Assert.AreEqual("""{"jsonrpc":"2.0","id":5,"error":{"code":-32603,"message":"Internal error"}}""", response);
        CollectionAssert.AreEqual(
            new[] { "tools/call start_server failed: System.InvalidOperationException: the port is gone" }, reports);
    }

    [TestMethod]
    public async Task AnswerRead_ProviderThrows_ReportsMethodUriExceptionTypeAndMessage()
    {
        List<string> reports = [];
        McpServerRegistry registry = new();
        registry.AddResources(new UnitTestResourceProvider(new McpResource("surl://a", "a", null, "d", "text/plain"))
        {
            ReadText = (_, _) => throw new IOException("disk gone"),
        });
        McpRequestDispatcher dispatcher = await InitializedAsync(registry, reports.Add);

        string response = await AnswerAsync(dispatcher, """{"jsonrpc":"2.0","id":7,"method":"resources/read","params":{"uri":"surl://a"}}""");

        Assert.AreEqual("""{"jsonrpc":"2.0","id":7,"error":{"code":-32603,"message":"Internal error"}}""", response);
        CollectionAssert.AreEqual(new[] { "resources/read surl://a failed: System.IO.IOException: disk gone" }, reports);
    }

    [TestMethod]
    public async Task AnswerCall_HandlerThrowsWithNoReporter_StillAnswersInternalError()
    {
        McpServerRegistry registry = new();
        registry.AddTool(new McpTool("t", null, "d", """{"type":"object"}""", (_, _) => throw new InvalidOperationException("x")));
        McpRequestDispatcher dispatcher = await InitializedAsync(registry, null);

        string response = await AnswerAsync(dispatcher, """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"t"}}""");

        StringAssert.Contains(response, "-32603");
    }

    [TestMethod]
    public async Task AnswerCall_HandlerFailsWithAToolFailure_ReportsItToTheHostAndNotToTheClient()
    {
        List<string> reports = [];
        McpServerRegistry registry = new();
        registry.AddTool(new McpTool("t", null, "d", """{"type":"object"}""", (_, _) => throw new McpToolFailureException("no")));
        McpRequestDispatcher dispatcher = await InitializedAsync(registry, reports.Add);

        await AnswerAsync(dispatcher, """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"t"}}""");

        CollectionAssert.AreEqual(new[] { "tools/call t failed: Surl.McpServing.McpToolFailureException: no" }, reports);
    }

    private static async Task<McpRequestDispatcher> InitializedAsync(McpServerRegistry registry, Action<string>? reportHandlerFailure)
    {
        McpRequestDispatcher dispatcher = new(registry, new McpSessionOptions(new McpServerInfo("s", null, "1"), reportHandlerFailure: reportHandlerFailure));
        await AnswerAsync(dispatcher, Initialize);
        return dispatcher;
    }

    private static async Task<string> AnswerAsync(McpRequestDispatcher dispatcher, string message) =>
        Encoding.UTF8.GetString((await dispatcher.AnswerAsync(Encoding.UTF8.GetBytes(message), CancellationToken.None))!);
}
