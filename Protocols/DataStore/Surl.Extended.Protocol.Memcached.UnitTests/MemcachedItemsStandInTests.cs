using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>Seeding, reading, listing, resetting and snapshots of <see cref="MemcachedItems"/> (ADR-0234 decision 11).</summary>
[TestClass]
public sealed class MemcachedItemsStandInTests
{
    private readonly ManualTimeProvider time = new();
    private readonly RecordingSurlEventPublisher events = new();

    [TestMethod]
    public void SeedItem_WithFlagsAndExpiry_IsReadBackAndPublishedAsSeeded()
    {
        var items = Items();

        items.SeedItem(Bytes("k"), Bytes("hello"), 7, TimeSpan.FromMinutes(1));
        var read = items.ReadItem(Bytes("k"))!;

        Assert.AreEqual("k", Text(read.Key));
        Assert.AreEqual("hello", Text(read.Value));
        Assert.AreEqual(7u, read.Flags);
        Assert.AreEqual(1UL, read.Cas);
        Assert.AreEqual(time.GetUtcNow().AddMinutes(1), read.ExpiresAt);
        Assert.AreEqual(1L, items.StoredItemCount);
        var seeded = (StoreChangedEvent)events.Events.Single();
        Assert.AreEqual(StoreChangeName.Seeded, seeded.Change);
        Assert.AreEqual("k", seeded.Name);
        Assert.AreEqual(5L, seeded.ByteCount);
        Assert.IsNull(seeded.ExchangeId);
    }

    [TestMethod]
    public void SeedItem_OverAnItem_ReplacesItAndCopiesWhatItWasGiven()
    {
        var items = Items();
        items.Set(Bytes("k"), 3, 60, Bytes("old"));
        var value = Bytes("new");

        items.SeedItem(Bytes("k"), value);
        value[0] = (byte)'x';
        var read = items.ReadItem(Bytes("k"))!;

        Assert.AreEqual("new", Text(read.Value));
        Assert.AreEqual(0u, read.Flags);
        Assert.IsNull(read.ExpiresAt);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("a b")]
    [DataRow("a\rb")]
    [DataRow("a\nb")]
    public void SeedItem_KeyNoClientCouldSend_IsRefused(string key)
    {
        var items = Items();

        Assert.ThrowsExactly<ArgumentException>(() => items.SeedItem(Bytes(key), Bytes("v")));
        Assert.HasCount(0, events.Events);
    }

    [TestMethod]
    public void SeedItem_AtTheLargestSizesAndExpiries_IsTaken()
    {
        var items = Items();

        items.SeedItem(new string('k', 250).Select(c => (byte)c).ToArray(), new byte[1048576], expiry: TimeSpan.FromDays(365));
        items.SeedItem(Bytes("b"), Bytes("v"), expiry: TimeSpan.FromMilliseconds(1));

        Assert.AreEqual(2, items.ItemCount);
    }

