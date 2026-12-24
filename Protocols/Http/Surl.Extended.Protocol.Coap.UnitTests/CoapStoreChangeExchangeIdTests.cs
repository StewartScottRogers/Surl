using System.Net;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Coap;

/// <summary>
/// Every change a CoAP request makes to the content store names the exchange it came through, and so
/// does the out-of-space question asked of the fault plan (ADR-0124 decision 1, ADR-0168 decision 1).
/// The datagrams are written by hand from RFC 7252 section 3 and RFC 7959 section 2.2.
/// </summary>
[TestClass]
public sealed class CoapStoreChangeExchangeIdTests
{
    private const long ExchangeId = 7;

    private static readonly CoapAccessRules Anonymous = new(AllowsAnonymous: true, IsLoginRequiredToRead: () => false);

    [TestMethod]
    public async Task ServeAsync_PutPostAndDelete_RecordStoreChangesWithTheIdOfTheirExchange()
    {
        var events = new RecordingSurlEventPublisher();
        var store = new CoapTestStore(CoapTestStore.Uploads, events: events).WithDirectory("box");

        await ServeAsync(
            store,
            [0x40, 0x03, 0x00, 0x01, 0xB5, .. "n.txt"u8, 0xFF, .. "one"u8], // PUT creates
            [0x40, 0x02, 0x00, 0x02, 0xB5, .. "n.txt"u8, 0xFF, .. "two"u8], // POST appends
            [0x40, 0x02, 0x00, 0x03, 0xB3, .. "box"u8, 0xFF, .. "new"u8], // POST into a directory
            [0x40, 0x03, 0x00, 0x04, 0xB5, .. "b.txt"u8, 0xD0, 0x03, 0xFF, .. "block"u8], // PUT by Block1 0/0/16
            [0x40, 0x04, 0x00, 0x05, 0xB5, .. "n.txt"u8]); // DELETE

        var changes = events.Events.OfType<StoreChangedEvent>().ToArray();
        Assert.HasCount(5, changes);
        CollectionAssert.AreEqual(new long?[] { ExchangeId, ExchangeId, ExchangeId, ExchangeId, ExchangeId }, changes.Select(change => change.ExchangeId).ToArray());
        Assert.AreEqual(StoreChange.Deleted, changes[^1].Change);
    }

    [TestMethod]
    public async Task ServeAsync_Put_AsksTheFaultPlanWithTheExchangeAndItsListener()
    {
        var faults = new ScriptedFaultPlan();
        var store = new CoapTestStore(CoapTestStore.Uploads, faults: faults);

        await ServeAsync(store, [0x40, 0x03, 0x00, 0x01, 0xB5, .. "n.txt"u8, 0xFF, .. "one"u8]);

        var point = faults.Points.Single(asked => asked.Stage == FaultStage.StoreWrite);
        Assert.AreEqual(ExchangeId, point.ExchangeId);
        Assert.AreEqual("coap://127.0.0.1:5683/", point.ListenUrl);
        Assert.AreEqual("coap", point.Scheme);
        Assert.IsNull(point.Account);
    }

    // One flow of the exchange, until the server has answered every datagram.
    private static async Task ServeAsync(CoapTestStore store, byte[] first, params byte[][] later)
    {
        await using var flow = new InMemoryDatagramFlow(first, later.Select(datagram => (ReadOnlyMemory<byte>)datagram));
        using var exchange = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var context = new ExchangeContext(
            ExchangeId,
            new ListenUrl("coap", "127.0.0.1", 5683).WithBoundPort(5683),
            new IPEndPoint(IPAddress.Loopback, 5683),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            new ManualTimeProvider(),
            exchange.Token);
        var server = new CoapProtocolServer(store.Store, Anonymous, new UnitTestCoapRandomSource());

        var serving = server.ServeAsync(flow, context);
        while (flow.SentDatagrams.Count < later.Length + 1)
        {
            exchange.Token.ThrowIfCancellationRequested();
            await Task.Delay(5);
        }

        await exchange.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
    }
}
