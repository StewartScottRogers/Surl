using System.Text;
using Surl.Extended.Protocol.Memcached;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The memcached items' <c>set_item</c>, <c>read_item</c> and <c>list_items</c> operations (ADR-0234 decision 11) run
/// through <see cref="ComposedStores.RunOperationAsync"/>, and the typed members beside them. No network.
/// </summary>
[TestClass]
public sealed class MemcachedItemsStoreOperationsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_MemcachedItems_ListsSetReadAndListWithKinds()
    {
        var (instance, _) = Create();
        await using var serving = instance;

        var memcached = serving.Stores.DescribeStores().Single(description => description.Store == MemcachedItems.StoreName);

        CollectionAssert.AreEqual(new[] { "set_item", "read_item", "list_items" }, memcached.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Read, StoreOperationKind.List },
            memcached.Operations.Select(operation => operation.Kind).ToArray());
    }

    [TestMethod]
    public async Task SetItemThenReadItem_FlagsAndExpiry_WritesEveryMember()
    {
        var (instance, items) = Create();
        await using var serving = instance;
        var seed = SetItemArguments("k", "value");
        seed["flags"] = StoreArgumentValue.Integer(uint.MaxValue);
        seed["expiry_milliseconds"] = StoreArgumentValue.Integer(60_000);

        var seeded = await RunAsync(serving, "set_item", seed);
        var read = await RunAsync(serving, "read_item", Key("k"));

        Assert.AreEqual(string.Empty, seeded);
        Assert.AreEqual(
            $"key=k;flags=4294967295;cas={items.ReadItem("k"u8.ToArray())!.Cas};byte_count=5;expires_at={Now.AddMinutes(1):O};value=value;",
            read);
    }

    [TestMethod]
    public async Task ReadItem_WithoutExpiryOrFlags_WritesZeroFlagsAndNoExpiry()
    {
        var (instance, _) = Create();
        await using var serving = instance;
        await RunAsync(serving, "set_item", SetItemArguments("k", "v"));

        var read = await RunAsync(serving, "read_item", Key("k"));

        StringAssert.Contains(read, "flags=0;");
        StringAssert.Contains(read, "expires_at=;");
    }

    [TestMethod]
    public async Task SetItem_WithKeepOnReset_SurvivesAResetAndWithoutItIsDropped()
    {
        var (instance, items) = Create();
        await using var serving = instance;
        var kept = SetItemArguments("kept", "yes");
        kept["keep_on_reset"] = StoreArgumentValue.Flag(true);
        await RunAsync(serving, "set_item", kept);
        await RunAsync(serving, "set_item", SetItemArguments("dropped", "no"));

        await serving.Stores.ResetAsync(TestContext.CancellationToken);

        Assert.IsNotNull(items.ReadItem("kept"u8.ToArray()));
        Assert.IsNull(items.ReadItem("dropped"u8.ToArray()));
    }

    [TestMethod]
    [DataRow("", "v", 0L, null)]
    [DataRow("a b", "v", 0L, null)]
    [DataRow("k", "v", -1L, null)]
    [DataRow("k", "v", 4294967296L, null)]
    [DataRow("k", "v", 0L, 0L)]
    [DataRow("k", "v", 0L, long.MaxValue)]
    public async Task SetItem_ABadArgument_IsAnArgumentRefusalAndChangesNothing(string key, string value, long flags, long? expiry)
    {
        var (instance, items) = Create();
        await using var serving = instance;
        var seed = SetItemArguments(key, value);
        seed["flags"] = StoreArgumentValue.Integer(flags);
        if (expiry is { } milliseconds)
        {
            seed["expiry_milliseconds"] = StoreArgumentValue.Integer(milliseconds);
        }

        await Assert.ThrowsExactlyAsync<StoreArgumentException>(() => RunAsync(serving, "set_item", seed));

        Assert.AreEqual(0, items.ItemCount);
    }

    [TestMethod]
    public async Task SetItem_AValueTooLargeOrAFullCache_IsRefusedAndChangesNothing()
    {
        var (instance, items) = Create();
        await using var serving = instance;
        var tooLarge = SetItemArguments("big", string.Empty);
        tooLarge["value"] = StoreArgumentValue.Bytes(new byte[MemcachedItems.LargestValueByteCount + 1]);
        var full = SetItemArguments("k00", string.Empty);
        full["value"] = StoreArgumentValue.Bytes(new byte[MemcachedItems.LargestValueByteCount]);

        await Assert.ThrowsExactlyAsync<StoreArgumentException>(() => RunAsync(serving, "set_item", tooLarge));
        for (var index = 1; index < 64; index++)
        {
            full["key"] = StoreArgumentValue.Bytes(Encoding.ASCII.GetBytes($"k{index:D2}"));
            await RunAsync(serving, "set_item", full);
        }

        full["key"] = StoreArgumentValue.Bytes("k64"u8.ToArray());
        await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(serving, "set_item", full));

        Assert.AreEqual(63, items.ItemCount);
    }

    [TestMethod]
    public async Task ReadItem_AnAbsentKey_IsRefused()
    {
        var (instance, _) = Create();
        await using var serving = instance;

        var refused = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(serving, "read_item", Key("none")));

        Assert.AreEqual("No such key.", refused.Message);
    }

    [TestMethod]
    public async Task ListItems_PatternAfterAndLimit_PagesInKeyOrderWithoutValues()
    {
        var (instance, _) = Create();
        await using var serving = instance;
        foreach (var key in new[] { "café:2", "café:1", "tea", "café:3" })
        {
            await RunAsync(serving, "set_item", SetItemArguments(key, "x"));
        }

        var first = await RunAsync(serving, "list_items", new() { ["pattern"] = StoreArgumentValue.Text("café:*"), ["limit"] = StoreArgumentValue.Integer(2) });
        var rest = await RunAsync(serving, "list_items", new() { ["pattern"] = StoreArgumentValue.Text("café:*"), ["after"] = StoreArgumentValue.Bytes(Encoding.UTF8.GetBytes("café:2")) });

        StringAssert.StartsWith(first, "has_more=True;items[{key=café:1;");
        StringAssert.Contains(first, "{key=café:2;");
        Assert.DoesNotContain("café:3", first);
        Assert.DoesNotContain("value=", first);
        StringAssert.StartsWith(rest, "has_more=False;items[{key=café:3;");
        Assert.DoesNotContain("tea", rest);
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(1001L)]
    [DataRow(long.MinValue)]
    [DataRow(long.MaxValue)]
    public async Task ListItems_ALimitOutsideOneToAThousand_IsRefused(long limit)
    {
        var (instance, _) = Create();
        await using var serving = instance;

        var refused = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "list_items", new() { ["pattern"] = StoreArgumentValue.Text("*"), ["limit"] = StoreArgumentValue.Integer(limit) }));

        Assert.AreEqual("The limit must be 1 to 1000.", refused.Message);
    }

    [TestMethod]
    public async Task TypedMembers_NoMemcachedItemsHeld_ReadNothingAndRefuseASeed()
    {
        await using var serving = TestStoreInstance.Create(allowAnonymous: true);

        var read = serving.Stores.ReadMemcachedItem("k"u8.ToArray());
        var page = serving.Stores.ListMemcachedItems("*", default, 100);
        var refused = Assert.ThrowsExactly<InvalidOperationException>(
            () => serving.Stores.SeedMemcachedItem("k"u8.ToArray(), "v"u8.ToArray(), 0, null, keepOnReset: false));

        Assert.AreEqual(ComposedReadOutcome.NotFound, read.Outcome);
        Assert.IsEmpty(page.Value!.Items);
        Assert.IsFalse(page.Value.HasMore);
        Assert.AreEqual("This instance holds no memcached items.", refused.Message);
    }

    [TestMethod]
    public async Task TypedMembers_MemcachedItemsHeld_SeedReadAndList()
    {
        var (instance, _) = Create();
        await using var serving = instance;

        serving.Stores.SeedMemcachedItem("k"u8.ToArray(), "v"u8.ToArray(), 3, TimeSpan.FromHours(1), keepOnReset: false);
        var read = serving.Stores.ReadMemcachedItem("k"u8.ToArray());
        var page = serving.Stores.ListMemcachedItems("*", default, 1);
        var badLimit = serving.Stores.ListMemcachedItems("*", default, 0);

        Assert.AreEqual(3u, read.Value!.Flags);
        Assert.AreEqual(Now.AddHours(1), read.Value.ExpiresAt);
        Assert.AreEqual(1L, page.Value!.Items.Single().ByteCount);
        Assert.AreEqual(ComposedReadOutcome.Refused, badLimit.Outcome);
        Assert.ThrowsExactly<ArgumentNullException>(() => serving.Stores.ListMemcachedItems(null!, default, 1));
    }

    private static (TestStoreInstance Instance, MemcachedItems Items) Create()
    {
        MemcachedItems? items = null;
        var instance = TestStoreInstance.Create(
            allowAnonymous: true,
            additionalStoresOverEvents: [events => MemcachedItemsStoreRegistration.For(items = new MemcachedItems(new StoppedClock(), events))]);
        return (instance, items!);
    }

    private static Dictionary<string, StoreArgumentValue> Key(string key) =>
        new() { ["key"] = StoreArgumentValue.Bytes(Encoding.UTF8.GetBytes(key)) };

    private static Dictionary<string, StoreArgumentValue> SetItemArguments(string key, string value)
    {
        var arguments = Key(key);
        arguments["value"] = StoreArgumentValue.Bytes(Encoding.UTF8.GetBytes(value));
        return arguments;
    }

    private async Task<string> RunAsync(TestStoreInstance serving, string operation, Dictionary<string, StoreArgumentValue> arguments)
    {
        var writer = new ResultText();
        await serving.Stores.RunOperationAsync(MemcachedItems.StoreName, operation, arguments, writer, TestContext.CancellationToken);
        return writer.Text;
    }

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    // Records every member written as name=value, items as {...}, so a test can read what an operation wrote.
    private sealed class ResultText : IStoreResultWriter
    {
        private readonly StringBuilder text = new();

        public string Text => text.ToString();

        void IStoreResultWriter.Text(string name, string? value) => text.Append($"{name}={value};");

        public void Number(string name, long value) => text.Append($"{name}={value};");

        public void Flag(string name, bool value) => text.Append($"{name}={value};");

        public void Bytes(string name, ReadOnlyMemory<byte> value) => text.Append($"{name}={Encoding.UTF8.GetString(value.Span)};");

        public void BeginList(string name) => text.Append($"{name}[");

        public void BeginItem() => text.Append('{');

        public void EndItem() => text.Append('}');

        public void EndList() => text.Append(']');
    }
}
