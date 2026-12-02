using System.Text;
using System.Text.Json;
using Surl.Api;
using Surl.McpServing;

namespace Surl.Mcp;

// BL-2293: the `stores` argument of reset_server, snapshot_server and restore_server (ADR-0195 decisions 2, 7 and 8).
[TestClass]
public sealed class StoreSetToolsTests
{
    private const string SeededMail = "Subject: seeded\r\n\r\nseeded for alice\r\n";
    private const string AliceStat = "USER alice\r\nPASS secret\r\nSTAT\r\nQUIT\r\n";
    private const string AliceRetr = "USER alice\r\nPASS secret\r\nRETR 1\r\nQUIT\r\n";
    private const string BobStat = "USER bob\r\nPASS pw\r\nSTAT\r\nQUIT\r\n";

    private static readonly TimeSpan ExchangeTimeLimit = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ResetServer_NamingMail_EmptiesTheMailboxAndKeepsTheAccounts()
    {
        await using var host = await StartMailHostAsync();
        await SeedAndAddBobAsync(host);

        var result = await CallAsync(host.ResetServer, """{"server_id": "s1", "stores": ["mail"]}""");

        StoreToolsTests.AssertResult(result, """{"server_id":"s1"}""");
        StringAssert.Contains(await ServeAsync(host, AliceStat), "+OK 0 0\r\n");
        StringAssert.Contains(await ServeAsync(host, BobStat), "+OK 0 0\r\n");
    }

    [TestMethod]
    public async Task ResetServer_NamingAccounts_DropsAnAddedAccountAndKeepsTheMail()
    {
        await using var host = await StartMailHostAsync();
        await SeedAndAddBobAsync(host);

        var result = await CallAsync(host.ResetServer, """{"server_id": "s1", "stores": ["accounts"]}""");

        StoreToolsTests.AssertResult(result, """{"server_id":"s1"}""");
        StringAssert.Contains(await ServeAsync(host, AliceRetr), "seeded for alice\r\n.\r\n");
        Assert.DoesNotContain("+OK 0 0", await ServeAsync(host, BobStat));
    }

    [TestMethod]
    public async Task SnapshotAndRestoreServer_NamingMail_PutBackTheMailAndLeaveAnotherStoreAlone()
    {
        await using var host = await StartMailHostAsync();
        await SeedAndAddBobAsync(host);

        var snapshot = await CallAsync(host.SnapshotServer, """{"server_id": "s1", "stores": ["mail"]}""");
        await CallAsync(host.ResetServer, """{"server_id": "s1", "stores": ["mail"]}""");
        await CallAsync(host.AddAccount, """{"server_id": "s1", "user": "carol", "password": "pw"}""");
        var restore = await CallAsync(host.RestoreServer, """{"server_id": "s1", "snapshot_id": "p1", "stores": ["mail"]}""");

        StoreToolsTests.AssertResult(snapshot, """{"snapshot_id":"p1"}""");
        StoreToolsTests.AssertResult(restore, """{"server_id":"s1","snapshot_id":"p1"}""");
        StringAssert.Contains(await ServeAsync(host, AliceRetr), "seeded for alice\r\n.\r\n");
        StringAssert.Contains(await ServeAsync(host, "USER carol\r\nPASS pw\r\nSTAT\r\nQUIT\r\n"), "+OK");
    }

    [TestMethod]
    public async Task RestoreServer_WithoutStoresFromASetSnapshot_PutsBackTheStoresItHolds()
    {
        await using var host = await StartMailHostAsync();
        await SeedAndAddBobAsync(host);
        await CallAsync(host.SnapshotServer, """{"server_id": "s1", "stores": ["mail"]}""");
        await CallAsync(host.ResetServer, """{"server_id": "s1"}""");

        var restore = await CallAsync(host.RestoreServer, """{"server_id": "s1", "snapshot_id": "p1"}""");

        StoreToolsTests.AssertResult(restore, """{"server_id":"s1","snapshot_id":"p1"}""");
        StringAssert.Contains(await ServeAsync(host, AliceRetr), "seeded for alice\r\n.\r\n");
    }

    [TestMethod]
    public async Task ResetAndSnapshotServer_NamingAStoreTheServerDoesNotHold_AreErrors()
    {
        await using var host = await StartMailHostAsync();

        var reset = await CallAsync(host.ResetServer, """{"server_id": "s1", "stores": ["keyspace"]}""");
        var snapshot = await CallAsync(host.SnapshotServer, """{"server_id": "s1", "stores": ["keyspace"]}""");

        StoreToolsTests.AssertFailure(reset, "Keyspace: This instance does not hold this store.");
        StoreToolsTests.AssertFailure(snapshot, "Keyspace: This instance does not hold this store.");
    }

    [TestMethod]
    public async Task RestoreServer_NamingAStoreTheSnapshotDoesNotHold_IsAnError()
    {
        await using var host = await StartMailHostAsync();
        await CallAsync(host.SnapshotServer, """{"server_id": "s1", "stores": ["mail"]}""");

        var restore = await CallAsync(host.RestoreServer, """{"server_id": "s1", "snapshot_id": "p1", "stores": ["accounts"]}""");

        StoreToolsTests.AssertFailure(restore, "Accounts: The snapshot does not hold this store.");
    }

