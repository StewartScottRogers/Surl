using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2292: resetting, snapshotting and restoring a chosen set of a running server's stores (ADR-0195, decision 8),
// each proved by a fake HTTP client that reads the content store and logs in against the accounts.
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task ResetAsync_OfOneStore_LeavesTheOtherStoresSeed()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(StoreOptions(Http), seams.Host, TestContext.CancellationToken);
        await SeedFileAndAccountAsync(server);

        await server.ResetAsync([StoreKind.Content], TestContext.CancellationToken);
        var responseToTheKeptAccount = await ServeAsync(seams, "http", HttpGet("/a.txt", "bob:builder"));

        StringAssert.StartsWith(responseToTheKeptAccount, "HTTP/1.1 404 ");
    }

    [TestMethod]
    public async Task SnapshotAsync_OfASet_HoldsThoseStoresAloneAndItsRestoreLeavesTheOthers()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(StoreOptions(Http), seams.Host, TestContext.CancellationToken);
        await SeedFileAndAccountAsync(server);

        var snapshot = await server.SnapshotAsync([StoreKind.Content], TestContext.CancellationToken);
        await server.Files.DeleteAsync("/a.txt");
        server.Accounts.Add("carol", "c");
        await server.RestoreAsync(snapshot, TestContext.CancellationToken);
        var seededFile = await ServeAsync(seams, "http", HttpGet("/a.txt", "carol:c"));

        CollectionAssert.AreEqual(new[] { StoreKind.Content }, snapshot.Stores.ToArray());
        StringAssert.StartsWith(seededFile, "HTTP/1.1 200 OK\r\n");
        StringAssert.EndsWith(seededFile, "seeded file");
    }

    [TestMethod]
    public async Task SnapshotAsync_OfStoresNamedOutOfOrder_ListsThemInTheOrderTaken()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);

        var snapshot = await server.SnapshotAsync(
            [StoreKind.Accounts, StoreKind.Content, StoreKind.Accounts], TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { StoreKind.Content, StoreKind.Accounts }, snapshot.Stores.ToArray());
    }

    [TestMethod]
    public async Task RestoreAsync_OfASetFromAWholeSnapshot_RestoresThoseStoresAlone()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(StoreOptions(Http), seams.Host, TestContext.CancellationToken);
        await SeedFileAndAccountAsync(server);

        var whole = await server.SnapshotAsync(TestContext.CancellationToken);
        await server.ResetAsync(TestContext.CancellationToken);
        await server.RestoreAsync(whole, [StoreKind.Content], TestContext.CancellationToken);
        var seededFile = await ServeAsync(seams, "http", HttpGet("/a.txt", "alice:secret"));
        var addedAccount = await ServeAsync(seams, "http", HttpGet("/a.txt", "bob:builder"));

        CollectionAssert.AreEqual(
            new[] { StoreKind.Content, StoreKind.Mail, StoreKind.Bus, StoreKind.Accounts },
            whole.Stores.Take(4).ToArray());
        StringAssert.EndsWith(seededFile, "seeded file");
        StringAssert.StartsWith(addedAccount, "HTTP/1.1 401 ");
    }

    [TestMethod]
    public async Task ResetAsync_AccountsOnADataDirectory_ResetsAndRestoresThemWhileAWholeResetIsRefused()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.DataDirectory = "served";
        options.Accounts.Add(new SurlAccount("alice", "secret"));
        options.AllowPlaintextAuthentication = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        server.Accounts.Add("bob", "builder");
        var snapshot = await server.SnapshotAsync([StoreKind.Accounts], TestContext.CancellationToken);

        await server.ResetAsync([StoreKind.Accounts], TestContext.CancellationToken);
        var afterReset = await ServeAsync(seams, "http", HttpGet("/none.txt", "bob:builder"));
        await server.RestoreAsync(snapshot, [StoreKind.Accounts], TestContext.CancellationToken);
        var afterRestore = await ServeAsync(seams, "http", HttpGet("/none.txt", "bob:builder"));
        var whole = await Assert.ThrowsAsync<InvalidOperationException>(() => server.ResetAsync(TestContext.CancellationToken));

        StringAssert.StartsWith(afterReset, "HTTP/1.1 401 ");
        StringAssert.StartsWith(afterRestore, "HTTP/1.1 404 ");
        StringAssert.StartsWith(whole.Message, "Content: ");
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestoreAsync_AStoreTheServerDoesNotHold_ThrowInvalidOperationException()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);
        var token = TestContext.CancellationToken;
        var whole = await server.SnapshotAsync(token);
        IReadOnlyCollection<StoreKind> notHeld = [StoreKind.Keyspace];

        var reset = await Assert.ThrowsAsync<InvalidOperationException>(() => server.ResetAsync(notHeld, token));
        var snapshot = await Assert.ThrowsAsync<InvalidOperationException>(() => server.SnapshotAsync(notHeld, token));
        var restore = await Assert.ThrowsAsync<InvalidOperationException>(() => server.RestoreAsync(whole, notHeld, token));

        Assert.AreEqual("Keyspace: This instance does not hold this store.", reset.Message);
        Assert.AreEqual(reset.Message, snapshot.Message);
        Assert.AreEqual(reset.Message, restore.Message);
    }

    [TestMethod]
    public async Task RestoreAsync_AStoreTheSnapshotDoesNotHold_ThrowsInvalidOperationException()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);
        var snapshot = await server.SnapshotAsync([StoreKind.Content], TestContext.CancellationToken);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => server.RestoreAsync(snapshot, [StoreKind.Mail], TestContext.CancellationToken));

        Assert.AreEqual("Mail: The snapshot does not hold this store.", refused.Message);
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestoreAsync_AnEmptySet_ThrowArgumentException()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);
        var token = TestContext.CancellationToken;
        var whole = await server.SnapshotAsync(token);
        IReadOnlyCollection<StoreKind> none = [];

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => server.ResetAsync(none, token));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => server.SnapshotAsync(none, token));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => server.RestoreAsync(whole, none, token));
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestoreAsync_NullArguments_ThrowArgumentNullException()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);
        var token = TestContext.CancellationToken;
        var whole = await server.SnapshotAsync(token);
        IReadOnlyCollection<StoreKind> stores = [StoreKind.Content];

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ResetAsync((IReadOnlyCollection<StoreKind>)null!, token));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.SnapshotAsync((IReadOnlyCollection<StoreKind>)null!, token));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.RestoreAsync(whole, (IReadOnlyCollection<StoreKind>)null!, token));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.RestoreAsync(null!, stores, token));
    }

    [TestMethod]
    public async Task RestoreAsync_OfASetFromAnotherServersSnapshot_ThrowsArgumentException()
    {
        var seams = new ApiTestSeams();
        await using var first = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);
        await using var second = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);
        var snapshot = await first.SnapshotAsync(TestContext.CancellationToken);

        var exception = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => second.RestoreAsync(snapshot, [StoreKind.Content], TestContext.CancellationToken));

        Assert.AreEqual("snapshot", exception.ParamName);
    }

    // A file /a.txt and an account bob:builder, neither given at start.
    private async Task SeedFileAndAccountAsync(SurlServer server)
    {
        await server.Files.PutAsync("/a.txt", "seeded file"u8.ToArray(), TestContext.CancellationToken);
        server.Accounts.Add("bob", "builder");
    }
}
