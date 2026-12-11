using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.Amqp0;
using Surl.Extended.Protocol.Kafka;
using Surl.Extended.Protocol.Mqtt5;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The AMQP 0-9-1, Kafka and MQTT 5 broker stores built over brokers made directly, with no server started
/// (ADR-0159 decisions 2 to 4, ADR-0206, BL-2574): none registered without a broker, one change published per reset and restore.
/// </summary>
[TestClass]
public sealed class BrokerStoreRegistrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void For_NoBrokers_IsNull()
    {
        var events = new SurlEventStream(TimeProvider.System);

        Assert.IsNull(Amqp0ExchangeStoreRegistration.For([], events));
        Assert.IsNull(KafkaBrokerStoreRegistration.For([], events));
        Assert.IsNull(Mqtt5SessionStoreRegistration.For([], events));
    }

    [TestMethod]
    public async Task Amqp0Stores_ResetAndRestore_PublishOneExchangesChangeEach()
    {
        var bus = new MessageBus.MessageBus(TimeProvider.System);
        var broker = new Amqp0Broker(TestAuthenticationPolicy.AllowingAnonymous(), bus);
        await using var instance = TestStoreInstance.Create(additionalStoresOverEvents: [events => Amqp0ExchangeStoreRegistration.For([broker], events)!]);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        var snapshot = await instance.Stores.TakeSnapshotAsync(StoreKind.Exchanges, TestContext.CancellationToken);
        await instance.Stores.ResetAsync(StoreKind.Exchanges, TestContext.CancellationToken);
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new (StoreName, StoreChangeName)[] { (StoreKind.Exchanges, StoreChange.Reset), (StoreKind.Exchanges, StoreChange.Restored) },
            TestStoreChanges.Drain(subscription).Select(change => (change.Store, change.Change)).ToArray());
        Assert.AreEqual(StoreKind.Exchanges, instance.Stores.RegisteredStoreOrder[^1]);
    }

    [TestMethod]
    public async Task Amqp0For_BrokersKeepingExchangesInFiles_RefuseResetAndSnapshot()
    {
        var bus = new MessageBus.MessageBus(TimeProvider.System);
        var broker = new Amqp0Broker(TestAuthenticationPolicy.AllowingAnonymous(), bus);
        await broker.LoadExchangesAsync(
            new Amqp0ExchangeFiles(new InMemoryContentFileSystem(TimeProvider.System), Path.Join(InMemoryContentFileSystem.RootPath, ".surl")), TestContext.CancellationToken);
        var registration = Amqp0ExchangeStoreRegistration.For([broker], new SurlEventStream(TimeProvider.System))!;

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => registration.ResetAsync(TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => registration.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task KafkaStores_SnapshotResetRestore_PublishOneProducersChangeEach()
    {
        var broker = new KafkaBroker(TestAuthenticationPolicy.AllowingAnonymous(), []);
        await using var instance = TestStoreInstance.Create(additionalStoresOverEvents: [events => KafkaBrokerStoreRegistration.For([broker], events)!]);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        var snapshot = await instance.Stores.TakeSnapshotAsync(StoreKind.Producers, TestContext.CancellationToken);
        await instance.Stores.ResetAsync(StoreKind.Producers, TestContext.CancellationToken);
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new (StoreName, StoreChangeName)[] { (StoreKind.Producers, StoreChange.Reset), (StoreKind.Producers, StoreChange.Restored) },
            TestStoreChanges.Drain(subscription).Select(change => (change.Store, change.Change)).ToArray());
        Assert.AreEqual(StoreKind.Producers, instance.Stores.RegisteredStoreOrder[^1]);
    }

    [TestMethod]
    public async Task Mqtt5Stores_ResetAndRestore_PublishOneSessionsChangeEach()
    {
        var bus = new MessageBus.MessageBus(TimeProvider.System);
        var broker = new Mqtt5Broker(new Mqtt5BrokerState(bus), TestAuthenticationPolicy.AllowingAnonymous());
        await using var instance = TestStoreInstance.Create(additionalStoresOverEvents: [events => Mqtt5SessionStoreRegistration.For([broker], events)!]);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        var snapshot = await instance.Stores.TakeSnapshotAsync(StoreKind.Sessions, TestContext.CancellationToken);
        await instance.Stores.ResetAsync(StoreKind.Sessions, TestContext.CancellationToken);
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new (StoreName, StoreChangeName)[] { (StoreKind.Sessions, StoreChange.Reset), (StoreKind.Sessions, StoreChange.Restored) },
            TestStoreChanges.Drain(subscription).Select(change => (change.Store, change.Change)).ToArray());
        Assert.AreEqual(StoreKind.Sessions, instance.Stores.RegisteredStoreOrder[^1]);
    }
}
