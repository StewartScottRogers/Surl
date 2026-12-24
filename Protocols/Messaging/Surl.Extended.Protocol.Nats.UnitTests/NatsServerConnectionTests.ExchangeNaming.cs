using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Nats.UnitTests;

/// <summary>
/// Every bus change a NATS client's publish makes names the publishing exchange (ADR-0124
/// decision 1, BL-2999). A SUB, an UNSUB and the connection's end change nothing on the bus.
/// </summary>
public sealed partial class NatsServerConnectionTests
{
    private const long PublishingExchange = 41;

    [TestMethod]
    [DataRow("PUB t 1\r\nx\r\n", DisplayName = "PUB")]
    [DataRow("HPUB t 12 13\r\nNATS/1.0\r\n\r\nx\r\n", DisplayName = "HPUB")]
    public async Task ServeAsync_APublishWithSubscribersAndABoundQueue_PutsItsExchangeIdOnEveryBusChange(string publish)
    {
        var events = new RecordingSurlEventPublisher();
        var bus = new Surl.MessageBus.MessageBus(TimeProvider.System, events: events);
        using var other = bus.Connect();
        other.DeclareQueue("q");
        other.BindQueue("q", "t");
        other.Subscribe("t", _ => { });
        var mark = events.Events.Count;
        var client = Connect("\"headers\":true,") + "SUB t 1\r\n" + publish + "UNSUB 1\r\nPING\r\n";
        var connection = new InMemoryConnection([Encoding.UTF8.GetBytes(client)], new IPEndPoint(IPAddress.Loopback, 4222));
        var context = Context(new ManualTimeProvider(), cancellation: TestContext.CancellationToken) with { ExchangeId = PublishingExchange };

        await new NatsServer(new UnitTestNatsAuthenticationPolicy(), bus).ServeAsync(connection, context);

        var changes = events.Events.Skip(mark).OfType<StoreChangedEvent>().ToArray();
        CollectionAssert.AreEquivalent(
            new StoreChangeName[] { StoreChange.Published, StoreChange.Enqueued, StoreChange.Delivered, StoreChange.Delivered },
            changes.Select(change => change.Change).ToArray());
        CollectionAssert.AreEqual(
            Enumerable.Repeat((long?)PublishingExchange, changes.Length).ToArray(),
            changes.Select(change => change.ExchangeId).ToArray());
    }
}
