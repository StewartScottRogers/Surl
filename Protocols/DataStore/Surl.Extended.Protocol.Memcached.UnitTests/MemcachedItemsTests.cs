using System.Text;

namespace Surl.Extended.Protocol.Memcached;

/// <summary><see cref="MemcachedItems"/> on the shared specification and ADR-0234 decision 3.</summary>
[TestClass]
public sealed class MemcachedItemsTests
{
    private readonly ManualTimeProvider time = new();

    [TestMethod]
    public void Set_NewKey_StoresValueFlagsAndTheNextCasNumber()
    {
        var items = Items();

        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Set(Bytes("greeting"), 7, 0, Bytes("hello")));
        var first = items.Get(Bytes("greeting"));
        items.Set(Bytes("greeting"), 0, 0, Bytes("again"));
        var second = items.Get(Bytes("greeting"));

        Assert.IsNotNull(first);
        Assert.AreEqual("greeting", Text(first.Key));
        Assert.AreEqual("hello", Text(first.Value));
        Assert.AreEqual(7u, first.Flags);
        Assert.AreEqual(1UL, first.Cas);
        Assert.IsNull(first.ExpiresAt);
        Assert.AreEqual("again", Text(second!.Value));
        Assert.AreEqual(2UL, second.Cas);
        Assert.AreEqual(1, items.ItemCount);
        Assert.AreEqual(13, items.ByteCount);
    }

    [TestMethod]
    public void Set_ValueBufferChangedAfterwards_KeepsItsOwnCopy()
    {
        var items = Items();
        var value = Bytes("hello");

        items.Set(Bytes("k"), 0, 0, value);
        value[0] = (byte)'j';

        Assert.AreEqual("hello", Value(items, "k"));
    }

    [TestMethod]
    public void Add_StoresOnlyWhenTheKeyIsAbsent()
    {
        var items = Items();

        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Add(Bytes("k"), 0, 0, Bytes("first")));
        Assert.AreEqual(MemcachedStoreOutcome.NotStored, items.Add(Bytes("k"), 0, 0, Bytes("again")));
        Assert.AreEqual("first", Value(items, "k"));
    }

    [TestMethod]
    public void Replace_StoresOnlyWhenTheKeyIsPresent()
    {
        var items = Items();

        Assert.AreEqual(MemcachedStoreOutcome.NotStored, items.Replace(Bytes("k"), 0, 0, Bytes("x")));
        Assert.IsNull(items.Get(Bytes("k")));
        items.Set(Bytes("k"), 0, 0, Bytes("first"));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Replace(Bytes("k"), 3, 0, Bytes("second")));
        Assert.AreEqual("second", Value(items, "k"));
    }

    [TestMethod]
    public void AppendAndPrepend_JoinTheValueKeepingFlagsAndExpiry()
    {
        var items = Items();
        Assert.AreEqual(MemcachedStoreOutcome.NotStored, items.Append(Bytes("k"), Bytes("x")));
        Assert.AreEqual(MemcachedStoreOutcome.NotStored, items.Prepend(Bytes("k"), Bytes("x")));
        items.Set(Bytes("k"), 5, 60, Bytes("hello"));
        var stored = items.Get(Bytes("k"))!;

        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Append(Bytes("k"), Bytes("\nEND")));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Prepend(Bytes("k"), Bytes(">")));
        var joined = items.Get(Bytes("k"))!;

        Assert.AreEqual(">hello\nEND", Text(joined.Value));
        Assert.AreEqual(5u, joined.Flags);
        Assert.AreEqual(stored.ExpiresAt, joined.ExpiresAt);
        Assert.AreEqual(3UL, joined.Cas);
        Assert.AreEqual(11, items.ByteCount);
    }

    [TestMethod]
    public void CompareAndSet_MatchesTheCasNumberOfTheItem()
    {
        var items = Items();
        Assert.AreEqual(MemcachedStoreOutcome.NotFound, items.CompareAndSet(Bytes("k"), 0, 0, Bytes("x"), 1));
        items.Set(Bytes("k"), 0, 0, Bytes("one"));
        var cas = items.Get(Bytes("k"))!.Cas;

        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.CompareAndSet(Bytes("k"), 0, 0, Bytes("two"), cas));
        Assert.AreEqual(MemcachedStoreOutcome.Exists, items.CompareAndSet(Bytes("k"), 0, 0, Bytes("three"), cas));
        Assert.AreEqual("two", Value(items, "k"));
    }

    [TestMethod]
    public void Delete_RemovesALiveItemOnce()
    {
        var items = Items();
        items.Set(Bytes("visits"), 0, 0, Bytes("9"));

        Assert.IsTrue(items.Delete(Bytes("visits")));
        Assert.IsFalse(items.Delete(Bytes("visits")));
        Assert.AreEqual(0, items.ItemCount);
        Assert.AreEqual(0, items.ByteCount);
    }

    [TestMethod]
    public void IncrementAndDecrement_R10ShorterNumberIsPaddedToTheOldLength()
    {
        var items = Items();
        items.Set(Bytes("visits"), 4, 0, Bytes("9"));

        var increased = items.Increment(Bytes("visits"), 1);
        var decreased = items.Decrement(Bytes("visits"), 50);
        var item = items.Get(Bytes("visits"))!;

        Assert.AreEqual(MemcachedArithmeticKind.Changed, increased.Kind);
        Assert.AreEqual(10UL, increased.Number);
        Assert.AreEqual(0UL, decreased.Number);
        Assert.AreEqual("0 ", Text(item.Value));
        Assert.AreEqual(4u, item.Flags);
        Assert.AreEqual(3UL, item.Cas);
        Assert.AreEqual(1UL, items.Increment(Bytes("visits"), 1).Number);
        Assert.AreEqual("1 ", Value(items, "visits"));
    }

    [TestMethod]
    public void Decrement_ByLessThanTheNumber_Subtracts()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("10"));

        Assert.AreEqual(3UL, items.Decrement(Bytes("k"), 7).Number);
    }

    [TestMethod]
    public void Increment_PastTheLargestNumber_WrapsRound()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("18446744073709551615"));

        var outcome = items.Increment(Bytes("k"), 2);

        Assert.AreEqual(1UL, outcome.Number);
        Assert.AreEqual("1" + new string(' ', 19), Value(items, "k"));
    }

    [TestMethod]
    [DataRow(" \t\r\n\v\f+12")]
    [DataRow("12 and more")]
    [DataRow("12\nx")]
    public void Increment_ValueWithSpaceAroundItsDigits_CountsAsANumber(string value)
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes(value));

        Assert.AreEqual(13UL, items.Increment(Bytes("k"), 1).Number);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    [DataRow("+")]
    [DataRow("-1")]
    [DataRow("12x")]
    [DataRow("hello")]
    [DataRow("18446744073709551616")]
    public void Increment_ValueThatIsNotANumber_IsNotNumeric(string value)
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes(value));

        Assert.AreEqual(MemcachedArithmeticKind.NotNumeric, items.Increment(Bytes("k"), 1).Kind);
        Assert.AreEqual(value, Value(items, "k"));
    }

    [TestMethod]
    public void IncrementAndDecrement_MissingKey_IsNotFound()
    {
        var items = Items();

        Assert.AreEqual(MemcachedArithmeticKind.NotFound, items.Increment(Bytes("k"), 1).Kind);
        Assert.AreEqual(MemcachedArithmeticKind.NotFound, items.Decrement(Bytes("k"), 1).Kind);
    }

    [TestMethod]
    public void Touch_SetsTheExpiryKeepingTheCasNumber()
    {
        var items = Items();
        Assert.IsFalse(items.Touch(Bytes("k"), 60));
        items.Set(Bytes("k"), 0, 0, Bytes("v"));

        Assert.IsTrue(items.Touch(Bytes("k"), 60));
        var item = items.Get(Bytes("k"))!;

        Assert.AreEqual(time.GetUtcNow().AddSeconds(60), item.ExpiresAt);
        Assert.AreEqual(1UL, item.Cas);
        Assert.IsTrue(items.Touch(Bytes("k"), -1));
        Assert.IsNull(items.Get(Bytes("k")));
        Assert.IsFalse(items.Touch(Bytes("k"), 60));
    }

    [TestMethod]
    public void GetAndTouch_SetsTheExpiryAndAnswersTheValueOnceWhenItIsNegative()
    {
        var items = Items();
        Assert.IsNull(items.GetAndTouch(Bytes("k"), 60));
        items.Set(Bytes("k"), 0, 0, Bytes("v"));

        var touched = items.GetAndTouch(Bytes("k"), -1);

        Assert.AreEqual("v", Text(touched!.Value));
        Assert.AreEqual(1UL, touched.Cas);
        Assert.IsNull(items.GetAndTouch(Bytes("k"), -1));
    }

    [TestMethod]
    public void Exptime_Zero_NeverExpires()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("v"));

        time.Advance(TimeSpan.FromDays(36500));

        Assert.AreEqual("v", Value(items, "k"));
    }

    [TestMethod]
    public void Exptime_UpToThirtyDays_IsSecondsFromNow()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 2_592_000, Bytes("v"));

        time.Advance(TimeSpan.FromSeconds(2_592_000) - TimeSpan.FromMilliseconds(1));
        Assert.IsNotNull(items.Get(Bytes("k")));
        time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.IsNull(items.Get(Bytes("k")));
        Assert.AreEqual(0, items.ItemCount);
    }

    [TestMethod]
    public void Exptime_OverThirtyDays_IsAUnixTime()
    {
        var items = Items();
        var deadline = time.GetUtcNow().AddSeconds(10);

        items.Set(Bytes("k"), 0, (int)deadline.ToUnixTimeSeconds(), Bytes("v"));
        items.Set(Bytes("past"), 0, 2_592_001, Bytes("v"));

        Assert.AreEqual(deadline, items.Get(Bytes("k"))!.ExpiresAt);
        Assert.IsNull(items.Get(Bytes("past")));
        time.Advance(TimeSpan.FromSeconds(10));
        Assert.IsNull(items.Get(Bytes("k")));
    }

    [TestMethod]
    public void Exptime_BelowZero_IsStoredAndGoneAtOnce()
    {
        var items = Items();

        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Add(Bytes("k"), 0, -1, Bytes("v")));
        Assert.IsNull(items.Get(Bytes("k")));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Add(Bytes("k"), 0, 0, Bytes("v")));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void FlushAll_WithNoPositiveDelay_RemovesEveryItemNow(int delay)
    {
        var items = Items();
        items.Set(Bytes("a"), 0, 0, Bytes("1"));
        items.Set(Bytes("b"), 0, 0, Bytes("2"));

        items.FlushAll(delay);

        Assert.AreEqual(0, items.ItemCount);
        Assert.AreEqual(0, items.ByteCount);
    }

    [TestMethod]
    public void FlushAll_WithADelay_RemovesAtThatInstantWhatWasStoredBeforeIt()
    {
        var items = Items();
        items.Set(Bytes("before"), 0, 0, Bytes("1"));

        items.FlushAll(10);
        time.Advance(TimeSpan.FromSeconds(9));
        items.Set(Bytes("between"), 0, 0, Bytes("2"));
        Assert.AreEqual(2, items.ItemCount);
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.IsNull(items.Get(Bytes("before")));
        Assert.IsNull(items.Get(Bytes("between")));
        items.Set(Bytes("after"), 0, 0, Bytes("3"));
        time.Advance(TimeSpan.FromDays(1));
        Assert.AreEqual("3", Value(items, "after"));
    }

    [TestMethod]
    public void FlushAll_AgainBeforeTheDelayPasses_ReplacesThePendingOne()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("v"));

        items.FlushAll(10);
        items.FlushAll(100);
        time.Advance(TimeSpan.FromSeconds(99));
        Assert.IsNotNull(items.Get(Bytes("k")));
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.IsNull(items.Get(Bytes("k")));
    }

    [TestMethod]
    public void FlushAll_DelayOverThirtyDays_IsAUnixTime()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("v"));

        items.FlushAll((int)time.GetUtcNow().AddSeconds(5).ToUnixTimeSeconds());
        Assert.IsNotNull(items.Get(Bytes("k")));
        time.Advance(TimeSpan.FromSeconds(5));

        Assert.IsNull(items.Get(Bytes("k")));
    }

    [TestMethod]
    [DataRow(0L, 1048576L)]
    [DataRow(4L, 4L)]
    [DataRow(2000000L, 1048576L)]
    public void MaxValueByteCount_IsTheSmallerOfOneMebibyteAndANonZeroMaxFilesize(long maxFilesize, long expected) =>
        Assert.AreEqual(expected, new MemcachedItems(time, maxFilesize).MaxValueByteCount);

    [TestMethod]
    public void Set_R13ValuePastTheLimit_IsTooLargeAndRemovesTheOlderItem()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("old"));
        var large = new byte[1048577];

        Assert.AreEqual(MemcachedStoreOutcome.ValueTooLarge, items.Replace(Bytes("k"), 0, 0, large));
        Assert.AreEqual(MemcachedStoreOutcome.ValueTooLarge, items.Add(Bytes("k"), 0, 0, large));
        Assert.AreEqual(MemcachedStoreOutcome.ValueTooLarge, items.CompareAndSet(Bytes("k"), 0, 0, large, 1));
        Assert.AreEqual("old", Value(items, "k"));
        Assert.AreEqual(MemcachedStoreOutcome.ValueTooLarge, items.Set(Bytes("k"), 0, 0, large));
        Assert.IsNull(items.Get(Bytes("k")));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Set(Bytes("k"), 0, 0, new byte[1048576]));
    }

    [TestMethod]
    public void AppendAndPrepend_JoinedValuePastTheLimit_IsNotStoredAndUnchanged()
    {
        var items = new MemcachedItems(time, 5);
        items.Set(Bytes("k"), 0, 0, Bytes("four"));

        Assert.AreEqual(MemcachedStoreOutcome.NotStored, items.Append(Bytes("k"), Bytes("xx")));
        Assert.AreEqual(MemcachedStoreOutcome.NotStored, items.Prepend(Bytes("k"), Bytes("xx")));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Append(Bytes("k"), Bytes("x")));
        Assert.AreEqual("fourx", Value(items, "k"));
    }

    [TestMethod]
    public void Set_PastSixtyFourMebibytesOfKeysAndValues_IsOutOfMemory()
    {
        var items = Items();
        var value = new byte[1048576];
        for (var index = 0; index < 63; index++)
        {
            Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Set(Bytes($"{index:D2}"), 0, 0, value));
        }

        Assert.AreEqual(MemcachedStoreOutcome.OutOfMemory, items.Set(Bytes("63"), 0, 0, value));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Set(Bytes("63"), 0, 0, value.AsSpan(0, 1048576 - 128)));
        Assert.AreEqual(67108864, items.ByteCount);
    }

    [TestMethod]
    public void Set_PastAMillionItems_IsOutOfMemory()
    {
        var items = Items();
        for (var index = 0; index < 1_000_000; index++)
        {
            items.Set(Bytes(index.ToString(System.Globalization.CultureInfo.InvariantCulture)), 0, 0, []);
        }

        Assert.AreEqual(MemcachedStoreOutcome.OutOfMemory, items.Set(Bytes("one more"), 0, 0, []));
        Assert.AreEqual(1_000_000, items.ItemCount);
    }

    [TestMethod]
    public void Store_PastTheByteBound_IsRefusedAsEachCommandIs()
    {
        var items = Bounded(maxItemCount: 10, maxByteCount: 12);
        items.Set(Bytes("a"), 0, 0, Bytes("12345"));
        items.Set(Bytes("n"), 0, 0, Bytes("9"));
        var cas = items.Get(Bytes("a"))!.Cas;

        Assert.AreEqual(MemcachedStoreOutcome.OutOfMemory, items.Add(Bytes("b"), 0, 0, Bytes("1234567")));
        Assert.AreEqual(MemcachedStoreOutcome.OutOfMemory, items.Replace(Bytes("a"), 0, 0, Bytes("12345678901")));
        Assert.AreEqual(MemcachedStoreOutcome.OutOfMemory, items.CompareAndSet(Bytes("a"), 0, 0, Bytes("12345678901"), cas));
        Assert.AreEqual(MemcachedStoreOutcome.NotStored, items.Append(Bytes("a"), Bytes("12345")));
        Assert.AreEqual(MemcachedStoreOutcome.NotStored, items.Prepend(Bytes("a"), Bytes("12345")));
        Assert.AreEqual("12345", Value(items, "a"));
        Assert.AreEqual(MemcachedStoreOutcome.OutOfMemory, items.Set(Bytes("a"), 0, 0, Bytes("12345678901")));
        Assert.IsNull(items.Get(Bytes("a")));
    }

    [TestMethod]
    public void Increment_PastTheByteBound_IsOutOfMemoryAndUnchanged()
    {
        var items = Bounded(maxItemCount: 10, maxByteCount: 2);
        items.Set(Bytes("n"), 0, 0, Bytes("9"));

        Assert.AreEqual(MemcachedArithmeticKind.OutOfMemory, items.Increment(Bytes("n"), 1).Kind);
        Assert.AreEqual("9", Value(items, "n"));
    }

    [TestMethod]
    public void Store_PastTheItemBound_IsRefusedOnlyForANewKeyAndAfterItsCondition()
    {
        var items = Bounded(maxItemCount: 1, maxByteCount: 100);
        items.Set(Bytes("a"), 0, 0, Bytes("1"));

        Assert.AreEqual(MemcachedStoreOutcome.OutOfMemory, items.Set(Bytes("b"), 0, 0, Bytes("2")));
        Assert.AreEqual(MemcachedStoreOutcome.NotStored, items.Add(Bytes("a"), 0, 0, Bytes("2")));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Set(Bytes("a"), 0, 0, Bytes("22")));
        Assert.IsTrue(items.Delete(Bytes("a")));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Set(Bytes("b"), 0, 0, Bytes("2")));
    }

    [TestMethod]
    public void Store_WhenOnlyExpiredItemsHoldTheRoom_RemovesThemAndStores()
    {
        var items = Bounded(maxItemCount: 3, maxByteCount: 100);
        items.Set(Bytes("soon"), 0, 1, Bytes("1"));
        items.Set(Bytes("later"), 0, 60, Bytes("2"));
        items.Set(Bytes("never"), 0, 0, Bytes("3"));

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Set(Bytes("new"), 0, 0, Bytes("4")));
        Assert.AreEqual(MemcachedStoreOutcome.OutOfMemory, items.Set(Bytes("more"), 0, 0, Bytes("5")));
        time.Advance(TimeSpan.FromSeconds(59));
        Assert.AreEqual(MemcachedStoreOutcome.Stored, items.Set(Bytes("more"), 0, 0, Bytes("5")));
        Assert.AreEqual(3, items.ItemCount);
    }

    [TestMethod]
    public async Task Increment_FromTwoConnectionsAtOnce_LosesNoChange()
    {
        var items = Items();
        items.Set(Bytes("k"), 0, 0, Bytes("0"));
        using var bothStarted = new Barrier(2);

        await Task.WhenAll(Task.Run(Change), Task.Run(Change));

        var item = items.Get(Bytes("k"))!;
        Assert.AreEqual("4000", Text(item.Value));
        Assert.AreEqual(4001UL, item.Cas);
        Assert.AreEqual(5, items.ByteCount);

        void Change()
        {
            bothStarted.SignalAndWait(TestContext.CancellationToken);
            for (var count = 0; count < 2000; count++)
            {
                items.Increment(Bytes("k"), 1);
            }
        }
    }

    public TestContext TestContext { get; set; } = null!;

    private MemcachedItems Items() => new(time);

    private MemcachedItems Bounded(int maxItemCount, long maxByteCount) =>
        new(time, 0, maxItemCount, maxByteCount);

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string Text(ReadOnlyMemory<byte> bytes) => Encoding.UTF8.GetString(bytes.Span);

    private static string Value(MemcachedItems items, string key)
    {
        var item = items.Get(Bytes(key));
        Assert.IsNotNull(item);
        return Text(item.Value);
    }
}
