using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Surl.Api;
using Surl.McpServing;

namespace Surl.Mcp;

// BL-3048, ADR-0234 decision 11: start_server's memcached_items and run_store_operation over the memcached items,
// against the memcached server over real loopback sockets on port 0. Expiry is on a clock that stands still.
[TestClass]
public sealed class MemcachedItemsMcpTests
{
    private const string AllowAnonymous = """ "listen_urls": ["memcached://127.0.0.1:0"], "arguments": ["--allow-anonymous"] """;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void InputSchema_DeclaresMemcachedItemsWithTheirBounds()
    {
        using var schema = JsonDocument.Parse(StartServerTool.InputSchema);

        var items = schema.RootElement.GetProperty("properties").GetProperty("memcached_items").GetProperty("items");

        CollectionAssert.AreEqual(
            new[] { "key", "key_base64", "value", "value_base64", "flags", "expire_ms" },
            items.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray());
        Assert.IsFalse(items.GetProperty("additionalProperties").GetBoolean());
        Assert.AreEqual(uint.MaxValue, items.GetProperty("properties").GetProperty("flags").GetProperty("maximum").GetInt64());
        Assert.AreEqual(31536000000, items.GetProperty("properties").GetProperty("expire_ms").GetProperty("maximum").GetInt64());
        StringAssert.Contains(StartServerTool.Description, "memcached_items");
    }