    [TestMethod]
    public void SeedItem_PastASizeOrExpiryLimit_IsRefused()
    {
        var items = Items();

        Assert.ThrowsExactly<ArgumentException>(() => items.SeedItem(new byte[251], Bytes("v")));
        Assert.ThrowsExactly<ArgumentException>(() => items.SeedItem(Bytes("k"), new byte[1048577]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => items.SeedItem(Bytes("k"), Bytes("v"), expiry: TimeSpan.FromMilliseconds(1) - TimeSpan.FromTicks(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => items.SeedItem(Bytes("k"), Bytes("v"), expiry: TimeSpan.FromDays(365) + TimeSpan.FromTicks(1)));
        Assert.HasCount(0, events.Events);
    }

    [TestMethod]
    public void SeedItem_PastABound_IsRefusedChangingNothing()
    {
        var items = new MemcachedItems(time, 0, itemBound: 1, byteBound: 3, events);
        items.SeedItem(Bytes("a"), Bytes("1"));

        Assert.ThrowsExactly<InvalidOperationException>(() => items.SeedItem(Bytes("b"), Bytes("1")));
        Assert.ThrowsExactly<InvalidOperationException>(() => items.SeedItem(Bytes("a"), Bytes("123")));

        Assert.AreEqual("1", Text(items.ReadItem(Bytes("a"))!.Value));
        Assert.HasCount(1, events.Events);
    }

    [TestMethod]
    public void SeedItem_PastTheBoundsOfWhatAResetWritesBack_IsRefused()
    {
        var items = new MemcachedItems(time, 0, itemBound: 2, byteBound: 6, events);
        items.SeedItem(Bytes("a"), Bytes("11"), keepOnReset: true);
        items.Delete(Bytes("a"));

        Assert.ThrowsExactly<InvalidOperationException>(() => items.SeedItem(Bytes("b"), Bytes("111"), keepOnReset: true));
        items.SeedItem(Bytes("b"), Bytes("11"), keepOnReset: true);
        items.Delete(Bytes("b"));
        Assert.ThrowsExactly<InvalidOperationException>(() => items.SeedItem(Bytes("c"), Array.Empty<byte>(), keepOnReset: true));
        items.SeedItem(Bytes("c"), Array.Empty<byte>());
        items.SeedItem(Bytes("a"), Bytes("22"), keepOnReset: true);
        items.Reset();

        Assert.AreEqual(2, items.ItemCount);
        Assert.AreEqual("22", Text(items.ReadItem(Bytes("a"))!.Value));
    }

    [TestMethod]
    public void SeedItem_OverAnExpiredItem_PublishesItsRemovalFirst()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 1, Bytes("v"));
        time.Advance(TimeSpan.FromSeconds(1));

        items.SeedItem(Bytes("k"), Bytes("v"));

        CollectionAssert.AreEqual(
            new[] { StoreChangeName.Written, StoreChangeName.Deleted, StoreChangeName.Seeded },
            events.Events.Cast<StoreChangedEvent>().Select(change => change.Change).ToArray());
    }

    [TestMethod]
    public void ReadAndList_ExpiredOrFlushedItems_PublishNothingAndRemoveNothing()
    {
        var items = new MemcachedItems(time, 0, itemBound: 10, byteBound: 100, events);
        items.Set(Bytes("k"), 0, 1, Bytes("v"));
        items.Set(Bytes("l"), 0, 0, Bytes("v"));
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.IsNull(items.ReadItem(Bytes("k")));
        Assert.IsNull(items.ReadItem(Bytes("absent")));
        Assert.HasCount(1, items.ListItems("*", default, 10).Items);
        items.FlushAll(10, 2);
        time.Advance(TimeSpan.FromSeconds(10));
        Assert.IsNull(items.ReadItem(Bytes("l")));
        Assert.HasCount(0, items.ListItems("*", default, 10).Items);
        Assert.AreEqual(0, items.ItemCount);
        Assert.AreEqual(0, items.TakeSnapshot().ByteCount);

        Assert.HasCount(2, events.Events);
        items.Get(Bytes("l"), 3);
        Assert.HasCount(3, events.Events);
    }

    [TestMethod]
    public void ReadItem_TheBytesItGives_AreACopy()
    {
        var items = Items();
        items.SeedItem(Bytes("k"), Bytes("v"));

        System.Runtime.InteropServices.MemoryMarshal.AsMemory(items.ReadItem(Bytes("k"))!.Value).Span[0] = (byte)'x';

        Assert.AreEqual("v", Text(items.ReadItem(Bytes("k"))!.Value));
    }

    [TestMethod]
    public void ListItems_InPagesByKeyBytes_GivesEachItemWithoutItsValue()
    {
        var items = Items();
        foreach (var key in new[] { "b", "user:2", "a", "user:1" })
        {
            items.SeedItem(Bytes(key), Bytes("xy"), 5, TimeSpan.FromHours(1));
        }

        var first = items.ListItems("*", default, 3);
        var second = items.ListItems("*", first.Items[^1].Key, 3);
        var matching = items.ListItems("user:?", default, 100);

        CollectionAssert.AreEqual(new[] { "a", "b", "user:1" }, Keys(first));
        Assert.IsTrue(first.HasMore);
        CollectionAssert.AreEqual(new[] { "user:2" }, Keys(second));
        Assert.IsFalse(second.HasMore);
        CollectionAssert.AreEqual(new[] { "user:1", "user:2" }, Keys(matching));
        var info = first.Items[0];
        Assert.AreEqual(5u, info.Flags);
        Assert.AreEqual(3UL, info.Cas);
        Assert.AreEqual(2L, info.ByteCount);
        Assert.AreEqual(time.GetUtcNow().AddHours(1), info.ExpiresAt);
    }

    [TestMethod]
    public void ListItems_WithNoPatternOrALimitBelowOne_Throws()
    {
        var items = Items();

        Assert.ThrowsExactly<ArgumentNullException>(() => items.ListItems(null!, default, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => items.ListItems("*", default, 0));
    }

    [TestMethod]
    public void Reset_ReturnsToTheKeptSeedsWithTheirExpiryMeasuredAgain()
    {
        var items = Items();
        items.SeedItem(Bytes("kept"), Bytes("seed"), 9, TimeSpan.FromMinutes(1), keepOnReset: true);
        items.SeedItem(Bytes("passing"), Bytes("seed"));
        items.Set(Bytes("kept"), 0, 0, Bytes("changed"), 1);
        items.Set(Bytes("client"), 0, 0, Bytes("v"), 1);
        items.FlushAll(3600, 1);
        time.Advance(TimeSpan.FromMinutes(5));
        var published = events.Events.Count;

        items.Reset();
        var read = items.ReadItem(Bytes("kept"))!;

        Assert.AreEqual(1, items.ItemCount);
        Assert.AreEqual(8, items.ByteCount);
        Assert.AreEqual("seed", Text(read.Value));
        Assert.AreEqual(9u, read.Flags);
        Assert.AreEqual(5UL, read.Cas);
        Assert.AreEqual(time.GetUtcNow().AddMinutes(1), read.ExpiresAt);
        var reset = (StoreChangedEvent)events.Events.Skip(published).Single();
        Assert.AreEqual(StoreChangeName.Reset, reset.Change);
        Assert.AreEqual(string.Empty, reset.Name);
        Assert.AreEqual(0L, reset.ByteCount);
        Assert.IsNull(reset.ExchangeId);
        time.Advance(TimeSpan.FromSeconds(1));
        items.Set(Bytes("after"), 0, 0, Bytes("v"));
        time.Advance(TimeSpan.FromHours(2));
        Assert.IsNotNull(items.ReadItem(Bytes("after")), "the pending flush was dropped");
    }

    [TestMethod]
    public void Restore_PutsBackValuesFlagsCasNumbersAndExpiries_WithoutTurningTheCounterBack()
    {
        var items = Items();
        items.Set(Bytes("k"), 4, 60, Bytes("one"));
        items.Set(Bytes("gone"), 0, 1, Bytes("v"));
        time.Advance(TimeSpan.FromSeconds(1));
        var before = items.ReadItem(Bytes("k"))!;
        var snapshot = items.TakeSnapshot();
        items.Set(Bytes("k"), 0, 0, Bytes("two"));
        items.Set(Bytes("more"), 0, 0, Bytes("v"));
        items.FlushAll(10);
        var published = events.Events.Count;

        items.Restore(snapshot);
        time.Advance(TimeSpan.FromSeconds(20));
        var after = items.ReadItem(Bytes("k"))!;

        Assert.AreEqual(4L, snapshot.ByteCount);
        Assert.AreEqual("one", Text(after.Value));
        Assert.AreEqual(4u, after.Flags);
        Assert.AreEqual(before.Cas, after.Cas);
        Assert.AreEqual(before.ExpiresAt, after.ExpiresAt);
        Assert.IsNull(items.ReadItem(Bytes("more")));
        Assert.AreEqual(1, items.ItemCount);
        var restored = (StoreChangedEvent)events.Events.Skip(published).Single();
        Assert.AreEqual(StoreChangeName.Restored, restored.Change);
        Assert.AreEqual(string.Empty, restored.Name);
        Assert.AreEqual(4L, restored.ByteCount);
        Assert.IsNull(restored.ExchangeId);
        items.Set(Bytes("next"), 0, 0, Bytes("v"));
        Assert.AreEqual(5UL, items.ReadItem(Bytes("next"))!.Cas);
        time.Advance(TimeSpan.FromSeconds(39));
        items.Get(Bytes("k"));
        Assert.IsNull(items.ReadItem(Bytes("k")));
    }

    [TestMethod]
    public void TakeSnapshot_HoldingMoreThanAllowed_IsRefused()
    {
        var items = Items();
        items.SeedItem(Bytes("k"), Bytes("v"));

        Assert.ThrowsExactly<InvalidOperationException>(() => items.TakeSnapshot(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => items.TakeSnapshot(-1));
        Assert.AreEqual(2L, items.TakeSnapshot(2).ByteCount);
    }

    [TestMethod]
    public void Restore_NoSnapshotOrAnotherCachesOne_Throws()
    {
        var items = Items();

        Assert.ThrowsExactly<ArgumentNullException>(() => items.Restore(null!));
        Assert.ThrowsExactly<ArgumentException>(() => items.Restore(Items().TakeSnapshot()));
    }

    private MemcachedItems Items() => new(time, events);

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string Text(ReadOnlyMemory<byte> bytes) => Encoding.UTF8.GetString(bytes.Span);

    private static string[] Keys(MemcachedItemPage page) => page.Items.Select(info => Text(info.Key)).ToArray();
}
