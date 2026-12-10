using System.Text;
using Surl.Cli;
using Surl.Core;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The DNS zones' <c>add_zone</c>, <c>read_zone</c> and <c>list_zones</c> operations run through
/// <see cref="ComposedStores.RunOperationAsync"/> (ADR-0200 decision 5, BL-2503), compared with the typed members.
/// </summary>
[TestClass]
public sealed class DnsZoneStoreOperationsTests
{
    private const string Zone = "$TTL 60\n@ SOA ns hostmaster 1 2 3 4 30\nwww A 192.0.2.7\n";
    private const string ZoneBack = "example.com. 60 IN SOA ns.example.com. hostmaster.example.com. 1 2 3 4 30\nwww.example.com. 60 IN A 192.0.2.7\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_ADnsInstance_ListsTheThreeZoneOperationsWithTheirKinds()
    {
        await using var running = await ComposeAsync();

        var zones = running.Stores.DescribeStores().Single(store => store.Store == StoreName.Zones);

        CollectionAssert.AreEqual(new[] { "add_zone", "read_zone", "list_zones" }, zones.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Read, StoreOperationKind.List },
            zones.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(new[] { "apex", "zone_file_text", "keep_on_reset" }, zones.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
    }

    [TestMethod]
    public async Task RunOperationAsync_AddZone_SeedsAsTheTypedMemberDoesAndPublishesSeeded()
    {
        await using var running = await ComposeAsync();
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(running, "add_zone", Arguments("example.com", Zone), new RecordingWriter());

        CollectionAssert.AreEqual(new[] { "example.com." }, running.Stores.ListZoneApexes().ToArray());
        Assert.IsTrue(subscription.TryRead(out var published));
        var changed = (StoreChangedEvent)published!;
        Assert.AreEqual(StoreChange.Seeded, changed.Change);
        Assert.IsFalse(subscription.TryRead(out _));
    }

    [TestMethod]
    public async Task RunOperationAsync_AddZoneKeepOnReset_SurvivesAResetAndOneWithoutDoesNot()
    {
        await using var running = await ComposeAsync();
        var kept = Arguments("example.com", Zone);
        kept["keep_on_reset"] = StoreArgumentValue.Flag(true);
        await RunAsync(running, "add_zone", kept, new RecordingWriter());
        await RunAsync(running, "add_zone", Arguments("dropped.test", Zone), new RecordingWriter());

        await running.Stores.ResetAsync(StoreName.Zones, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "example.com." }, running.Stores.ListZoneApexes().ToArray());
    }

    [TestMethod]
    [DataRow("example.com", Zone)]
    [DataRow("bad.test", "this is not a zone file")]
    public async Task RunOperationAsync_AddZoneWithBadTextOrADuplicate_IsTheStoresRefusalInTheZoneLoadersText(string apex, string zoneFileText)
    {
        await using var running = await ComposeAsync();
        await running.Stores.SeedZoneAsync("example.com", Zone, TestContext.CancellationToken);

        var typed = await Assert.ThrowsAsync<DnsZoneFileException>(() => running.Stores.SeedZoneAsync(apex, zoneFileText, TestContext.CancellationToken));
        var generic = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(running, "add_zone", Arguments(apex, zoneFileText), new RecordingWriter()));