    [TestMethod]
    [TestCategory("Integration")]
    public async Task ResetServer_NamingAccountsOnAServerWithADataDirectory_ResetsThem()
    {
        var directory = Directory.CreateTempSubdirectory("surl-mcp-store-set-");
        try
        {
            await using var host = new McpTestHost(new SurlMcpHostSettings { Root = directory.FullName });
            var started = await CallAsync(
                host.StartServer,
                $$"""{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--directory", {{JsonSerializer.Serialize(directory.FullName)}}]}""");
            Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
            await CallAsync(host.AddAccount, """{"server_id": "s1", "user": "bob", "password": "pw"}""");

            var reset = await CallAsync(host.ResetServer, """{"server_id": "s1", "stores": ["accounts"]}""");
            var again = await CallAsync(host.AddAccount, """{"server_id": "s1", "user": "bob", "password": "pw"}""");

            StoreToolsTests.AssertResult(reset, """{"server_id":"s1"}""");
            StoreToolsTests.AssertResult(again, """{"user":"bob"}""");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow("reset_server")]
    [DataRow("snapshot_server")]
    [DataRow("restore_server")]
    public void InputSchema_HoldsTheSharedStoresProperty(string toolName)
    {
        using var schema = JsonDocument.Parse(toolName switch { ResetServerTool.Name => ResetServerTool.InputSchema, SnapshotServerTool.Name => SnapshotServerTool.InputSchema, _ => RestoreServerTool.InputSchema });
        var stores = schema.RootElement.GetProperty("properties").GetProperty("stores");

        Assert.AreEqual("array", stores.GetProperty("type").GetString());
        Assert.AreEqual(1, stores.GetProperty("minItems").GetInt32());
        CollectionAssert.AreEqual(
            new[] { "content", "mail", "bus", "accounts", "keyspace", "directory", "zones", "exchanges", "sessions", "producers", "uploads", "proxy_accounts", "tls_srp_accounts" },
            stores.GetProperty("items").GetProperty("enum").EnumerateArray().Select(name => name.GetString()).ToArray());
        Assert.DoesNotContain("stores", schema.RootElement.GetProperty("required").EnumerateArray().Select(name => name.GetString()).ToArray());
    }

    [TestMethod]
    public void InputSchema_StoresEnum_IsTheSameAsTheEventToolsStoreEnum()
    {
        using var schema = JsonDocument.Parse(GetEventsTool.InputSchema);
        var eventStores = schema.RootElement.GetProperty("properties").GetProperty("store").GetProperty("enum").EnumerateArray().Select(name => name.GetString());
        using var resetSchema = JsonDocument.Parse(ResetServerTool.InputSchema);
        var stores = resetSchema.RootElement.GetProperty("properties").GetProperty("stores").GetProperty("items").GetProperty("enum").EnumerateArray().Select(name => name.GetString());

        CollectionAssert.AreEqual(eventStores.ToArray(), stores.ToArray());
    }

    [TestMethod]
    [DataRow("only the named stores are reset and every other store keeps its contents")]
    [DataRow("mail follows the accounts when exactly one of mail and accounts is named")]
    [DataRow("content and uploads are named separately")]
    [DataRow("a store the server does not hold is refused and nothing changes")]
    public void ResetDescription_SaysWhatASetDoes(string phrase) => StringAssert.Contains(ResetServerTool.Description, phrase);

    [TestMethod]
    [DataRow("only the named stores are copied, and restore_server can put back only those")]
    [DataRow("a store the server does not hold is refused")]
    [DataRow("content and uploads are named separately")]
    public void SnapshotDescription_SaysWhatASetDoes(string phrase) => StringAssert.Contains(SnapshotServerTool.Description, phrase);

    [TestMethod]
    [DataRow("Without `stores`, a restore puts back the stores its snapshot holds")]
    [DataRow("only the named stores are put back and every other store keeps its contents")]
    [DataRow("mail follows the accounts when exactly one of mail and accounts is named")]
    [DataRow("content and uploads are named separately")]
    [DataRow("a store the server or the snapshot does not hold is refused and nothing changes")]
    public void RestoreDescription_SaysWhatASetDoes(string phrase) => StringAssert.Contains(RestoreServerTool.Description, phrase);

    private async Task SeedAndAddBobAsync(McpTestHost host)
    {
        await CallAsync(host.SeedMail, $$"""{"server_id": "s1", "to": "alice@x", "message": {{JsonSerializer.Serialize(SeededMail)}}}""");
        await CallAsync(host.AddAccount, """{"server_id": "s1", "user": "bob", "password": "pw"}""");
    }

    private async Task<McpTestHost> StartMailHostAsync()
    {
        var host = new McpTestHost();
        var started = await CallAsync(
            host.StartServer,
            """{"listen_urls": ["pop3://127.0.0.1:0"], "arguments": ["--user", "alice:secret", "--allow-plaintext-auth"]}""");
        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        return host;
    }

    private Task<McpToolResult> CallAsync(McpTool tool, string arguments) =>
        McpTestHost.CallAsync(tool, arguments, TestContext.CancellationToken);

    private async Task<string> ServeAsync(McpTestHost host, string clientText)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(clientText));
        host.Seams.ListenerFactory.Accept("pop3", connection);
        await connection.Disposed.WaitAsync(ExchangeTimeLimit, TestContext.CancellationToken);
        return Encoding.ASCII.GetString(connection.WrittenToClient);
    }
}
