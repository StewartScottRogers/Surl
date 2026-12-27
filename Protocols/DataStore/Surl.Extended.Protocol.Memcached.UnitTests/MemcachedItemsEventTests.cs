using System.Globalization;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>What <see cref="MemcachedItems"/> publishes for each change (ADR-0234 decision 8).</summary>
[TestClass]
public sealed class MemcachedItemsEventTests
{
    private readonly ManualTimeProvider time = new();
    private readonly RecordingSurlEventPublisher events = new();

    [TestMethod]
    public void StorageCommands_EachStored_PublishesWrittenWithTheValueBytesAndTheExchange()
    {
        var items = Items();

        items.Set(Bytes("k"), 0, 0, Bytes("1"), 1);
        items.Add(Bytes("a"), 0, 0, Bytes("22"), 2);
        items.Replace(Bytes("a"), 0, 0, Bytes("3"), 3);
        items.Append(Bytes("a"), Bytes("4"), 4);
        items.Prepend(Bytes("a"), Bytes("5"), 5);
        items.CompareAndSet(Bytes("a"), 0, 0, Bytes("9"), items.Get(Bytes("a"))!.Cas, 6);
        items.Increment(Bytes("a"), 1, 7);
        items.Decrement(Bytes("a"), 1, 8);

        AssertPublished(
            "written k 1 1", "written a 2 2", "written a 1 3", "written a 2 4",
            "written a 3 5", "written a 1 6", "written a 2 7", "written a 2 8");
        Assert.IsTrue(Changes().All(change => change.Store == MemcachedItems.StoreName));
        Assert.AreEqual("memcached", MemcachedItems.StoreName.Text);
    }

