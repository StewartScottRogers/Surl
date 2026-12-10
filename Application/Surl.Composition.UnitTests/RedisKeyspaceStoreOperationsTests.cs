using System.Text;
using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The Redis keyspace's <c>set_key</c>, <c>read_key</c> and <c>list_keys</c> operations run through
/// <see cref="ComposedStores.RunOperationAsync"/> (ADR-0200 decision 5, BL-2501), showing the same results, events and
/// refusals as the typed members. No network.
/// </summary>
[TestClass]
public sealed class RedisKeyspaceStoreOperationsTests
{
    private const string ListenUrl = "redis://127.0.0.1:6379";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_Keyspace_ListsItsThreeOperationsWithKinds()
    {
        await using var serving = await ComposeAsync();

        var keyspace = serving.Stores.DescribeStores().Single(description => description.Store == StoreName.Keyspace);

        CollectionAssert.AreEqual(new[] { "set_key", "read_key", "list_keys" }, keyspace.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Read, StoreOperationKind.List },
            keyspace.Operations.Select(operation => operation.Kind).ToArray());
    }

    [TestMethod]
    public async Task SetKey_ThroughRunOperation_SeedsTheKeyTheTypedMemberReadsAndPublishesSeeded()
    {
        await using var serving = await ComposeAsync();
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(serving, "set_key", SetKeyArguments("k", "v"), new TextWriterOfResult());

        var read = serving.Stores.ReadKey(0, "k"u8.ToArray());
        Assert.IsTrue(read.IsFound);
        CollectionAssert.AreEqual("v"u8.ToArray(), read.Value!.Value!.Value.ToArray());
        Assert.IsTrue(subscription.TryRead(out var published));
        Assert.AreEqual(StoreChange.Seeded, ((StoreChangedEvent)published!).Change);
        Assert.IsFalse(subscription.TryRead(out _));
    }

    [TestMethod]
    public async Task SetKey_WithKeepOnReset_SurvivesAResetAndWithoutItIsDropped()
    {
        await using var serving = await ComposeAsync();
        var kept = SetKeyArguments("kept", "yes");
        kept["keep_on_reset"] = StoreArgumentValue.Flag(true);
        kept["expiry_milliseconds"] = StoreArgumentValue.Integer(60_000);
        await RunAsync(serving, "set_key", kept, new TextWriterOfResult());
        await RunAsync(serving, "set_key", SetKeyArguments("dropped", "no"), new TextWriterOfResult());

        await serving.Stores.ResetAsync(TestContext.CancellationToken);

        Assert.IsTrue(serving.Stores.ReadKey(0, "kept"u8.ToArray()).IsFound);
        Assert.IsFalse(serving.Stores.ReadKey(0, "dropped"u8.ToArray()).IsFound);
    }

    [TestMethod]
    public async Task SetKey_ARefusedSeed_IsAnArgumentOrOperationRefusalAndChangesNothing()
    {
        await using var serving = await ComposeAsync();
        var emptyKey = SetKeyArguments("x", "v");
        emptyKey["key"] = StoreArgumentValue.Bytes(default);
        var badDatabase = SetKeyArguments("x", "v");
        badDatabase["database"] = StoreArgumentValue.Integer(long.MaxValue);
        var farExpiry = SetKeyArguments("x", "v");
        farExpiry["expiry_milliseconds"] = StoreArgumentValue.Integer(long.MaxValue);
        var tooLarge = SetKeyArguments("x", "v");
        tooLarge["value"] = StoreArgumentValue.Bytes(new byte[17 * 1024 * 1024]);

        await Assert.ThrowsExactlyAsync<StoreArgumentException>(() => RunAsync(serving, "set_key", emptyKey, new TextWriterOfResult()));
        await Assert.ThrowsExactlyAsync<StoreArgumentException>(() => RunAsync(serving, "set_key", badDatabase, new TextWriterOfResult()));
        await Assert.ThrowsExactlyAsync<StoreArgumentException>(() => RunAsync(serving, "set_key", farExpiry, new TextWriterOfResult()));
        await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(serving, "set_key", tooLarge, new TextWriterOfResult()));
        Assert.IsFalse(serving.Stores.ReadKey(0, "x"u8.ToArray()).IsFound);
    }

    [TestMethod]
    public async Task ReadKey_AStringAndAListKey_WriteTheTypedMembersFacts()
    {
        await using var serving = await ComposeAsync();
        var withExpiry = SetKeyArguments("s", "text");
        withExpiry["expiry_milliseconds"] = StoreArgumentValue.Integer(60_000);
        await RunAsync(serving, "set_key", withExpiry, new TextWriterOfResult());
        var plain = SetKeyArguments("plain", "text");
        await RunAsync(serving, "set_key", plain, new TextWriterOfResult());
        var typed = serving.Stores.ReadKey(0, "s"u8.ToArray());
        var written = new TextWriterOfResult();
        var writtenPlain = new TextWriterOfResult();

        await RunAsync(serving, "read_key", Key("s"), written);
        await RunAsync(serving, "read_key", Key("plain"), writtenPlain);

        StringAssert.Contains(written.Text, "type=string");
        StringAssert.Contains(written.Text, $"byte_count={typed.Value!.Info.ByteCount}");
        StringAssert.Contains(written.Text, "value=");
        StringAssert.Contains(written.Text, $"expires_at={typed.Value.Info.ExpiresAt:O}");
        StringAssert.Contains(writtenPlain.Text, "expires_at=;");
    }

    [TestMethod]
    public async Task ReadKey_AKeyOfAnotherType_WritesNoValue()
    {
        var (serving, factory) = await ComposeWithFactoryAsync();
        await using var running = serving;
        await ExchangeAsync(running, factory, "RPUSH lst a\r\nQUIT\r\n");
        var written = new TextWriterOfResult();

        await RunAsync(running, "read_key", Key("lst"), written);

        StringAssert.Contains(written.Text, "type=list");
        Assert.IsFalse(written.Text.Contains("value=", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ReadKey_AbsentKeyOrBadDatabase_IsRefusedWithTheTypedMembersReason()
    {
        await using var serving = await ComposeAsync();
        var badDatabase = Key("k");
        badDatabase["database"] = StoreArgumentValue.Integer(99);

        var absent = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(serving, "read_key", Key("absent"), new TextWriterOfResult()));
        var refused = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(serving, "read_key", badDatabase, new TextWriterOfResult()));

        Assert.AreEqual(serving.Stores.ReadKey(0, "absent"u8.ToArray()).Reason, absent.Message);
        Assert.AreEqual(serving.Stores.ReadKey(99, "k"u8.ToArray()).Reason, refused.Message);
    }

    [TestMethod]
    public async Task ListKeys_WritesEachKeyInOrderWithItsFactsAndHasMore()
    {
        await using var serving = await ComposeAsync();
        foreach (var name in new[] { "a", "b", "c" })
        {
            await RunAsync(serving, "set_key", SetKeyArguments(name, name), new TextWriterOfResult());
        }

        var all = new TextWriterOfResult();
        var page = new TextWriterOfResult();
        var next = new TextWriterOfResult();
        var pageArguments = ListArguments();
        pageArguments["limit"] = StoreArgumentValue.Integer(2);
        var nextArguments = ListArguments();
        nextArguments["after"] = StoreArgumentValue.Bytes("b"u8.ToArray());

        await RunAsync(serving, "list_keys", ListArguments(), all);
        await RunAsync(serving, "list_keys", pageArguments, page);
        await RunAsync(serving, "list_keys", nextArguments, next);

        var typed = serving.Stores.ListKeys(0, "*");
        Assert.AreEqual(3, typed.Value!.Keys.Count);
        StringAssert.Contains(all.Text, "has_more=False");
        StringAssert.Contains(all.Text, "[{key=");
        Assert.AreEqual(3, all.Text.Split("type=string").Length - 1);
        StringAssert.Contains(page.Text, "has_more=True");
        Assert.AreEqual(2, page.Text.Split("type=string").Length - 1);
        Assert.AreEqual(1, next.Text.Split("type=string").Length - 1);
    }

    [TestMethod]
    public async Task ListKeys_ABadLimitOrDatabase_IsRefusedWithTheTypedMembersReason()
    {
        await using var serving = await ComposeAsync();
        var noLimit = ListArguments();
        noLimit["limit"] = StoreArgumentValue.Integer(0);
        var hugeLimit = ListArguments();
        hugeLimit["limit"] = StoreArgumentValue.Integer(long.MaxValue);
        var badDatabase = ListArguments();
        badDatabase["database"] = StoreArgumentValue.Integer(-5);

        foreach (var arguments in new[] { noLimit, hugeLimit, badDatabase })
        {
            var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(serving, "list_keys", arguments, new TextWriterOfResult()));
            Assert.AreEqual("The limit must be 1 to 1000 and the database 0 to 15.", refusal.Message);
        }
    }

    [TestMethod]
    public async Task RunOperation_WithNoRedisListenUrl_IsRefusedAsNoStoreHeldAndTheTypedMembersKeepTheirAnswers()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "http://127.0.0.1:0"], []).CommandLine!,
            new StartTestSeams(new FakeListenerFactory()).Seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        await using var serving = start.Serving!;

        var refusal = await Assert.ThrowsExactlyAsync<StoreNotFoundException>(() => RunAsync(serving, "read_key", Key("k"), new TextWriterOfResult()));

        Assert.AreEqual("no store named 'keyspace' is held by this instance", refusal.Message);
        Assert.AreEqual(ComposedReadOutcome.NotFound, serving.Stores.ReadKey(0, "k"u8.ToArray()).Outcome);
        Assert.IsEmpty(serving.Stores.ListKeys(0, "*").Value!.Keys);
    }

    private static Dictionary<string, StoreArgumentValue> Key(string key) =>
        new() { ["database"] = StoreArgumentValue.Integer(0), ["key"] = StoreArgumentValue.Bytes(Encoding.ASCII.GetBytes(key)) };

    private static Dictionary<string, StoreArgumentValue> SetKeyArguments(string key, string value)
    {
        var arguments = Key(key);
        arguments["value"] = StoreArgumentValue.Bytes(Encoding.ASCII.GetBytes(value));
        return arguments;
    }

    private static Dictionary<string, StoreArgumentValue> ListArguments() =>
        new() { ["database"] = StoreArgumentValue.Integer(0), ["pattern"] = StoreArgumentValue.Text("*") };

    private Task RunAsync(ComposedServing serving, string operation, Dictionary<string, StoreArgumentValue> arguments, IStoreResultWriter writer) =>
        serving.Stores.RunOperationAsync(StoreName.Keyspace, operation, arguments, writer, TestContext.CancellationToken);

    private async Task<ComposedServing> ComposeAsync() => (await ComposeWithFactoryAsync()).Serving;

    private async Task<(ComposedServing Serving, FakeListenerFactory Factory)> ComposeWithFactoryAsync()
    {
        var factory = new FakeListenerFactory();
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", ListenUrl], ["redis", "rediss"]).CommandLine!,
            new StartTestSeams(factory).Seams with { AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        return (start.Serving!, factory);
    }

    private async Task ExchangeAsync(ComposedServing serving, FakeListenerFactory factory, string request)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
        await factory.ConnectionsFor(ListenUrl).WriteAsync(connection, TestContext.CancellationToken);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;
    }

    // Records every member written as name=value, lists as [ ... ], so a test can read what an operation wrote.
    private sealed class TextWriterOfResult : IStoreResultWriter
    {
        private readonly StringBuilder text = new();

        public string Text => text.ToString();

        void IStoreResultWriter.Text(string name, string? value) => text.Append(name).Append('=').Append(value).Append(';');

        public void Number(string name, long value) => text.Append(name).Append('=').Append(value).Append(';');

        public void Flag(string name, bool value) => text.Append(name).Append('=').Append(value).Append(';');

        public void Bytes(string name, ReadOnlyMemory<byte> value) => text.Append(name).Append('=').Append(Convert.ToBase64String(value.Span)).Append(';');

        public void BeginList(string name) => text.Append(name).Append("=[");

        public void BeginItem() => text.Append('{');

        public void EndItem() => text.Append('}');

        public void EndList() => text.Append(']');
    }
}
