using System.Text;
using System.Text.Json;
using Surl.McpServing;

namespace Surl.Mcp;

// BL-2487: list_store_operations and run_store_operation (ADR-0200 decision 5).
[TestClass]
public sealed class StoreOperationToolsTests
{
    private const string SeededMail = "Subject: generic\r\n\r\nseeded generically\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ListStoreOperations_ARunningServer_AnswersExactlyWhatDescribeStoresGives()
    {
        await using var host = await StartHostAsync();

        var result = await CallAsync(host.ListStoreOperations, """{"server_id": "s1"}""");

        Assert.IsFalse(result.IsError);
        Assert.AreEqual(result.StructuredContent!.Value.GetRawText(), Assert.ContainsSingle(result.TextContent));
        var expected = host.Servers.Find("s1")!.Server.DescribeStores();
        var stores = result.StructuredContent.Value.GetProperty("stores").EnumerateArray().ToArray();
        CollectionAssert.AreEqual(expected.Select(store => store.Store.Text).ToArray(), stores.Select(store => store.GetProperty("store").GetString()).ToArray());
        for (var index = 0; index < expected.Count; index++)
        {
            var operations = stores[index].GetProperty("operations").EnumerateArray().ToArray();
            Assert.HasCount(expected[index].Operations.Count, operations);
            for (var operationIndex = 0; operationIndex < operations.Length; operationIndex++)
            {
                var operation = expected[index].Operations[operationIndex];
                Assert.AreEqual(operation.Name, operations[operationIndex].GetProperty("name").GetString());
                Assert.AreEqual(operation.Kind.ToString().ToLowerInvariant(), operations[operationIndex].GetProperty("kind").GetString());
                Assert.AreEqual(operation.Description, operations[operationIndex].GetProperty("description").GetString());
                var arguments = operations[operationIndex].GetProperty("arguments").EnumerateArray().ToArray();
                CollectionAssert.AreEqual(operation.Arguments.Select(argument => argument.Name).ToArray(), arguments.Select(argument => argument.GetProperty("name").GetString()).ToArray());
                CollectionAssert.AreEqual(operation.Arguments.Select(argument => argument.IsRequired).ToArray(), arguments.Select(argument => argument.GetProperty("required").GetBoolean()).ToArray());
                CollectionAssert.AreEqual(operation.Arguments.Select(argument => argument.Type.ToString().ToLowerInvariant()).ToArray(), arguments.Select(argument => argument.GetProperty("type").GetString()).ToArray());
            }
        }
    }

    [TestMethod]
    public async Task RunStoreOperation_MailDeliver_IsReadBackByReadMessage()
    {
        await using var host = await StartHostAsync();
        var base64 = Convert.ToBase64String(Encoding.ASCII.GetBytes(SeededMail));

        var delivered = await CallAsync(host.RunStoreOperation, $$$"""{"server_id": "s1", "store": "mail", "operation": "deliver", "arguments": {"recipient": "alice@x", "message": "{{{base64}}}"}}""");
        var listed = await CallAsync(host.RunStoreOperation, """{"server_id": "s1", "store": "mail", "operation": "list_messages", "arguments": {"owner": "alice", "mailbox": "INBOX", "after_uid": 0}}""");

        Assert.IsFalse(delivered.IsError, delivered.TextContent.FirstOrDefault());
        Assert.AreEqual("deliver", delivered.StructuredContent!.Value.GetProperty("operation").GetString());
        Assert.AreEqual("seed", delivered.StructuredContent.Value.GetProperty("kind").GetString());
        Assert.AreEqual("mail", delivered.StructuredContent.Value.GetProperty("store").GetString());
        Assert.AreEqual(JsonValueKind.Object, delivered.StructuredContent.Value.GetProperty("result").ValueKind);
        Assert.AreEqual("list", listed.StructuredContent!.Value.GetProperty("kind").GetString());
        var read = await CallAsync(host.ReadMessage, """{"server_id": "s1", "owner": "alice", "mailbox": "INBOX", "uid": 1}""");
        Assert.IsFalse(read.IsError, read.TextContent.FirstOrDefault());
        Assert.AreEqual(SeededMail, read.StructuredContent!.Value.GetProperty("text").GetString());
    }

    [TestMethod]
    public async Task RunStoreOperation_AFlagArgument_IsRead()
    {
        await using var host = await StartHostAsync();
        await CallAsync(host.PutFile, """{"server_id": "s1", "path": "/a.txt", "text": "x"}""");

        var result = await CallAsync(host.RunStoreOperation, """{"server_id": "s1", "store": "content", "operation": "set_read_only", "arguments": {"request_path": "/a.txt", "is_read_only": true}}""");
        var writable = await CallAsync(host.RunStoreOperation, """{"server_id": "s1", "store": "content", "operation": "set_read_only", "arguments": {"request_path": "/a.txt", "is_read_only": false}}""");

        Assert.IsFalse(result.IsError, result.TextContent.FirstOrDefault());
        Assert.IsFalse(writable.IsError, writable.TextContent.FirstOrDefault());
    }