    [TestMethod]
    public void Commands_ThatChangeNothing_PublishNothing()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("word"));
        var published = events.Events.Count;

        items.Get(Bytes("k"), 1);
        items.Get(Bytes("absent"), 1);
        items.Add(Bytes("k"), 0, 0, Bytes("x"), 1);
        items.Replace(Bytes("absent"), 0, 0, Bytes("x"), 1);
        items.Append(Bytes("absent"), Bytes("x"), 1);
        items.CompareAndSet(Bytes("k"), 0, 0, Bytes("x"), 99, 1);
        items.CompareAndSet(Bytes("absent"), 0, 0, Bytes("x"), 1, 1);
        items.Delete(Bytes("absent"), 1);
        items.Increment(Bytes("k"), 1, 1);
        items.Decrement(Bytes("absent"), 1, 1);
        items.Touch(Bytes("k"), 0, 1);
        items.Touch(Bytes("absent"), 60, 1);
        items.GetAndTouch(Bytes("k"), 0, 1);
        items.FlushAll(60, 1);

        Assert.HasCount(published, events.Events);
    }

    [TestMethod]
    public void TouchAndGetAndTouch_ChangingTheExpiry_PublishWrittenOnce()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("abc"));

        items.Touch(Bytes("k"), 60, 2);
        items.Touch(Bytes("k"), 60, 3);
        items.GetAndTouch(Bytes("k"), 90, 4);

        AssertPublished("written k 3 -", "written k 3 2", "written k 3 4");
    }

    [TestMethod]
    public void Delete_OfALiveItem_PublishesDeletedWithNoByteCount()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("v"));

        items.Delete(Bytes("k"), 2);

        AssertPublished("written k 1 -", "deleted k - 2");
    }

    [TestMethod]
    public void Set_RefusedForItsSizeOrTheBound_PublishesTheDroppedOlderItem()
    {
        var items = new MemcachedItems(time, 0, itemBound: 10, byteBound: 4, events);
        items.Set(Bytes("a"), 0, 0, Bytes("1"));
        items.Set(Bytes("b"), 0, 0, Bytes("1"));

        items.Set(Bytes("a"), 0, 0, new byte[1048577], 2);
        items.Set(Bytes("b"), 0, 0, Bytes("12345"), 3);
        items.Set(Bytes("absent"), 0, 0, Bytes("12345"), 4);

        AssertPublished("written a 1 -", "written b 1 -", "deleted a - 2", "deleted b - 3");
    }

    [TestMethod]
    public void ExpiredItem_FoundByACommand_PublishesDeletedOnceNamingThatExchange()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 1, Bytes("v"));
        time.Advance(TimeSpan.FromSeconds(1));

        items.Get(Bytes("k"), 5);
        items.Get(Bytes("k"), 6);

        AssertPublished("written k 1 -", "deleted k - 5");
    }

    [TestMethod]
    public void ExpiredItem_SweptToMakeRoom_PublishesDeletedBeforeTheWrite()
    {
        var items = new MemcachedItems(time, 0, itemBound: 1, byteBound: 100, events);
        items.Set(Bytes("old"), 0, 1, Bytes("v"));
        time.Advance(TimeSpan.FromSeconds(1));

        items.Set(Bytes("new"), 0, 0, Bytes("v"), 5);

        AssertPublished("written old 1 -", "deleted old - 5", "written new 1 5");
    }

    [TestMethod]
    public void ExpiredItem_SweptByAConnectionsCount_PublishesDeletedButAHostsCountDoesNot()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 1, Bytes("v"));
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.AreEqual(0, items.ItemCount);
        Assert.AreEqual(0, items.ByteCount);
        AssertPublished("written k 1 -");

        Assert.AreEqual((0, 0L), items.RemoveExpiredAndCount(9));
        AssertPublished("written k 1 -", "deleted k - 9");
    }

    [TestMethod]
    public void FlushAll_Immediate_PublishesOneDeletedWithNoNameOnlyWhenItRemovedAnItem()
    {
        var items = Items();
        items.FlushAll(0, 1);
        items.Set(Bytes("expired"), 0, -1, Bytes("v"));
        items.FlushAll(0, 2);
        items.Set(Bytes("a"), 0, 0, Bytes("v"));
        items.Set(Bytes("b"), 0, 0, Bytes("v"));

        items.FlushAll(-1, 3);
        items.FlushAll(0, 4);

        AssertPublished("written expired 1 -", "written a 1 -", "written b 1 -", "deleted  - 3");
    }

    [TestMethod]
    public void FlushAll_Delayed_PublishesWhenItTakesEffectNamingItsOwnExchange()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("v"));
        items.FlushAll(10, 2);
        time.Advance(TimeSpan.FromSeconds(10));
        AssertPublished("written k 1 -");

        items.Get(Bytes("k"), 3);
        items.Get(Bytes("k"), 4);

        AssertPublished("written k 1 -", "deleted  - 2");
    }

    [TestMethod]
    public void FlushAll_DelayedToATimeAlreadyPassed_TakesEffectAtOnce()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("v"));

        items.FlushAll((int)time.GetUtcNow().AddSeconds(-1).ToUnixTimeSeconds(), 2);

        AssertPublished("written k 1 -", "deleted  - 2");
    }

    [TestMethod]
    public void Event_Name_IsTheKeyWithInvalidUtf8BytesEscaped()
    {
        var items = Items();

        items.Set([0x6B, 0xFF], 0, 0, Bytes("v"));

        Assert.AreEqual(@"k\xFF", Changes().Single().Name);
    }

    [TestMethod]
    public void Publishing_WhileASubscriberRuns_HoldsNoItemLock()
    {
        var probe = new OtherThreadProbe();
        var items = new MemcachedItems(time, probe);
        probe.Read = () => items.ReadItem(Bytes("absent"));

        items.Set(Bytes("k"), 0, 0, Bytes("v"));

        Assert.IsTrue(probe.OtherThreadFinished);
    }

    [TestMethod]
    public async Task Appends_FromTwoConnectionsAtOnce_ArePublishedInTheOrderMade()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, []);
        using var bothStarted = new Barrier(2);

        await Task.WhenAll(Task.Run(AppendMany), Task.Run(AppendMany));

        CollectionAssert.AreEqual(
            Enumerable.Range(0, 2001).Select(count => (long?)count).ToList(),
            Changes().Select(change => change.ByteCount).ToList());

        void AppendMany()
        {
            bothStarted.SignalAndWait(TestContext.CancellationToken);
            for (var count = 0; count < 1000; count++)
            {
                items.Append(Bytes("k"), Bytes("x"));
            }
        }
    }

    [TestMethod]
    public void Constructor_NoPublisher_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new MemcachedItems(time, (ISurlEventPublisher)null!));

    public TestContext TestContext { get; set; } = null!;

    private MemcachedItems Items() => new(time, events);

    private IEnumerable<StoreChangedEvent> Changes() => events.Events.Cast<StoreChangedEvent>();

    private void AssertPublished(params string[] expected) =>
        CollectionAssert.AreEqual(
            expected,
            Changes().Select(change => string.Create(
                CultureInfo.InvariantCulture,
                $"{change.Change} {change.Name} {change.ByteCount?.ToString(CultureInfo.InvariantCulture) ?? "-"} {change.ExchangeId?.ToString(CultureInfo.InvariantCulture) ?? "-"}")).ToArray());

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    // Reads the cache from another thread inside Publish, which would never finish were the item lock held.
    private sealed class OtherThreadProbe : ISurlEventPublisher
    {
        public Action Read { get; set; } = () => { };

        public bool OtherThreadFinished { get; private set; }

        public bool IsPublishingBytes => false;

        public void Publish(SurlEvent surlEvent)
        {
            var other = new Thread(() => Read()) { IsBackground = true };
            other.Start();
            OtherThreadFinished = other.Join(TimeSpan.FromSeconds(30));
        }
    }
}
