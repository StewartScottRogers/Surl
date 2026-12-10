using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2486: any held store's operations by store and operation name (ADR-0200, decision 5).
public sealed partial class SurlServerTests
{
    private static Dictionary<string, StoreArgumentValue> StoreArguments(params (string Name, StoreArgumentValue Value)[] given) =>
        given.ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.Ordinal);

    private async Task<SurlServer> StartForStoreOperationsAsync() =>
        await SurlServer.StartAsync(StoreOptions(Http), new ApiTestSeams().Host, TestContext.CancellationToken);

    [TestMethod]
    public async Task DescribeStores_AStartedServer_ListsTheContentAndMailOperations()
    {
        await using var server = await StartForStoreOperationsAsync();

        var stores = server.DescribeStores();

        var content = stores.Single(store => store.Store == StoreName.Content);
        var mail = stores.Single(store => store.Store == StoreName.Mail);
        CollectionAssert.IsSubsetOf(new[] { "put_file", "read_file", "list_folder" }, content.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.IsSubsetOf(new[] { "deliver", "list_messages" }, mail.Operations.Select(operation => operation.Name).ToArray());
    }

    [TestMethod]
    public async Task GetHeldStoreNames_AStartedServer_ListsContentAndMailAndAStoppedServerThrows()
    {
        var server = await StartForStoreOperationsAsync();

        var names = server.GetHeldStoreNames();
        await server.DisposeAsync();

        CollectionAssert.IsSubsetOf(new[] { StoreName.Content, StoreName.Mail }, names.ToArray());
        Assert.Throws<ObjectDisposedException>(() => server.GetHeldStoreNames());
    }

    [TestMethod]
    public async Task RunStoreOperationAsync_ContentPutReadAndList_GiveTheirResults()
    {
        await using var server = await StartForStoreOperationsAsync();
        var token = TestContext.CancellationToken;

        var put = await server.RunStoreOperationAsync(StoreName.Content, "put_file", StoreArguments(("request_path", StoreArgumentValue.Text("/docs/a.txt")), ("contents", StoreArgumentValue.Bytes("abc"u8.ToArray()))), token);
        var read = await server.RunStoreOperationAsync(StoreName.Content, "read_file", StoreArguments(("request_path", StoreArgumentValue.Text("/docs/a.txt"))), token);
        var list = await server.RunStoreOperationAsync(StoreName.Content, "list_folder", StoreArguments(("request_path", StoreArgumentValue.Text("/docs")), ("limit", StoreArgumentValue.Integer(10))), token);

        Assert.AreEqual("written", put.Json.GetProperty("outcome").GetString());
        Assert.AreEqual(StoreOperationKind.Seed, put.Kind);
        Assert.AreEqual(StoreName.Content, put.Store);
        Assert.AreEqual("put_file", put.Operation);
        Assert.AreEqual(StoreOperationKind.Read, read.Kind);
        Assert.AreEqual("abc", Encoding.UTF8.GetString(Convert.FromBase64String(read.Json.GetProperty("contents").GetString()!)));
        Assert.AreEqual(StoreOperationKind.List, list.Kind);
        StringAssert.Contains(list.Json.GetRawText(), "a.txt");
    }

    [TestMethod]
    public async Task RunStoreOperationAsync_MailDeliver_IsReadBackThroughTheTypedMailRead()
    {
        await using var server = await StartForStoreOperationsAsync();
        var token = TestContext.CancellationToken;

        await server.RunStoreOperationAsync(StoreName.Mail, "deliver", StoreArguments(("recipient", StoreArgumentValue.Text("alice@x")), ("message", StoreArgumentValue.Bytes(Encoding.ASCII.GetBytes(SeededMail)))), token);

        var page = await server.Mail.ListMessagesAsync("alice", "INBOX", 0, 100, token);
        var message = await server.Mail.ReadMessageAsync("alice", "INBOX", page.Messages.Single().Uid, token);
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes(SeededMail), message.Bytes.ToArray());
        var listed = await server.RunStoreOperationAsync(StoreName.Mail, "list_messages", StoreArguments(("owner", StoreArgumentValue.Text("alice")), ("mailbox", StoreArgumentValue.Text("INBOX"))), token);
        StringAssert.Contains(listed.Json.GetRawText(), page.Messages.Single().Uid.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public async Task RunStoreOperationAsync_AnUnknownStoreAndAnUnknownOperation_ThrowSurlNotFoundException()
    {
        await using var server = await StartForStoreOperationsAsync();
        var token = TestContext.CancellationToken;

        var store = await Assert.ThrowsAsync<SurlNotFoundException>(() => server.RunStoreOperationAsync(new StoreName("calendar"), "x", null, token));
        var operation = await Assert.ThrowsAsync<SurlNotFoundException>(() => server.RunStoreOperationAsync(StoreName.Content, "nope", null, token));

        Assert.AreEqual("no store named 'calendar' is held by this instance", store.Message);
        Assert.AreEqual("the store 'content' has no operation 'nope'", operation.Message);
    }

    [TestMethod]
    public async Task RunStoreOperationAsync_ABadArgument_ThrowsArgumentException()
    {
        await using var server = await StartForStoreOperationsAsync();

        var missing = await Assert.ThrowsAsync<ArgumentException>(() => server.RunStoreOperationAsync(StoreName.Content, "read_file", null, TestContext.CancellationToken));

        Assert.AreEqual("missing required argument 'request_path'", missing.Message);
    }

    [TestMethod]
    public async Task RunStoreOperationAsync_AStoreRefusal_ThrowsSurlStoreOperationRefusedException()
    {
        await using var server = await StartForStoreOperationsAsync();

        var refused = await Assert.ThrowsAsync<SurlStoreOperationRefusedException>(() => server.RunStoreOperationAsync(
            StoreName.Mail, "read_message", StoreArguments(("owner", StoreArgumentValue.Text("alice")), ("mailbox", StoreArgumentValue.Text("INBOX")), ("uid", StoreArgumentValue.Integer(99))), TestContext.CancellationToken));

        Assert.AreEqual(StoreName.Mail, refused.Store);
        Assert.AreEqual("read_message", refused.Operation);
        StringAssert.StartsWith(refused.Message, "mail: read_message was refused: ");
        StringAssert.EndsWith(refused.Message, refused.Refusal);
    }

    [TestMethod]
    public async Task DescribeStoresAndRunStoreOperationAsync_AStoppedServer_ThrowObjectDisposedException()
    {
        var server = await StartForStoreOperationsAsync();
        await server.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => server.DescribeStores());
        await Assert.ThrowsAsync<ObjectDisposedException>(() => server.RunStoreOperationAsync(StoreName.Content, "read_file", null, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task RunStoreOperationAsync_ANullOperationName_ThrowsArgumentNullException()
    {
        await using var server = await StartForStoreOperationsAsync();

        await Assert.ThrowsAsync<ArgumentNullException>(() => server.RunStoreOperationAsync(StoreName.Content, null!, null, TestContext.CancellationToken));
    }
}

