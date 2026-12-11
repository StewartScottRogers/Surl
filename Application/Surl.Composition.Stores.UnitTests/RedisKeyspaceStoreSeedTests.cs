using System.Text;
using Surl.Core;
using Surl.Extended.Protocol.Redis;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The Redis keyspace under whole-instance seed, reset, snapshot and restore (ADR-0158 decisions 3 to 5; BL-1161),
/// over a <see cref="TestStoreInstance"/> that serves no Redis listener; what a Redis client reads back is
/// <c>RedisKeyspaceStoreTests</c> in Composition.UnitTests.
/// </summary>
[TestClass]
public sealed class RedisKeyspaceStoreSeedTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Stores_ResetAsync_KeepsAKeySeededToBeKeptAndDropsOneSeededWithoutTheFlag()
    {
        await using var running = Create();
        await running.Stores.SeedKeyAsync(0, "kept"u8.ToArray(), "yes"u8.ToArray(), null, keepOnReset: true, TestContext.CancellationToken);
        await running.Stores.SeedKeyAsync(0, "dropped"u8.ToArray(), "no"u8.ToArray(), null, TestContext.CancellationToken);

        await running.Stores.ResetAsync(StoreKind.Keyspace, TestContext.CancellationToken);

        CollectionAssert.AreEqual("yes"u8.ToArray(), running.Stores.ReadKey(0, "kept"u8.ToArray()).Value!.Value!.Value.ToArray());
        Assert.AreEqual(ComposedReadOutcome.NotFound, running.Stores.ReadKey(0, "dropped"u8.ToArray()).Outcome);
    }

    [TestMethod]
    public async Task Stores_TakeSnapshotAsync_CountsTheKeyspaceAgainstTheSnapshotBound()
    {
        await using var running = Create();
        await running.Stores.SeedKeyAsync(0, Encoding.ASCII.GetBytes("key"), new byte[100], null, TestContext.CancellationToken);

        var snapshot = await running.Stores.TakeSnapshotAsync(StoreKind.Keyspace, TestContext.CancellationToken);
        var bounded = TestComposedStores.Create(
            running.Stores.Content,
            running.Stores.MetadataIndex,
            running.Stores.Mail,
            running.Stores.Bus,
            running.Stores.Accounts,
            maxSnapshotBytes: 50,
            additionalRegistrations: [RedisKeyspaceStoreRegistration.For(KeyspaceWith(100))]);
        var refusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => bounded.TakeSnapshotAsync(TestContext.CancellationToken));

        Assert.AreEqual(103, snapshot.ByteCount);
        Assert.AreEqual(StoreName.Keyspace, refusal.Store);
    }

    [TestMethod]
    public async Task Stores_SeedResetAndRestore_PublishTheirChangesOnTheInstancesStream()
    {
        await using var running = Create();
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await running.Stores.SeedKeyAsync(0, Encoding.ASCII.GetBytes("k"), Encoding.ASCII.GetBytes("v"), null, TestContext.CancellationToken);
        var snapshot = await running.Stores.TakeSnapshotAsync(StoreKind.Keyspace, TestContext.CancellationToken);
        await running.Stores.ResetAsync(StoreKind.Keyspace, TestContext.CancellationToken);
        await running.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        List<StoreChangeName> changes = [];
        while (subscription.TryRead(out var surlEvent))
        {
            changes.Add(((StoreChangedEvent)surlEvent!).Change);
        }

        CollectionAssert.AreEqual(new StoreChangeName[] { StoreChange.Seeded, StoreChange.Reset, StoreChange.Restored }, changes);
    }

    [TestMethod]
    public async Task Stores_SeedKeyAsync_RefusesACancelledTokenAndAnInstanceWithoutRedis()
    {
        await using var running = Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var without = TestComposedStores.Create(
            running.Stores.Content, running.Stores.MetadataIndex, running.Stores.Mail, running.Stores.Bus, running.Stores.Accounts);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => running.Stores.SeedKeyAsync(0, new byte[1], new byte[1], null, cancelled.Token));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => without.SeedKeyAsync(0, new byte[1], new byte[1], null, TestContext.CancellationToken));
    }

    private static RedisKeyspace KeyspaceWith(int valueBytes)
    {
        var keyspace = new RedisKeyspace(TimeProvider.System, DiscardingSurlEventPublisher.Instance);
        keyspace.SeedKey(0, new byte[] { 1 }, new byte[valueBytes]);
        return keyspace;
    }

    private static TestStoreInstance Create() => TestStoreInstance.Create(allowAnonymous: true, withKeyspace: true);
}
