using Surl.Authentication;
using Surl.Cli;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A started server's data directory keeps no content store the controls may reset: its accounts and sessions are
/// controllable and a set naming content is refused (ADR-0195 decisions 2, 3 and 8; BL-2291).
/// </summary>
[TestClass]
public sealed class ComposedStoresDataDirectoryTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task WithADataDirectory_AccountsAndSessionsAreControllableAndASetNamingContentIsRefused()
    {
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        disk.CreateDirectory(Path.GetFullPath("served"));
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "-u", "alice:secret", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { DataDirectoryFileSystem = disk, AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        var stores = serving.Stores;
        stores.AddAccount(new Account("bob", "builder"));
        StoreName[] named = [StoreName.Sessions, StoreName.Accounts];
        StoreName[] namingContent = [StoreName.Accounts, StoreName.Content];

        var snapshot = await stores.TakeSnapshotAsync(named, TestContext.CancellationToken);
        await stores.ResetAsync(named, TestContext.CancellationToken);
        var afterReset = stores.Accounts.UserNames.ToArray();
        var bobAfterReset = stores.ListMailboxes("bob").Outcome;
        await stores.RestoreAsync(snapshot, named, TestContext.CancellationToken);
        var resetRefusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => stores.ResetAsync(namingContent, TestContext.CancellationToken));
        var snapshotRefusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => stores.TakeSnapshotAsync(namingContent, TestContext.CancellationToken));
        var restoreRefusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => stores.RestoreAsync(snapshot, namingContent, TestContext.CancellationToken));

        CollectionAssert.AreEqual(new[] { StoreName.Accounts, StoreName.Sessions }, snapshot.StoreNames.ToArray());
        CollectionAssert.AreEqual(new[] { "alice" }, afterReset);
        Assert.AreEqual(ComposedReadOutcome.NotFound, bobAfterReset);
        Assert.AreEqual(ComposedReadOutcome.Found, stores.ListMailboxes("bob").Outcome);
        CollectionAssert.AreEqual(new[] { "alice", "bob" }, stores.Accounts.UserNames.ToArray());
        Assert.AreEqual(StoreName.Content, resetRefusal.Store);
        StringAssert.StartsWith(resetRefusal.Message, "Content: the store could not be reset. ");
        Assert.AreEqual(StoreName.Content, snapshotRefusal.Store);
        Assert.AreEqual("Content: The snapshot does not hold this store.", restoreRefusal.Message);
    }
}
