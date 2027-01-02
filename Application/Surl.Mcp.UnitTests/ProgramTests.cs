using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Surl.Api;
using Surl.Cli;
using Surl.Cli.Help;
using Surl.McpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

[TestClass]
public sealed class ProgramTests
{
    private const string InitializeRequest =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";

    private static readonly Func<string, string?> NoEnvironment = _ => null;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RunAsync_Initialize_AnswersWithSurlMcpsServerInfoAndTheToolsCapability()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);

        var result = await host.CallAsync(InitializeRequest);

        var serverInfo = result.GetProperty("serverInfo");
        Assert.AreEqual(Program.ServerName, serverInfo.GetProperty("name").GetString());
        Assert.AreEqual("surl-mcp", serverInfo.GetProperty("name").GetString());
        Assert.AreEqual("Surl", serverInfo.GetProperty("title").GetString());
        Assert.AreEqual(SurlMcpHelpText.Version, serverInfo.GetProperty("version").GetString());
        Assert.AreEqual(JsonValueKind.Object, result.GetProperty("capabilities").GetProperty("tools").ValueKind);
        Assert.AreEqual(Program.Instructions, result.GetProperty("instructions").GetString());
    }

    [TestMethod]
    public async Task RunAsync_ToolsList_EveryListedToolIsNamedAsAWholeWordInTheInstructions()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");

        var names = result.GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString()!).ToArray();
        Assert.IsNotEmpty(names);

        // An underscore is a word character to \b, so "read_keys" does not name read_key.
        var unnamed = names.Where(name => !Regex.IsMatch(Program.Instructions, $@"\b{Regex.Escape(name)}\b")).ToArray();
        Assert.IsEmpty(unnamed, $"Program.Instructions does not name: {string.Join(", ", unnamed)}");
    }

    [TestMethod]
    public async Task RunAsync_ToolsList_ListsTheLibrarysToolsInTheAdrsOrder()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");

        var names = result.GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString()).ToArray();
        CollectionAssert.AreEqual(
            new[]
            {
                StartServerTool.Name, ListServersTool.Name, StopServerTool.Name, GetExchangesTool.Name, GetEventsTool.Name, WaitForEventTool.Name,
                SeedMailTool.Name, PutFileTool.Name, DeleteFileTool.Name, SetFileReadOnlyTool.Name, SetFileOwnerTool.Name, CreateLinkTool.Name, ReadLinkTool.Name,
                ListMailboxesTool.Name, ListMessagesTool.Name, ReadMessageTool.Name, ReadFileTool.Name, ListFilesTool.Name, BrowseQueueTool.Name, ReadRetainedMessageTool.Name, ReadLogTool.Name, ReadKeyTool.Name, ListKeysTool.Name, ReadDirectoryTool.Name, ReadZoneTool.Name,
                PublishMessageTool.Name, AddAccountTool.Name, SetKeyTool.Name, AddLdapEntriesTool.Name, AddDnsZoneTool.Name, RemoveAccountTool.Name, AddProxyAccountTool.Name, RemoveProxyAccountTool.Name, AddTlsSrpAccountTool.Name, RemoveTlsSrpAccountTool.Name, SetAccountPasswordTool.Name, SetProxyAccountPasswordTool.Name, SetTlsSrpAccountPasswordTool.Name, ResetServerTool.Name,
                SnapshotServerTool.Name, RestoreServerTool.Name, AddFaultTool.Name, ListFaultsTool.Name, RemoveFaultTool.Name,
                ListStoreOperationsTool.Name, RunStoreOperationTool.Name,
            },
            names);
    }

    [TestMethod]
    [DataRow(SeedMailTool.Name, SeedMailTool.Description, new[] { "server_id", "to", "message", "message_base64" })]
    [DataRow(PutFileTool.Name, PutFileTool.Description, new[] { "server_id", "path", "text", "base64" })]
    [DataRow(DeleteFileTool.Name, DeleteFileTool.Description, new[] { "server_id", "path" })]
    [DataRow(SetFileReadOnlyTool.Name, SetFileReadOnlyTool.Description, new[] { "server_id", "path", "read_only" })]
    [DataRow(SetFileOwnerTool.Name, SetFileOwnerTool.Description, new[] { "server_id", "path", "owner", "group" })]
    [DataRow(CreateLinkTool.Name, CreateLinkTool.Description, new[] { "server_id", "path", "target" })]
    [DataRow(ReadLinkTool.Name, ReadLinkTool.Description, new[] { "server_id", "path" })]
    [DataRow(ListMailboxesTool.Name, ListMailboxesTool.Description, new[] { "server_id", "owner" })]
    [DataRow(ListMessagesTool.Name, ListMessagesTool.Description, new[] { "server_id", "owner", "mailbox", "after_uid", "limit" })]
    [DataRow(ReadMessageTool.Name, ReadMessageTool.Description, new[] { "server_id", "owner", "mailbox", "uid" })]
    [DataRow(ReadFileTool.Name, ReadFileTool.Description, new[] { "server_id", "path" })]
    [DataRow(ListFilesTool.Name, ListFilesTool.Description, new[] { "server_id", "path", "after_name", "limit" })]
    [DataRow(BrowseQueueTool.Name, BrowseQueueTool.Description, new[] { "server_id", "queue", "after_position", "limit" })]
    [DataRow(ReadRetainedMessageTool.Name, ReadRetainedMessageTool.Description, new[] { "server_id", "topic" })]
    [DataRow(ReadLogTool.Name, ReadLogTool.Description, new[] { "server_id", "topic", "from_offset", "limit" })]
    [DataRow(ReadKeyTool.Name, ReadKeyTool.Description, new[] { "server_id", "key", "key_base64", "database" })]
    [DataRow(ListKeysTool.Name, ListKeysTool.Description, new[] { "server_id", "pattern", "after_key", "limit", "database" })]
    [DataRow(ReadDirectoryTool.Name, ReadDirectoryTool.Description, new[] { "server_id" })]
    [DataRow(ReadZoneTool.Name, ReadZoneTool.Description, new[] { "server_id", "apex" })]
    [DataRow(RemoveAccountTool.Name, RemoveAccountTool.Description, new[] { "server_id", "user" })]
    [DataRow(AddProxyAccountTool.Name, AddProxyAccountTool.Description, new[] { "server_id", "user", "password" })]
    [DataRow(RemoveProxyAccountTool.Name, RemoveProxyAccountTool.Description, new[] { "server_id", "user" })]
    [DataRow(AddTlsSrpAccountTool.Name, AddTlsSrpAccountTool.Description, new[] { "server_id", "user", "password" })]
    [DataRow(RemoveTlsSrpAccountTool.Name, RemoveTlsSrpAccountTool.Description, new[] { "server_id", "user" })]
    [DataRow(SetAccountPasswordTool.Name, SetAccountPasswordTool.Description, new[] { "server_id", "user", "password" })]
    [DataRow(SetProxyAccountPasswordTool.Name, SetProxyAccountPasswordTool.Description, new[] { "server_id", "user", "password" })]
    [DataRow(SetTlsSrpAccountPasswordTool.Name, SetTlsSrpAccountPasswordTool.Description, new[] { "server_id", "user", "password" })]
    [DataRow(PublishMessageTool.Name, PublishMessageTool.Description, new[] { "server_id", "topic", "queue", "payload", "payload_base64", "retain" })]
    [DataRow(AddAccountTool.Name, AddAccountTool.Description, new[] { "server_id", "user", "password" })]
    [DataRow(SetKeyTool.Name, SetKeyTool.Description, new[] { "server_id", "key", "key_base64", "value", "value_base64", "database", "expire_ms" })]
    [DataRow(AddLdapEntriesTool.Name, AddLdapEntriesTool.Description, new[] { "server_id", "ldif" })]
    [DataRow(AddDnsZoneTool.Name, AddDnsZoneTool.Description, new[] { "server_id", "apex", "zone_text" })]
    [DataRow(ResetServerTool.Name, ResetServerTool.Description, new[] { "server_id", "stores" })]
    [DataRow(SnapshotServerTool.Name, SnapshotServerTool.Description, new[] { "server_id", "stores" })]
    [DataRow(RestoreServerTool.Name, RestoreServerTool.Description, new[] { "server_id", "snapshot_id", "stores" })]
    [DataRow(AddFaultTool.Name, AddFaultTool.Description, new[] { "server_id", "fault", "close" })]
    [DataRow(ListFaultsTool.Name, ListFaultsTool.Description, new[] { "server_id" })]
    [DataRow(RemoveFaultTool.Name, RemoveFaultTool.Description, new[] { "server_id", "fault_id" })]
    [DataRow(ListStoreOperationsTool.Name, ListStoreOperationsTool.Description, new[] { "server_id" })]
    [DataRow(RunStoreOperationTool.Name, RunStoreOperationTool.Description, new[] { "server_id", "store", "operation", "arguments" })]
    public async Task RunAsync_ToolsList_IncludesEachStoreAndFaultToolWithAnObjectInputSchemaAndADescription(string name, string description, string[] properties)
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");

        var tool = Assert.ContainsSingle(result.GetProperty("tools").EnumerateArray().Where(tool => tool.GetProperty("name").GetString() == name));
        Assert.AreEqual(description, tool.GetProperty("description").GetString());
        var inputSchema = tool.GetProperty("inputSchema");
        Assert.AreEqual("object", inputSchema.GetProperty("type").GetString());
        Assert.IsFalse(inputSchema.GetProperty("additionalProperties").GetBoolean());
        Assert.AreEqual("server_id", inputSchema.GetProperty("required")[0].GetString());
        CollectionAssert.AreEqual(properties, inputSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray());
    }

    [TestMethod]
    public async Task RunAsync_ToolsList_RemoveProxyAccountsDescriptionSaysRemovingTheLastAccountDoesNotOpenTheProxy()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");

        var tool = Assert.ContainsSingle(
            result.GetProperty("tools").EnumerateArray().Where(tool => tool.GetProperty("name").GetString() == RemoveProxyAccountTool.Name));
        var description = tool.GetProperty("description").GetString()!;
        StringAssert.Contains(
            description,
            "Removing the last proxy account does not open the proxy: without --allow-anonymous it then lets no new "
            + "client through; the result then carries a warning, and add_proxy_account lets that account in.");
        Assert.DoesNotContain("no login", description);
    }

    [TestMethod]
    public async Task RunAsync_ToolsList_RemoveAccountsDescriptionSaysRemovingTheLastAccountDoesNotOpenTheServer()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");

        var tool = Assert.ContainsSingle(
            result.GetProperty("tools").EnumerateArray().Where(tool => tool.GetProperty("name").GetString() == RemoveAccountTool.Name));
        var description = tool.GetProperty("description").GetString()!;
        StringAssert.Contains(
            description,
            "Removing the last account does not open the server: it still asks for a login wherever it did; the result "
            + "then carries a warning, and add_account lets that account in.");
        Assert.DoesNotContain("no login", description);
    }

    [TestMethod]
    public async Task RunAsync_ToolsList_IncludesGetExchangesWithAnObjectInputSchemaAndADescription()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");

        var tool = Assert.ContainsSingle(
            result.GetProperty("tools").EnumerateArray().Where(tool => tool.GetProperty("name").GetString() == "get_exchanges"));
        Assert.AreEqual(GetExchangesTool.Description, tool.GetProperty("description").GetString());
        var inputSchema = tool.GetProperty("inputSchema");
        Assert.AreEqual("object", inputSchema.GetProperty("type").GetString());
        CollectionAssert.AreEqual(
            new[] { "server_id", "after_exchange_id", "max_exchanges", "scheme", "listen_url" },
            inputSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray());
    }

    [TestMethod]
    [DataRow("get_events", new[] { "server_id", "after_sequence", "kinds", "scheme", "listen_url", "account", "store", "name", "change", "max_events" })]
    [DataRow("wait_for_event", new[] { "server_id", "after_sequence", "kinds", "scheme", "listen_url", "account", "store", "name", "change", "timeout_ms" })]
    public async Task RunAsync_ToolsList_IncludesEachEventToolWithAnObjectInputSchemaAndADescription(string name, string[] properties)
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");

        var tool = Assert.ContainsSingle(result.GetProperty("tools").EnumerateArray().Where(tool => tool.GetProperty("name").GetString() == name));
        Assert.AreEqual(name == GetEventsTool.Name ? GetEventsTool.Description : WaitForEventTool.Description, tool.GetProperty("description").GetString());
        var inputSchema = tool.GetProperty("inputSchema");
        Assert.AreEqual("object", inputSchema.GetProperty("type").GetString());
        Assert.IsFalse(inputSchema.GetProperty("additionalProperties").GetBoolean());
        CollectionAssert.AreEqual(new[] { "server_id" }, inputSchema.GetProperty("required").EnumerateArray().Select(item => item.GetString()).ToArray());
        CollectionAssert.AreEqual(properties, inputSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray());
    }

    [TestMethod]
    [DataRow("reset_server", """{"server_id":"s1","stores":[]}""")]
    [DataRow("snapshot_server", """{"server_id":"s1","stores":[]}""")]
    [DataRow("restore_server", """{"server_id":"s1","snapshot_id":"p1","stores":[]}""")]
    public async Task RunAsync_StoreSetToolWithAnEmptyArray_IsRefusedBySchemaCheck(string toolName, string arguments)
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var response = await host.CallForResponseAsync(
            """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":""" + $"\"{toolName}\""
            + ""","arguments":""" + arguments + "}}");

        var error = response.GetProperty("error");
        Assert.AreEqual(-32602, error.GetProperty("code").GetInt32());
        StringAssert.Contains(error.GetProperty("message").GetString(), "stores");
    }

    [TestMethod]
    [DataRow("""{"redis_keys":[{"key":"k","value":"v"},{"key":"k","value":"s3cret","ttl":1}]}""", "arguments.redis_keys[1].ttl: not allowed")]
    [DataRow("""{"redis_keys":[{"key":"k","value":"s3cret","database":16}]}""", "arguments.redis_keys[0].database: expected at most 15")]
    [DataRow("""{"redis_keys":[{"key":"k","value":"s3cret","expire_ms":0}]}""", "arguments.redis_keys[0].expire_ms: expected at least 1")]
    [DataRow("""{"dns_zones":[{"apex":"example.com","zone_text":"s3cret","ttl":1}]}""", "arguments.dns_zones[0].ttl: not allowed")]
    [DataRow("""{"dns_zones":[{"zone_text":"s3cret"}]}""", "arguments.dns_zones[0].apex: required")]
    public async Task RunAsync_StartServerWithASeedItemItsSchemaRefuses_NamesTheItemAndNeverItsValue(string seed, string expected)
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var response = await host.CallForResponseAsync(
            """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"start_server","arguments":{"listen_urls":["redis://127.0.0.1:0"],"""
            + seed[1..] + "}}");

        var error = response.GetProperty("error");
        Assert.AreEqual(-32602, error.GetProperty("code").GetInt32());
        StringAssert.Contains(error.GetProperty("message").GetString(), expected);
        Assert.IsFalse(response.GetRawText().Contains("s3cret", StringComparison.Ordinal));
        var listed = await host.CallAsync("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"list_servers"}}""");
        Assert.AreEqual(0, listed.GetProperty("structuredContent").GetProperty("servers").GetArrayLength());
    }

    [TestMethod]
    [DataRow("browse_queue", """{"server_id":"s1","queue":"q","after_position":2147483648}""", "arguments.after_position: expected at most 2147483647")]
    [DataRow("browse_queue", """{"server_id":"s1","queue":"q","limit":1e30}""", "arguments.limit: expected at most 1000")]
    [DataRow("get_events", """{"server_id":"s1","after_sequence":9223372036854775808}""", "arguments.after_sequence: expected at most ")]
    [DataRow("get_events", """{"server_id":"s1","max_events":1e30}""", "arguments.max_events: expected at most 500")]
    [DataRow("get_exchanges", """{"server_id":"s1","after_exchange_id":1e30}""", "arguments.after_exchange_id: expected at most ")]
    [DataRow("get_exchanges", """{"server_id":"s1","max_exchanges":1e30}""", "arguments.max_exchanges: expected at most 100")]
    [DataRow("list_files", """{"server_id":"s1","path":"/","limit":1e30}""", "arguments.limit: expected at most 1000")]
    [DataRow("list_keys", """{"server_id":"s1","limit":1e30}""", "arguments.limit: expected at most 1000")]
    [DataRow("list_keys", """{"server_id":"s1","database":1e30}""", "arguments.database: expected at most 15")]
    [DataRow("list_messages", """{"server_id":"s1","owner":"a","mailbox":"INBOX","after_uid":1e19}""", "arguments.after_uid: expected at most ")]
    [DataRow("list_messages", """{"server_id":"s1","owner":"a","mailbox":"INBOX","limit":1e30}""", "arguments.limit: expected at most 1000")]
    [DataRow("read_key", """{"server_id":"s1","key":"k","database":1e30}""", "arguments.database: expected at most 15")]
    [DataRow("read_log", """{"server_id":"s1","topic":"t","from_offset":9007199254740992}""", "arguments.from_offset: expected at most ")]
    [DataRow("read_log", """{"server_id":"s1","topic":"t","limit":1e30}""", "arguments.limit: expected at most 1000")]
    [DataRow("read_message", """{"server_id":"s1","owner":"a","mailbox":"INBOX","uid":1e400}""", "arguments.uid: expected an integer")]
    [DataRow("read_message", """{"server_id":"s1","owner":"a","mailbox":"INBOX","uid":1e19}""", "arguments.uid: expected at most ")]
    [DataRow("wait_for_event", """{"server_id":"s1","after_sequence":1e19}""", "arguments.after_sequence: expected at most ")]
    public async Task RunAsync_WholeNumberTooLargeForItsArgument_IsRefusedNamingTheArgument(string toolName, string arguments, string expected)
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var response = await host.CallForResponseAsync(
            """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":""" + $"\"{toolName}\""
            + ""","arguments":""" + arguments + "}}");

        var error = response.GetProperty("error");
        Assert.AreEqual(-32602, error.GetProperty("code").GetInt32());
        StringAssert.Contains(error.GetProperty("message").GetString(), expected);
    }

    [TestMethod]
    public async Task RunAsync_ResourcesList_ListsTheOverviewEveryAiHelpTopicAndAllInOrder()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync("""{"jsonrpc":"2.0","id":2,"method":"resources/list"}""");

        var resources = result.GetProperty("resources").EnumerateArray().ToArray();
        string[] expectedUris =
        [
            "surl://aihelp",
            .. AiHelpTopics.All.Select(topic => $"surl://aihelp/{topic.Name}"),
            "surl://aihelp/all",
        ];
        CollectionAssert.AreEqual(expectedUris, resources.Select(resource => resource.GetProperty("uri").GetString()).ToArray());
        Assert.IsFalse(result.TryGetProperty("nextCursor", out _));
        foreach (var resource in resources)
        {
            Assert.AreEqual("text/markdown", resource.GetProperty("mimeType").GetString());
            Assert.StartsWith("surl --aihelp", resource.GetProperty("name").GetString()!);
        }
    }

    [TestMethod]
    public async Task RunAsync_ResourcesReadOfEachListedResource_ReturnsExactlyWhatSurlAiHelpPrintsForIt()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);
        string?[] topics = [null, .. AiHelpTopics.All.Select(topic => topic.Name), "all"];

        var id = 10;
        foreach (var topic in topics)
        {
            var uri = AiHelpResourceProvider.UriOf(topic);
            var result = await host.CallAsync($$$"""{"jsonrpc":"2.0","id":{{{id++}}},"method":"resources/read","params":{"uri":"{{{uri}}}"}}""");

            var contents = Assert.ContainsSingle(result.GetProperty("contents").EnumerateArray());
            Assert.AreEqual(uri, contents.GetProperty("uri").GetString());
            Assert.AreEqual("text/markdown", contents.GetProperty("mimeType").GetString());
            Assert.AreEqual(AiHelpText.Answer(topic).Output, contents.GetProperty("text").GetString(), uri);
        }
    }

    [TestMethod]
    public async Task RunAsync_ResourcesReadOfAnUnknownTopic_AnswersResourceNotFound()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var response = await host.CallForResponseAsync(
            """{"jsonrpc":"2.0","id":2,"method":"resources/read","params":{"uri":"surl://aihelp/no-such-topic"}}""");

        Assert.AreEqual(-32002, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [TestMethod]
    public async Task RunAsync_StartServerThenInputCloses_AnswersTheStartStopsTheServerAndReturnsOk()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync(StartServerCall("""["http://127.0.0.1:0"]""", "[]"));
        Assert.AreEqual(1, host.Seams.ListenerFactory.OpenListenerCount);
        var exitCode = await host.CloseInputAsync();

        Assert.IsFalse(result.GetProperty("isError").GetBoolean());
        var structured = result.GetProperty("structuredContent");
        Assert.AreEqual("s1", structured.GetProperty("server_id").GetString());
        Assert.AreEqual(
            $"http://127.0.0.1:{FakeListenerFactory.BoundPort}/", Assert.ContainsSingle(structured.GetProperty("bound_urls").EnumerateArray()).GetString());
        Assert.AreEqual((int)SurlExitCode.Ok, exitCode);
        Assert.AreEqual(0, host.Seams.ListenerFactory.OpenListenerCount);
    }

    [TestMethod]
    public async Task RunAsync_StartThatWarns_WritesOneJsonRpcMessagePerLineToOutputAndTheWarningToError()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);

        var result = await host.CallAsync(StartServerCall("""["http://127.0.0.1:0"]""", """["--allow-anonymous"]"""));
        await host.CloseInputAsync();

        var warning = Assert.ContainsSingle(
            result.GetProperty("structuredContent").GetProperty("log_lines").EnumerateArray()
                .Select(line => line.GetString()!)
                .Where(line => line.StartsWith("surl: warning:", StringComparison.Ordinal)));
        StringAssert.Contains(host.ErrorText, warning);
        Assert.HasCount(2, host.Output.Writes);
        foreach (var write in host.Output.Writes)
        {
            Assert.EndsWith("\n", write);
            Assert.AreEqual(1, write.Count(character => character == '\n'));
            using var message = JsonDocument.Parse(write);
            Assert.AreEqual("2.0", message.RootElement.GetProperty("jsonrpc").GetString());
        }
    }

    [TestMethod]
    public async Task RunAsync_CancelledWhileServing_StopsTheServersAndReturnsOk()
    {
        await using var host = new ProgramTestHost(TestContext.CancellationToken);
        await host.CallAsync(InitializeRequest);
        await host.CallAsync(StartServerCall("""["http://127.0.0.1:0"]""", "[]"));

        var exitCode = await host.CancelAsync();

        Assert.AreEqual((int)SurlExitCode.Ok, exitCode);
        Assert.AreEqual(0, host.Seams.ListenerFactory.OpenListenerCount);
    }

    [TestMethod]
    public async Task RunAsync_Help_WritesTheHelpToOutputAndReturnsOk()
    {
        using var output = new MemoryStream();

        var exitCode = await RunWithoutSessionAsync(["--help"], output, TextWriter.Null);

        Assert.AreEqual((int)SurlExitCode.Ok, exitCode);
        Assert.AreEqual(SurlMcpHelpText.Help, System.Text.Encoding.UTF8.GetString(output.ToArray()));
    }

    [TestMethod]
    public async Task RunAsync_Version_WritesTheVersionLineToOutputAndReturnsOk()
    {
        using var output = new MemoryStream();

        var exitCode = await RunWithoutSessionAsync(["--version"], output, TextWriter.Null);

        Assert.AreEqual((int)SurlExitCode.Ok, exitCode);
        Assert.AreEqual(SurlMcpHelpText.VersionLine, System.Text.Encoding.UTF8.GetString(output.ToArray()));
    }

    [TestMethod]
    public async Task RunAsync_UnknownWord_WritesTheRefusalToErrorAndReturnsFailedInit()
    {
        using var output = new MemoryStream();
        using var error = new StringWriter();

        var exitCode = await RunWithoutSessionAsync(["--bogus"], output, error);

        Assert.AreEqual((int)SurlExitCode.FailedInit, exitCode);
        Assert.AreEqual("surl-mcp: option --bogus: is unknown" + Environment.NewLine, error.ToString());
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public async Task RunAsync_RootThatDoesNotExist_WritesWhyToErrorAndReturnsFailedInit()
    {
        using var output = new MemoryStream();
        using var error = new StringWriter();
        var seams = new SurlMcpHostSeams((_, _) => throw new AssertFailedException("Nothing is served."), _ => false, _ => throw new AssertFailedException("No directory is set."), _ => false);

        var exitCode = await Program.RunAsync(Stream.Null, output, error, ["--root", "missing"], NoEnvironment, seams, TestContext.CancellationToken);

        Assert.AreEqual((int)SurlExitCode.FailedInit, exitCode);
        Assert.AreEqual("surl-mcp: (2) the root missing is not a directory" + Environment.NewLine, error.ToString());
    }

    [TestMethod]
    public async Task RunAsync_RootFromTheEnvironment_MakesItsFullPathTheCurrentDirectoryAndTheServersRoot()
    {
        var directoriesSet = new List<string>();
        SurlMcpHostSettings? settingsServed = null;
        var seams = new SurlMcpHostSeams(
            (settings, error) =>
            {
                settingsServed = settings;
                return new RunningSurlServers(settings, error, TimeProvider.System);
            },
            _ => true,
            directoriesSet.Add,
            _ => false);

        var exitCode = await Program.RunAsync(
            Stream.Null, Stream.Null, TextWriter.Null, [], name => name == "SURL_MCP_ROOT" ? "served" : null, seams, TestContext.CancellationToken);

        Assert.AreEqual((int)SurlExitCode.Ok, exitCode);
        var fullRoot = Path.GetFullPath("served");
        CollectionAssert.AreEqual(new[] { fullRoot }, directoriesSet);
        Assert.AreEqual(fullRoot, settingsServed!.Root);
    }

    [TestMethod]
    public async Task RunAsync_ProcessSeamsWithTheCurrentDirectoryAsRootAndNoInput_ServesNothingAndReturnsOk()
    {
        var currentDirectory = Environment.CurrentDirectory;

        var exitCode = await Program.RunAsync(
            Stream.Null, Stream.Null, TextWriter.Null, ["--root", currentDirectory], NoEnvironment, TestContext.CancellationToken);

        Assert.AreEqual((int)SurlExitCode.Ok, exitCode);
        Assert.AreEqual(currentDirectory, Environment.CurrentDirectory);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task Main_UnknownWord_WritesTheRefusalToStandardErrorAndReturnsFailedInit()
    {
        var originalError = System.Console.Error;
        using var error = new StringWriter();
        System.Console.SetError(error);

        int exitCode;
        try
        {
            // As typed in a terminal: a test run's own standard input may be a pipe, which would start the front door.
            exitCode = await Program.StartAsync(["--bogus"], FrontDoorSeams.Process with { IsInputRedirected = () => false });
        }
        finally
        {
            System.Console.SetError(originalError);
        }

        Assert.AreEqual((int)SurlExitCode.FailedInit, exitCode);
        Assert.AreEqual("surl-mcp: option --bogus: is unknown" + Environment.NewLine, error.ToString());
    }

    [TestMethod]
    public void Main_NullArguments_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => { _ = Program.Main(null!); });
    }

    [TestMethod]
    [DataRow(PosixSignal.SIGINT)]
    [DataRow(PosixSignal.SIGTERM)]
    public void CreateStopOnSignal_Signal_CancelsTheDefaultHandlingAndTheStopToken(PosixSignal signal)
    {
        using var stop = new CancellationTokenSource();
        var context = new PosixSignalContext(signal);

        Program.CreateStopOnSignal(stop)(context);

        Assert.IsTrue(context.Cancel);
        Assert.IsTrue(stop.IsCancellationRequested);
    }

    [TestMethod]
    public void CreateHandlerFailureReporter_ALine_IsWrittenToStandardErrorAsSurlMcpsOwn()
    {
        using var error = new StringWriter { NewLine = "\n" };

        Program.CreateHandlerFailureReporter(error)("tools/call t failed: System.IO.IOException: gone");

        Assert.AreEqual("surl-mcp: tools/call t failed: System.IO.IOException: gone\n", error.ToString());
    }

    [TestMethod]
    public async Task RunAsync_ToolsOffFilePresent_RefusesToStartAServerUntilTheFileIsDeleted()
    {
        var localAppData = Directory.CreateTempSubdirectory("surl-mcp-tools-off-").FullName;
        var switchDirectory = Directory.CreateDirectory(Path.Combine(localAppData, "darkfactory")).FullName;
        var switchFile = Path.Combine(switchDirectory, "tools-off");
        await File.WriteAllTextAsync(switchFile, string.Empty, TestContext.CancellationToken);
        try
        {
            await using var host = new ProgramTestHost(TestContext.CancellationToken, localAppData);
            await host.CallAsync(InitializeRequest);
            var start = StartServerCall("""["http://127.0.0.1:0"]""", "[]");

            var refused = await host.CallAsync(start);
            var listedWhileOff = await host.CallAsync("""{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"list_servers"}}""");

            Assert.IsTrue(refused.GetProperty("isError").GetBoolean());
            var text = refused.GetProperty("content")[0].GetProperty("text").GetString()!;
            StringAssert.Contains(text, switchFile);
            StringAssert.Contains(text, "Delete that file to turn the tools back on.");
            Assert.IsTrue(listedWhileOff.GetProperty("isError").GetBoolean());

            File.Delete(switchFile);
            var listed = await host.CallAsync("""{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"list_servers"}}""");

            Assert.IsFalse(listed.GetProperty("isError").GetBoolean());
            Assert.AreEqual(0, listed.GetProperty("structuredContent").GetProperty("servers").GetArrayLength());
        }
        finally
        {
            File.Delete(switchFile);
            Directory.Delete(switchDirectory);
            Directory.Delete(localAppData);
        }
    }

    [TestMethod]
    public void ToolCallTimeLimit_IsLongerThanTheLongestWaitForEvent()
    {
        Assert.AreEqual(TimeSpan.FromSeconds(120), Program.ToolCallTimeLimit);
        Assert.IsGreaterThan(TimeSpan.FromMilliseconds(WaitForEventTool.MaxTimeoutMilliseconds), Program.ToolCallTimeLimit);
    }

    private static string StartServerCall(string listenUrlsJson, string argumentsJson) =>
        """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"start_server","arguments":{"listen_urls":"""
        + listenUrlsJson + ""","arguments":""" + argumentsJson + "}}}";

    private Task<int> RunWithoutSessionAsync(string[] arguments, Stream output, TextWriter error) =>
        Program.RunAsync(
            Stream.Null,
            output,
            error,
            arguments,
            NoEnvironment,
            new SurlMcpHostSeams((_, _) => throw new AssertFailedException("Nothing is served."), _ => true, _ => { }, _ => false),
            TestContext.CancellationToken);

    /// <summary>
    /// <see cref="Program.RunAsync(Stream, Stream, TextWriter, IReadOnlyList{string}, Func{string, string?}, SurlMcpHostSeams, CancellationToken)"/>
    /// running over in-memory standard streams, its servers started through <see cref="ApiTestSeams"/>.
    /// </summary>
    private sealed class ProgramTestHost : IAsyncDisposable
    {
        private readonly StringWriter errorText = new();
        private readonly UnitTestChannelInputStream input = new();
        private readonly CancellationTokenSource stop;
        private readonly Task<int> running;

        public ProgramTestHost(CancellationToken testCancellation, string? localAppData = null)
        {
            stop = CancellationTokenSource.CreateLinkedTokenSource(testCancellation);
            var seams = new SurlMcpHostSeams(
                (settings, error) => new RunningSurlServers(
                    settings, error, TimeProvider.System, (options, token) => SurlServer.StartAsync(options, Seams.Host, token)),
                _ => true,
                _ => { },
                localAppData is null ? _ => false : File.Exists);
            Func<string, string?> environment = name => name == "LOCALAPPDATA" ? localAppData : null;
            running = Program.RunAsync(input, Output, TextWriter.Synchronized(errorText), [], environment, seams, stop.Token);
        }

        public ApiTestSeams Seams { get; } = new();

        public UnitTestLineOutputStream Output { get; } = new();

        public string ErrorText => errorText.ToString();

        /// <summary>Writes one request and returns its response's <c>result</c>.</summary>
        public async Task<JsonElement> CallAsync(string request) => (await CallForResponseAsync(request)).GetProperty("result");

        /// <summary>Writes one request and returns its whole response, <c>result</c> or <c>error</c>.</summary>
        public async Task<JsonElement> CallForResponseAsync(string request)
        {
            input.WriteLine(request);
            using var response = JsonDocument.Parse(await Output.NextWriteAsync());
            return response.RootElement.Clone();
        }

        public Task<int> CloseInputAsync()
        {
            input.Complete();
            return running;
        }

        public Task<int> CancelAsync()
        {
            stop.Cancel();
            return running;
        }

        public async ValueTask DisposeAsync()
        {
            input.Complete();
            await running;
            stop.Dispose();
            await input.DisposeAsync();
            errorText.Dispose();
        }
    }
}
