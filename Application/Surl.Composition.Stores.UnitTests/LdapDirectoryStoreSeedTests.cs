using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The LDAP directory under whole-instance seed, reset, snapshot and restore (ADR-0158 decisions 3 to 6; BL-1163),
/// over a <see cref="TestStoreInstance"/> that serves no LDAP listener; the searches a served directory answers are
/// <c>LdapDirectoryStoreTests</c> in Composition.UnitTests.
/// </summary>
[TestClass]
public sealed class LdapDirectoryStoreSeedTests
{
    private const string SeedLdif = "dn: dc=example,dc=com\nobjectClass: domain\ndc: example\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Stores_ResetAsync_KeepsAnEntrySeededToBeKeptAndDropsOneSeededWithoutTheFlag()
    {
        await using var running = Create();
        await running.Stores.SeedEntriesAsync(SeedLdif, keepOnReset: true, TestContext.CancellationToken);
        await running.Stores.SeedEntriesAsync(
            "dn: ou=dropped,dc=example,dc=com\nobjectClass: organizationalUnit\nou: dropped\n", TestContext.CancellationToken);

        await running.Stores.ResetAsync(StoreKind.Directory, TestContext.CancellationToken);

        var ldif = running.Stores.ReadDirectoryLdif().Value!;
        StringAssert.Contains(ldif, "dn: dc=example,dc=com\n");
        Assert.IsFalse(ldif.Contains("ou=dropped", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Stores_SeedResetAndRestore_PublishTheirChangesOnTheInstancesStream()
    {
        await using var running = Create();
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await running.Stores.SeedEntriesAsync(SeedLdif, TestContext.CancellationToken);
        var snapshot = await running.Stores.TakeSnapshotAsync(StoreKind.Directory, TestContext.CancellationToken);
        await running.Stores.ResetAsync(StoreKind.Directory, TestContext.CancellationToken);
        await running.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        List<StoreChangeName> changes = [];
        while (subscription.TryRead(out var surlEvent))
        {
            changes.Add(((StoreChangedEvent)surlEvent!).Change);
        }

        CollectionAssert.AreEqual(new StoreChangeName[] { StoreChange.Seeded, StoreChange.Reset, StoreChange.Restored }, changes);
    }

    [TestMethod]
    public async Task Stores_SeedEntriesAsync_RefusesBadLdifAndACancelledToken()
    {
        await using var running = Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => running.Stores.SeedEntriesAsync("dn: dc=x\nchangetype: delete\n", TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => running.Stores.SeedEntriesAsync(SeedLdif, cancelled.Token));
    }

    [TestMethod]
    public async Task SeedEntriesAsync_AnInstanceWithoutADirectory_IsRefused()
    {
        await using var running = Create();
        var stores = TestComposedStores.Create(
            running.Stores.Content, running.Stores.MetadataIndex, running.Stores.Mail, running.Stores.Bus, running.Stores.Accounts);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => stores.SeedEntriesAsync(SeedLdif, TestContext.CancellationToken));
    }

    private static TestStoreInstance Create() => TestStoreInstance.Create(allowAnonymous: true, withDirectory: true);
}
