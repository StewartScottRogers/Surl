using Surl.Extended.Protocol.Memcached;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>The <c>memcached</c> store (ADR-0234 decision 11): reset, snapshot and restore over the composed items.</summary>
[TestClass]
public sealed class MemcachedItemsStoreRegistrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void For_NullItems_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => MemcachedItemsStoreRegistration.For(null!));

    [TestMethod]
    public async Task For_Items_ResetsSnapshotsAndRestoresThemUnderTheStoreNameMemcached()
    {
        var items = new MemcachedItems(TimeProvider.System, new SilentEvents());
        var store = MemcachedItemsStoreRegistration.For(items);
        items.SeedItem("k"u8.ToArray(), "value"u8.ToArray());

        var snapshot = await store.TakeSnapshotAsync(MemcachedItems.MaxByteCount, TestContext.CancellationToken);
        await store.ResetAsync(TestContext.CancellationToken);
        var countAfterReset = items.ItemCount;
        await snapshot.RestoreAsync(TestContext.CancellationToken);

        Assert.AreEqual(MemcachedItems.StoreName, store.Name);
        Assert.AreSame(items, store.Subject);
        Assert.IsNull(store.FolderName);
        Assert.AreEqual(6, snapshot.ByteCount);
        Assert.AreEqual(0, countAfterReset);
        Assert.AreEqual(1, items.ItemCount);
    }

    private sealed class SilentEvents : ISurlEventPublisher
    {
        public bool IsPublishingBytes => false;

        public void Publish(SurlEvent surlEvent)
        {
        }
    }
}