    [TestMethod]
    [DataRow("""{"server_id": "s1", "store": "nope", "operation": "deliver"}""", "no store named 'nope' has operations")]
    [DataRow("""{"server_id": "s1", "store": "Not A Name!", "operation": "deliver"}""", "no store named 'Not A Name!' has operations")]
    [DataRow("""{"server_id": "s1", "store": "mail", "operation": "nope"}""", "the store 'mail' has no operation 'nope'")]
    [DataRow("""{"server_id": "s1", "store": "mail", "operation": "list_mailboxes", "arguments": {"owner": "a", "extra": "b"}}""", "unknown argument 'extra'")]
    [DataRow("""{"server_id": "s1", "store": "mail", "operation": "list_mailboxes", "arguments": {"owner": 5}}""", "argument 'owner' must be a string")]
    [DataRow("""{"server_id": "s1", "store": "mail", "operation": "list_messages", "arguments": {"owner": "a", "mailbox": "INBOX", "after_uid": "x"}}""", "argument 'after_uid' must be a whole number")]
    [DataRow("""{"server_id": "s1", "store": "mail", "operation": "list_messages", "arguments": {"owner": "a", "mailbox": "INBOX", "after_uid": 1.5}}""", "argument 'after_uid' must be a whole number")]
    [DataRow("""{"server_id": "s1", "store": "content", "operation": "set_read_only", "arguments": {"request_path": "/a", "is_read_only": "yes"}}""", "argument 'is_read_only' must be true or false")]
    [DataRow("""{"server_id": "s1", "store": "mail", "operation": "deliver", "arguments": {"recipient": "a@x", "message": "not base64!"}}""", "argument 'message' must be a base64 string")]
    public async Task RunStoreOperation_ARefusedCall_IsAnErrorWithTheReason(string arguments, string expected)
    {
        await using var host = await StartHostAsync();

        var result = await CallAsync(host.RunStoreOperation, arguments);

        StoreToolsTests.AssertFailure(result, expected);
    }

    [TestMethod]
    public async Task RunStoreOperation_APutFileOfAPathTheStoreRejects_IsAnErrorResultWithTheReason()
    {
        await using var host = await StartHostAsync();

        var result = await CallAsync(
            host.RunStoreOperation,
            """{"server_id": "s1", "store": "content", "operation": "put_file", "arguments": {"request_path": "/../x.txt", "contents": "YQ=="}}""");

        StoreToolsTests.AssertFailure(result, "content: put_file was refused: The path is not one a request may name (DotSegment).");
    }

    [TestMethod]
    public async Task RunStoreOperation_AMalformedZone_IsAnErrorResultNotAProtocolError()
    {
        await using var host = new McpTestHost(areExtensionsTurnedOn: true);
        var started = await CallAsync(host.StartServer, """{"listen_urls": ["dns://127.0.0.1:0"], "arguments": ["--allow-anonymous"]}""");
        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());

        var result = await CallAsync(
            host.RunStoreOperation,
            """{"server_id": "s1", "store": "zones", "operation": "add_zone", "arguments": {"apex": "bad.test", "zone_file_text": "this is not a zone file"}}""");

        Assert.IsTrue(result.IsError);
        Assert.IsFalse(string.IsNullOrWhiteSpace(Assert.ContainsSingle(result.TextContent)));
    }

    [TestMethod]
    public async Task RunStoreOperation_AddRouteOnTheRoutesStore_IsListedBackAndABadRouteIsAnError()
    {
        await using var host = await StartHostAsync();

        var added = await CallAsync(
            host.RunStoreOperation,
            """{"server_id": "s1", "store": "routes", "operation": "add_route", "arguments": {"method": "POST", "path": "/orders", "status": 201, "body": "{}"}}""");
        var listed = await CallAsync(host.RunStoreOperation, """{"server_id": "s1", "store": "routes", "operation": "list_routes"}""");
        var refused = await CallAsync(
            host.RunStoreOperation,
            """{"server_id": "s1", "store": "routes", "operation": "add_route", "arguments": {"method": "POST", "path": "/orders", "status": 99}}""");

        Assert.IsFalse(added.IsError, added.TextContent.FirstOrDefault());
        Assert.AreEqual("seed", added.StructuredContent!.Value.GetProperty("kind").GetString());
        var route = listed.StructuredContent!.Value.GetProperty("result").GetProperty("routes")[0];
        Assert.AreEqual("/orders", route.GetProperty("path").GetString());
        Assert.AreEqual(201, route.GetProperty("status").GetInt32());
        Assert.IsTrue(refused.IsError);
    }

    [TestMethod]
    public async Task RunStoreOperation_AMissingRequiredArgument_IsAnErrorNamingIt()
    {
        await using var host = await StartHostAsync();

        var result = await CallAsync(host.RunStoreOperation, """{"server_id": "s1", "store": "mail", "operation": "list_mailboxes"}""");

        Assert.IsTrue(result.IsError);
        StringAssert.Contains(Assert.ContainsSingle(result.TextContent), "owner");
    }

    [TestMethod]
    public async Task BothTools_AnUnknownServer_AreAnErrorAsForStopServer()
    {
        await using var host = new McpTestHost();

        var listed = await CallAsync(host.ListStoreOperations, """{"server_id": "s9"}""");
        var run = await CallAsync(host.RunStoreOperation, """{"server_id": "s9", "store": "mail", "operation": "deliver"}""");

        StoreToolsTests.AssertFailure(listed, StopServerTool.NoRunningServer("s9"));
        StoreToolsTests.AssertFailure(run, StopServerTool.NoRunningServer("s9"));
    }

    [TestMethod]
    public void Create_NullServers_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ListStoreOperationsTool.Create(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RunStoreOperationTool.Create(null!));
    }

    private async Task<McpTestHost> StartHostAsync()
    {
        var host = new McpTestHost();
        var started = await CallAsync(
            host.StartServer, $$"""{"listen_urls": ["pop3://127.0.0.1:0", "http://127.0.0.1:0"], "arguments": {{JsonSerializer.Serialize(new[] { "--user", "alice:secret", "--allow-plaintext-auth" })}}}""");
        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        return host;
    }

    private Task<McpToolResult> CallAsync(McpTool tool, string arguments) =>
        McpTestHost.CallAsync(tool, arguments, TestContext.CancellationToken);
}