        Assert.AreEqual(typed.Message, generic.Message);
        CollectionAssert.AreEqual(new[] { "example.com." }, running.Stores.ListZoneApexes().ToArray());
    }

    [TestMethod]
    public async Task RunOperationAsync_ReadZone_WritesTheTextTheTypedMemberReturns()
    {
        await using var running = await ComposeAsync();
        await running.Stores.SeedZoneAsync("example.com", Zone, TestContext.CancellationToken);
        var writer = new RecordingWriter();

        await RunAsync(running, "read_zone", Apex("Example.COM"), writer);

        Assert.AreEqual(running.Stores.ReadZone("Example.COM").Value, writer.Texts["zone_file_text"]);
        Assert.AreEqual(ZoneBack, writer.Texts["zone_file_text"]);
    }

    [TestMethod]
    public async Task RunOperationAsync_ReadZoneOfAnAbsentZone_IsRefusedWithTheTypedMembersReason()
    {
        await using var running = await ComposeAsync();

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(running, "read_zone", Apex("other.test"), new RecordingWriter()));

        Assert.AreEqual(running.Stores.ReadZone("other.test").Reason, refusal.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_ReadZoneOverTheReadBound_IsRefusedAsTooLarge()
    {
        await using var running = await ComposeAsync();
        var records = string.Concat(Enumerable.Range(0, 135_000).Select(index => $"t{index} TXT \"{new string('a', 100)}\"\n"));
        await running.Stores.SeedZoneAsync("big.test", "$TTL 60\n@ SOA ns hostmaster 1 2 3 4 30\n" + records, TestContext.CancellationToken);

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(running, "read_zone", Apex("big.test"), new RecordingWriter()));

        Assert.AreEqual(running.Stores.ReadZone("big.test").Reason, refusal.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_ListZones_WritesEachApexInTheOrderAddedAndPublishesNothing()
    {
        await using var running = await ComposeAsync();
        await running.Stores.SeedZoneAsync("example.com", Zone, TestContext.CancellationToken);
        await running.Stores.SeedZoneAsync("other.test", Zone, TestContext.CancellationToken);
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());
        var writer = new RecordingWriter();

        await RunAsync(running, "list_zones", [], writer);

        CollectionAssert.AreEqual(running.Stores.ListZoneApexes().ToArray(), writer.Apexes.ToArray());
        CollectionAssert.AreEqual(new[] { "example.com.", "other.test." }, writer.Apexes.ToArray());
        Assert.IsFalse(subscription.TryRead(out _));
    }

    [TestMethod]
    public void Members_NoZonesHeld_KeepTodaysAnswers()
    {
        var empty = DnsZoneStoreRegistration.ListZoneApexes(null);
        var read = DnsZoneStoreRegistration.ReadZone(null, "example.com", 100);

        Assert.IsEmpty(empty);
        Assert.AreEqual(ComposedReadOutcome.NotFound, read.Outcome);
        Assert.ThrowsExactly<InvalidOperationException>(() => DnsZoneStoreRegistration.SeedZoneAsync(null, "a.test", Zone, false, TestContext.CancellationToken));
        Assert.ThrowsExactly<ArgumentNullException>(() => DnsZoneStoreRegistration.ReadZone(null, null!, 100));
    }

    [TestMethod]
    public async Task SeedZoneAsync_ACancelledToken_ThrowsBeforeSeeding()
    {
        await using var running = await ComposeAsync();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => running.Stores.SeedZoneAsync("example.com", Zone, cancelled.Token));

        Assert.IsEmpty(running.Stores.ListZoneApexes());
    }

    [TestMethod]
    public async Task Registration_ForwardsEveryStoreMemberToTheControlEntry()
    {
        var set = new Surl.Extended.Protocol.DnsQuery.DnsZoneSet();
        set.SeedZone("example.com", Zone, keepOnReset: false);
        var store = DnsZoneStoreRegistration.For(set);

        var snapshot = await store.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken);
        await store.ResetAsync(TestContext.CancellationToken);
        await store.LoadAsync(null!, TestContext.CancellationToken);
        await store.SaveAsync(null!, TestContext.CancellationToken);

        Assert.AreEqual(StoreName.Zones, store.Name);
        CollectionAssert.AreEqual(BuiltInStoreOrder.Before(store.Name).ToArray(), store.Dependencies.ToArray());
        CollectionAssert.AreEqual(new[] { StoreName.Content }, store.LoadsAfter.ToArray());
        Assert.IsEmpty(store.Agreements);
        Assert.IsNull(store.FolderName);
        Assert.IsGreaterThan(0, snapshot.ByteCount);
        Assert.IsEmpty(set.Apexes);
    }

    private static Dictionary<string, StoreArgumentValue> Apex(string apex) =>
        new() { ["apex"] = StoreArgumentValue.Text(apex) };

    private static Dictionary<string, StoreArgumentValue> Arguments(string apex, string zoneFileText) =>
        new() { ["apex"] = StoreArgumentValue.Text(apex), ["zone_file_text"] = StoreArgumentValue.Text(zoneFileText) };

    private Task RunAsync(ComposedServing running, string operation, Dictionary<string, StoreArgumentValue> arguments, IStoreResultWriter writer) =>
        running.Stores.RunOperationAsync(StoreName.Zones, operation, arguments, writer, TestContext.CancellationToken);

    private async Task<ComposedServing> ComposeAsync()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "dns://127.0.0.1:5300"], ["dns"]).CommandLine!,
            new StartTestSeams(new FakeListenerFactory()).Seams with { AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        return start.Serving!;
    }

    private sealed class RecordingWriter : IStoreResultWriter
    {
        public Dictionary<string, string?> Texts { get; } = [];

        public List<string?> Apexes { get; } = [];

        public void Text(string name, string? value)
        {
            Texts[name] = value;
            if (name == "apex")
            {
                Apexes.Add(value);
            }
        }

        public void Number(string name, long value)
        {
        }

        public void Flag(string name, bool value)
        {
        }

        public void Bytes(string name, ReadOnlyMemory<byte> value)
        {
        }

        public void BeginList(string name)
        {
        }

        public void BeginItem()
        {
        }

        public void EndItem()
        {
        }

        public void EndList()
        {
        }
    }
}