    [TestMethod]
    [Timeout(60000)]
    public async Task StartServer_MemcachedItems_AreReadOverMemcachedAndChangesAreReadBackByTheStoreOperations()
    {
        var token = TestContext.CancellationToken;
        var clock = new ManualTimeProvider();
        var port = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var servers = Servers(clock, port);

        var started = await CallAsync(
            StartServerTool.Create(servers),
            $$"""{ {{AllowAnonymous}}, "memcached_items": [{"key": "k", "value": "hello", "flags": 9, "expire_ms": 60000}, {"key_base64": "cmF3", "value_base64": "Ynl0ZXM="}] }""");
        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", await port.Task.WaitAsync(token), token);
        var seeded = await ExchangeAsync(client.GetStream(), "get k raw\r\n", "END\r\n");
        var stored = await ExchangeAsync(client.GetStream(), "set k 4 0 3\r\nbye\r\n", "\r\n");
        var run = RunStoreOperationTool.Create(servers);
        var changed = await ResultOfAsync(run, """ "operation": "read_item", "arguments": {"key": "aw=="} """);
        await ResultOfAsync(run, """ "operation": "set_item", "arguments": {"key": "aw==", "value": "bmV3", "expiry_milliseconds": 60000} """);
        var listed = await ResultOfAsync(run, """ "operation": "list_items", "arguments": {"pattern": "*"} """);
        var absent = await CallAsync(run, """{"server_id": "s1", "store": "memcached", "operation": "read_item", "arguments": {"key": "bm9uZQ=="}}""");
        await CallAsync(ResetServerTool.Create(servers), """{"server_id": "s1"}""");
        var reset = await ExchangeAsync(client.GetStream(), "get k\r\n", "END\r\n");

        Assert.AreEqual("VALUE k 9 5\r\nhello\r\nVALUE raw 0 5\r\nbytes\r\nEND\r\n", seeded);
        Assert.AreEqual("STORED\r\n", stored);
        Assert.AreEqual("Ynll", changed.GetProperty("value").GetString());
        Assert.AreEqual(4, changed.GetProperty("flags").GetInt32());
        CollectionAssert.AreEqual(
            new[] { "aw==", "cmF3" },
            listed.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("key").GetString()).ToArray());
        Assert.AreEqual(
            ManualTimeProvider.Start.AddMinutes(1).ToString("O"), listed.GetProperty("items")[0].GetProperty("expires_at").GetString());
        Assert.IsTrue(absent.IsError);
        Assert.AreEqual("VALUE k 9 5\r\nhello\r\nEND\r\n", reset);
    }

    [TestMethod]
    [DataRow("""{"value": "v"}""", "memcached_items[0]: give exactly one of key and key_base64")]
    [DataRow("""{"key": "k"}""", "memcached_items[0]: give exactly one of value and value_base64")]
    [DataRow("""{"key": "", "value": "v"}""", "memcached_items[0]: key: a key is 1 to 250 bytes with no space, carriage return or line feed")]
    [DataRow("""{"key": "a b", "value": "v"}""", "memcached_items[0]: key: a key is 1 to 250 bytes with no space, carriage return or line feed")]
    [DataRow("""{"key_base64": "YQ0=", "value": "v"}""", "memcached_items[0]: key_base64: a key is 1 to 250 bytes with no space, carriage return or line feed")]
    public async Task StartServer_ABadMemcachedItem_IsRefusedByItsIndexWithoutShowingItsValue(string item, string refusal)
    {
        await using var servers = Servers(new ManualTimeProvider(), new TaskCompletionSource<int>());

        var started = await CallAsync(StartServerTool.Create(servers), $$"""{ {{AllowAnonymous}}, "memcached_items": [{{item}}] }""");

        Assert.IsTrue(started.IsError);
        Assert.AreEqual(refusal, started.TextContent.Single());
    }

    [TestMethod]
    public async Task StartServer_AMemcachedKeyOrValueTooLong_IsRefused()
    {
        await using var servers = Servers(new ManualTimeProvider(), new TaskCompletionSource<int>());
        var tool = StartServerTool.Create(servers);

        var longKey = await CallAsync(tool, $$"""{ {{AllowAnonymous}}, "memcached_items": [{"key": "{{new string('k', 251)}}", "value": "v"}] }""");
        var longValue = await CallAsync(tool, $$"""{ {{AllowAnonymous}}, "memcached_items": [{"key": "k", "value": "{{new string('v', 1048577)}}"}] }""");

        StringAssert.StartsWith(longKey.TextContent.Single(), "memcached_items[0]: key: a key is 1 to 250 bytes");
        Assert.AreEqual("memcached_items[0]: value: a value holds at most 1048576 bytes", longValue.TextContent.Single());
    }

    [TestMethod]
    public async Task StartServer_AMemcachedItemWithNoMemcachedListenUrl_IsRefusedWithTheStoresWords()
    {
        await using var host = new McpTestHost(areExtensionsTurnedOn: true);

        var started = await CallAsync(
            StartServerTool.Create(host.Servers),
            """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--allow-anonymous"], "memcached_items": [{"key": "k", "value": "v"}]}""");

        Assert.IsTrue(started.IsError);
        Assert.AreEqual("memcached: set_item was refused: This instance holds no memcached items.", started.TextContent.Single());
        Assert.IsEmpty(host.Servers.List());
    }

    private static RunningSurlServers Servers(TimeProvider clock, TaskCompletionSource<int> port) =>
        new(
            new SurlMcpHostSettings(),
            TextWriter.Null,
            clock,
            async (options, cancellationToken) =>
            {
                options.AreExtensionsTurnedOn = true;
                var server = await SurlServer.StartAsync(options, cancellationToken);
                port.TrySetResult(server.BoundUrl.Port);
                return server;
            });

    private Task<McpToolResult> CallAsync(McpTool tool, string argumentsJson) =>
        McpTestHost.CallAsync(tool, argumentsJson, TestContext.CancellationToken);

    private async Task<JsonElement> ResultOfAsync(McpTool run, string operationAndArguments)
    {
        var answered = await CallAsync(run, $$"""{"server_id": "s1", "store": "memcached", {{operationAndArguments}} }""");
        Assert.IsFalse(answered.IsError, answered.TextContent.FirstOrDefault());
        return answered.StructuredContent!.Value.GetProperty("result");
    }

    // Writes the request and reads until the reply ends as given.
    private async Task<string> ExchangeAsync(Stream stream, string request, string ending)
    {
        var token = TestContext.CancellationToken;
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request), token);
        await stream.FlushAsync(token);
        var reply = new StringBuilder();
        var buffer = new byte[512];

        while (!reply.ToString().EndsWith(ending, StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, token);
            Assert.AreNotEqual(0, read, "The server closed the connection after: " + reply);
            reply.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        return reply.ToString();
    }
}
