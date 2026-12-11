using System.Text;
using Surl.Core;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The DNS zones under whole-instance seed, reset, snapshot and restore (ADR-0158 decisions 3 to 6; BL-1165), over a
/// <see cref="TestStoreInstance"/> that serves no zone over DNS; the answers a served zone gives are
/// <c>DnsZoneStoreTests</c> in Composition.UnitTests.
/// </summary>
[TestClass]
public sealed class DnsZoneStoreSeedTests
{
    private const string ExampleZone =
        "$TTL 3600\n@ IN SOA ns.example.com. host.example.com. 1 7200 3600 1209600 300\nwww IN A 192.0.2.1\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Stores_ResetAsync_KeepsAZoneSeededToBeKeptAndDropsOneSeededWithoutTheFlag()
    {
        await using var running = Create();
        await running.Stores.SeedZoneAsync("example.com", ExampleZone, keepOnReset: true, TestContext.CancellationToken);
        await running.Stores.SeedZoneAsync(
            "dropped.test",
            ExampleZone.Replace("example.com", "dropped.test", StringComparison.Ordinal),
            TestContext.CancellationToken);

        await running.Stores.ResetAsync(StoreKind.Zones, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "example.com." }, running.Stores.ListZoneApexes().ToArray());
    }

    [TestMethod]
    public async Task Registration_Reset_ReturnsToTheZonesLoadedFromTheDirectory()
    {
        var zones = new DnsZoneSet();
        zones.Add("example.com.zone", Encoding.UTF8.GetBytes(ExampleZone));
        zones.SeedZone("seeded.test", ExampleZone.Replace("example.com", "seeded.test", StringComparison.Ordinal));
        var registration = DnsZoneStoreRegistration.For(zones);

        await registration.ResetAsync(TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "example.com." }, zones.Apexes.Select(apex => apex.ToString()).ToArray());
    }

    [TestMethod]
    public async Task Stores_SeedZoneAsync_PublishesItsChangesOnTheInstancesStream()
    {
        await using var running = Create();
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await running.Stores.SeedZoneAsync("example.com", ExampleZone, TestContext.CancellationToken);
        var snapshot = await running.Stores.TakeSnapshotAsync(StoreKind.Zones, TestContext.CancellationToken);
        await running.Stores.ResetAsync(StoreKind.Zones, TestContext.CancellationToken);
        await running.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        List<(StoreChangeName Change, string Name)> changes = [];
        while (subscription.TryRead(out var surlEvent))
        {
            var changed = (StoreChangedEvent)surlEvent!;
            changes.Add((changed.Change, changed.Name));
        }

        CollectionAssert.AreEqual(
            new (StoreChangeName, string)[] { (StoreChange.Seeded, "example.com."), (StoreChange.Reset, string.Empty), (StoreChange.Restored, string.Empty) },
            changes);
    }

    [TestMethod]
    public async Task Stores_SeedZoneAsync_RefusesACancelledTokenAndAnInstanceWithoutDns()
    {
        await using var running = Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var without = TestComposedStores.Create(
            running.Stores.Content, running.Stores.MetadataIndex, running.Stores.Mail, running.Stores.Bus, running.Stores.Accounts);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => running.Stores.SeedZoneAsync("example.com", ExampleZone, cancelled.Token));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => without.SeedZoneAsync("example.com", ExampleZone, TestContext.CancellationToken));
    }

    private static TestStoreInstance Create() => TestStoreInstance.Create(allowAnonymous: true, withZones: true);
}
