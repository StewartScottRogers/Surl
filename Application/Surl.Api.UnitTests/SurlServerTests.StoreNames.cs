using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2464: Surl.Api names stores by StoreName beside StoreKind, and keeps every StoreKind member (ADR-0200, decision 1).
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task ResetSnapshotAndRestoreAsync_AStoreNameTheServerDoesNotHold_ThrowInvalidOperationException()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);
        var token = TestContext.CancellationToken;
        var whole = await server.SnapshotAsync(token);
        IReadOnlyCollection<StoreName> notHeld = [new StoreName("calendar")];

        var reset = await Assert.ThrowsAsync<InvalidOperationException>(() => server.ResetAsync(notHeld, token));
        var snapshot = await Assert.ThrowsAsync<InvalidOperationException>(() => server.SnapshotAsync(notHeld, token));
        var restore = await Assert.ThrowsAsync<InvalidOperationException>(() => server.RestoreAsync(whole, notHeld, token));

        Assert.AreEqual("calendar: This instance does not hold this store.", reset.Message);
        Assert.AreEqual(reset.Message, snapshot.Message);
        Assert.AreEqual(reset.Message, restore.Message);
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestoreAsync_AStoreNameAndAStoreKind_ReachTheSameStore()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(StoreOptions(Http), seams.Host, TestContext.CancellationToken);
        var token = TestContext.CancellationToken;
        await SeedFileAndAccountAsync(server);

        var byName = await server.SnapshotAsync([StoreName.Content], token);
        var byKind = await server.SnapshotAsync([StoreKind.Content], token);
        await server.Files.DeleteAsync("/a.txt");
        await server.RestoreAsync(byName, [StoreName.Content], token);
        var restoredByName = await ServeAsync(seams, "http", HttpGet("/a.txt", "bob:builder"));
        await server.ResetAsync([StoreName.Content], token);
        var resetByName = await ServeAsync(seams, "http", HttpGet("/a.txt", "bob:builder"));

        CollectionAssert.AreEqual(new[] { StoreName.Content }, byName.StoreNames.ToArray());
        CollectionAssert.AreEqual(byKind.StoreNames.ToArray(), byName.StoreNames.ToArray());
        CollectionAssert.AreEqual(new[] { StoreKind.Content }, byName.Stores.ToArray());
        StringAssert.EndsWith(restoredByName, "seeded file");
        StringAssert.StartsWith(resetByName, "HTTP/1.1 404 ");
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestoreAsync_CollectionExpressionsOfStoreKindMembers_StillResolveToTheStoreKindOverloads()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(StoreOptions(Http), seams.Host, TestContext.CancellationToken);
        var token = TestContext.CancellationToken;

        await server.ResetAsync([StoreKind.Mail, StoreKind.Accounts], token);
        var snapshot = await server.SnapshotAsync([StoreKind.Mail, StoreKind.Accounts], token);
        await server.RestoreAsync(snapshot, [StoreKind.Mail, StoreKind.Accounts], token);

        CollectionAssert.AreEqual(new[] { StoreKind.Mail, StoreKind.Accounts }, snapshot.Stores.ToArray());
        CollectionAssert.AreEqual(new[] { StoreName.Mail, StoreName.Accounts }, snapshot.StoreNames.ToArray());
    }

    [TestMethod]
    public async Task RestoreAsync_AStoreNameSnapshotFromAnotherServer_ThrowsArgumentException()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, TestContext.CancellationToken);
        await using var other = await SurlServer.StartAsync(ApiTestSeams.Options(Http), new ApiTestSeams().Host, TestContext.CancellationToken);
        var snapshot = await other.SnapshotAsync([StoreName.Content], TestContext.CancellationToken);

        var refused = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => server.RestoreAsync(snapshot, [StoreName.Content], TestContext.CancellationToken));

        Assert.AreEqual("snapshot", refused.ParamName);
    }

    [TestMethod]
    public void SurlEventQuery_StoreAndStoreName_BothGivenMustBothMatch()
    {
        var exchange = SurlEventFactsTests.SmtpExchange();
        exchange.Note(new StoreChangedEvent(StoreKind.Mail, StoreChange.Delivered, "bob/INBOX/;UID=1", 10, 1));
        var change = new StoreChangedEvent(StoreKind.Mail, StoreChange.Delivered, "bob/INBOX/;UID=1", 10, 1) { Sequence = 1, At = exchange.Started.At };

        var byName = new SurlEventQuery { StoreName = StoreName.Mail };
        var byOtherName = new SurlEventQuery { StoreName = new StoreName("calendar") };
        var byBoth = new SurlEventQuery { Store = StoreKind.Mail, StoreName = StoreName.Mail };
        var byDisagreeing = new SurlEventQuery { Store = StoreKind.Mail, StoreName = StoreName.Bus };
        var byKindOnly = new SurlEventQuery { Store = StoreKind.Bus };

        Assert.IsTrue(exchange.Matches(byName));
        Assert.IsFalse(exchange.Matches(byOtherName));
        Assert.IsTrue(exchange.Matches(byBoth));
        Assert.IsFalse(exchange.Matches(byDisagreeing));
        Assert.IsTrue(SurlEventFacts.Matches(change, exchange, byName));
        Assert.IsFalse(SurlEventFacts.Matches(change, exchange, byOtherName));
        Assert.IsTrue(SurlEventFacts.Matches(change, exchange, byBoth));
        Assert.IsFalse(SurlEventFacts.Matches(change, exchange, byDisagreeing));
        Assert.IsFalse(SurlEventFacts.Matches(change, exchange, byKindOnly));
        Assert.IsTrue(SurlEventFacts.Matches(change, exchange, new SurlEventQuery { Store = StoreKind.Mail }));
        Assert.IsFalse(SurlEventFacts.Matches(new ExchangeEndedEvent(1, 0, 0), exchange, byName));
        Assert.IsFalse(SurlEventFacts.Matches(new ExchangeEndedEvent(1, 0, 0), exchange, byKindOnly));
    }

    [TestMethod]
    public void SurlSeedRefusedException_StoreName_IsTheNameOfStore()
    {
        var refusal = Assert.ThrowsExactly<SurlSeedRefusedException>(() => throw RefusedByTheMailStore());

        Assert.AreEqual(StoreName.Mail, refusal.StoreName);
        Assert.AreEqual(StoreKind.Mail, refusal.Store);
    }

    private static SurlSeedRefusedException RefusedByTheMailStore() => new(StoreKind.Mail, "NoSuchAccount", "Mail for bob");
}
