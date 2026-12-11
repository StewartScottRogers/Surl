using System.Net;
using System.Text;
using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.McpServer;

/// <summary>
/// What an MCP client may learn (NFR-019, ADR-0207 layer 2): behind a refused login, a file that is not there, a
/// content store that fails with a planted path, user name and message, and a message past the limit, no byte the
/// client receives holds a planted value. The one number a build changes, <c>serverInfo.version</c>, is exempt
/// (ADR-0006 Amendment 9 decision 3) and these tests hand the server a fixed one, so the planted version string is
/// never the server's own.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string FailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    private const string ReadCall = """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"read_file","arguments":{"path":"a.txt"}}}""";
    private const string ListCall = """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"list_directory","arguments":{"path":""}}}""";

    private static readonly string PlantedBearerLogin =
        "Authorization: Bearer " + PlantedPeerSecrets.UserName;

    private static void AssertNothingPlanted(string response) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(Encoding.UTF8.GetBytes(response)), "A planted value reached the client: " + response);

    [TestMethod]
    public async Task PostAsync_WrongTokenNamingAUser_SendsNoPlantedValue()
    {
        var harness = new McpHttpHarness();

        var response = await harness.SendAsync("POST", "/mcp", McpHttpHarness.InitializeMessage, PlantedBearerLogin, McpHttpHarness.AcceptField, McpHttpHarness.JsonField);

        AssertNothingPlanted(response);
        Assert.StartsWith("HTTP/1.1 401", response);
    }

    [TestMethod]
    public async Task PostAsync_ToolCallsNamingFilesThatAreNotThere_SendNoPlantedValueAndNoServedPath()
    {
        var harness = new McpHttpHarness();
        var sessionId = await harness.InitializeAsync();

        var read = await harness.PostAsync(ReadCall, $"Mcp-Session-Id: {sessionId}");
        var list = await harness.PostAsync(ListCall.Replace("\"path\":\"\"", "\"path\":\"nowhere\"", StringComparison.Ordinal), $"Mcp-Session-Id: {sessionId}");

        AssertNothingPlanted(read + list);
        Assert.DoesNotContain(InMemoryContentFileSystem.RootPath, read + list);
    }

    [TestMethod]
    public async Task PostAsync_UnknownToolAndUnknownMethod_SendNoPlantedValue()
    {
        var harness = new McpHttpHarness();
        var sessionId = await harness.InitializeAsync();

        var tool = await harness.PostAsync(ReadCall.Replace("read_file", "no_such_tool", StringComparison.Ordinal), $"Mcp-Session-Id: {sessionId}");
        var method = await harness.PostAsync("""{"jsonrpc":"2.0","id":3,"method":"no/such"}""", $"Mcp-Session-Id: {sessionId}");

        AssertNothingPlanted(tool + method);
    }

    [TestMethod]
    public async Task PostAsync_StoreFailingWithPlantedPathUserAndMessage_SendsNoPlantedValue()
    {
        var failure = new IOException(FailureText);
        var root = InMemoryContentFileSystem.RootPath;
        var store = new ContentStore(root, new UnitTestThrowingContentFileSystem(root, failure), new ContentExposureOptions());
        var server = new McpProtocolServer(store, new UnitTestBearerAuthenticationPolicy(false), "1.2.3", new FixedTimeProvider(McpHttpHarness.Now), new CountingRandomNumberGenerator(), null);
        var sessionId = McpHttpHarness.FieldOf(await ServeAsync(server, McpHttpHarness.InitializeMessage), "Mcp-Session-Id")!;

        var read = await ServeAsync(server, ReadCall, $"Mcp-Session-Id: {sessionId}");
        var list = await ServeAsync(server, ListCall, $"Mcp-Session-Id: {sessionId}");

        AssertNothingPlanted(read + list);
    }

    [TestMethod]
    public async Task PostAsync_MessagePastTheMessageLimit_SendsNoPlantedValue()
    {
        var harness = new McpHttpHarness { Limits = ExchangeLimits.Default with { MaxMessageBytes = 10 } };

        var response = await harness.PostAsync(McpHttpHarness.InitializeMessage);

        AssertNothingPlanted(response);
        Assert.StartsWith("HTTP/1.1 413", response);
    }

    private static async Task<string> ServeAsync(McpProtocolServer server, string message, params string[] extraFields)
    {
        string[] fields = [McpHttpHarness.BearerField, McpHttpHarness.AcceptField, McpHttpHarness.JsonField, .. extraFields];
        var request = $"POST /mcp HTTP/1.1\r\nHost: {McpHttpHarness.Host}\r\n{string.Concat(fields.Select(field => field + "\r\n"))}Content-Length: {Encoding.UTF8.GetByteCount(message)}\r\nConnection: close\r\n\r\n{message}";
        var connection = new InMemoryConnection([Encoding.UTF8.GetBytes(request)]);
        var context = new ExchangeContext(
            1,
            new ListenUrl("mcp", "127.0.0.1", 8080).WithBoundPort(8080),
            new IPEndPoint(IPAddress.Loopback, 8080),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            new FixedTimeProvider(McpHttpHarness.Now),
            CancellationToken.None);

        await server.ServeAsync(connection, context);

        return Encoding.UTF8.GetString(connection.WrittenBytes);
    }
}
