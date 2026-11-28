using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// The one-shot read within the client's Receive Maximum (BL-2167; MQTT 5.0 section 4.9, ADR-0093
/// decision 9): while the retained QoS 1 and 2 messages outnumber it, the broker reads what the
/// client sends, so each acknowledgement lets the next message go, and <c>DISCONNECT</c>
/// <c>0x00</c> follows the last.
/// </summary>
public sealed partial class Mqtt5BrokerTests
{
    // SUBACK for Packet Identifier 1: no properties, both filters granted the QoS they asked for.
    private static readonly byte[] SubackBothQos1 = [0x90, 0x05, 0x00, 0x01, 0x00, 0x01, 0x01];
    private static readonly byte[] SubackBothQos2 = [0x90, 0x05, 0x00, 0x01, 0x00, 0x02, 0x02];

    // PUBLISH, RETAIN 1, topic "t" or "u", the Packet Identifier, no properties, payload "hi".
    private static readonly byte[] RetainedQos1OnT = [0x33, 0x08, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00, 0x68, 0x69];
    private static readonly byte[] RetainedQos1OnU = [0x33, 0x08, 0x00, 0x01, 0x75, 0x00, 0x02, 0x00, 0x68, 0x69];
    private static readonly byte[] RetainedQos2OnT = [0x35, 0x08, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00, 0x68, 0x69];
    private static readonly byte[] RetainedQos2OnU = [0x35, 0x08, 0x00, 0x01, 0x75, 0x00, 0x02, 0x00, 0x68, 0x69];

    private static readonly byte[] Puback1 = [0x40, 0x02, 0x00, 0x01];
    private static readonly byte[] Puback2 = [0x40, 0x02, 0x00, 0x02];
    private static readonly byte[] Pubrec1 = [0x50, 0x02, 0x00, 0x01];
    private static readonly byte[] Pubrec2 = [0x50, 0x02, 0x00, 0x02];
    private static readonly byte[] Pubrel1 = [0x62, 0x02, 0x00, 0x01];
    private static readonly byte[] Pubcomp1 = [0x70, 0x02, 0x00, 0x01];

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWithMoreQos1MessagesThanTheReceiveMaximum_SendsEachAfterAPubackThenDisconnect0x00_MQTT5_4_9()
    {
        var (client, published) = await ConnectOneShotReaderAsync(qualityOfService: 1);

        client.Send(Subscribe(1, ("t", 1), ("u", 1)));
        CollectionAssert.AreEqual(SubackBothQos1, await client.ReadPacketAsync());
        CollectionAssert.AreEqual(RetainedQos1OnT, await client.ReadPacketAsync());
        client.Send(Puback1);
        CollectionAssert.AreEqual(RetainedQos1OnU, await client.ReadPacketAsync());
        client.Send(Puback2);

        CollectionAssert.AreEqual(DisconnectNormally, await client.ReadPacketAsync());
        Assert.IsEmpty(await client.ServingEndedAsync());
        Assert.IsEmpty(published);
    }

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWithMoreQos2MessagesThanTheReceiveMaximum_SendsEachAfterAPubcompThenDisconnect0x00_MQTT5_4_9()
    {
        var (client, published) = await ConnectOneShotReaderAsync(qualityOfService: 2);

        client.Send(Subscribe(1, ("t", 2), ("u", 2)));
        CollectionAssert.AreEqual(SubackBothQos2, await client.ReadPacketAsync());
        CollectionAssert.AreEqual(RetainedQos2OnT, await client.ReadPacketAsync());
        client.Send(Pubrec1);
        CollectionAssert.AreEqual(Pubrel1, await client.ReadPacketAsync());
        client.Send(Pubcomp1);
        CollectionAssert.AreEqual(RetainedQos2OnU, await client.ReadPacketAsync());
        client.Send(Pubrec2);

        CollectionAssert.AreEqual(DisconnectNormally, await client.ReadPacketAsync());
        Assert.IsEmpty(await client.ServingEndedAsync());
        Assert.IsEmpty(published);
    }

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWithASecondSubscribeWhileWaitingForAPuback_DoesNotAnswerIt()
    {
        var log = new RecordingExchangeLog();
        var (client, _) = await ConnectOneShotReaderAsync(qualityOfService: 1, log);

        client.Send(Subscribe(1, ("t", 1), ("u", 1)));
        CollectionAssert.AreEqual(SubackBothQos1, await client.ReadPacketAsync());
        CollectionAssert.AreEqual(RetainedQos1OnT, await client.ReadPacketAsync());
        client.Send(Subscribe(2, ("t", 1)));
        client.Send(PingRequest);
        CollectionAssert.AreEqual(new byte[] { 0xD0, 0x00 }, await client.ReadPacketAsync());
        client.Send(Puback1);

        CollectionAssert.AreEqual(RetainedQos1OnU, await client.ReadPacketAsync());
        CollectionAssert.AreEqual(DisconnectNormally, await client.ReadPacketAsync());
        Assert.IsEmpty(await client.ServingEndedAsync());
        CollectionAssert.Contains(
            log.Notes.ToArray(),
            "A SUBSCRIBE arrived while the one-shot read was sending its retained messages; not answered.");
    }

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWithADisconnectInsteadOfAPuback_SendsNothingMoreAndDiscardsTheWill()
    {
        var (client, published) = await ConnectOneShotReaderAsync(qualityOfService: 1);

        client.Send(Subscribe(1, ("t", 1), ("u", 1)));
        CollectionAssert.AreEqual(SubackBothQos1, await client.ReadPacketAsync());
        CollectionAssert.AreEqual(RetainedQos1OnT, await client.ReadPacketAsync());

        Assert.IsEmpty(await client.DisconnectAsync());
        Assert.IsEmpty(published);
    }

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWithTheConnectionLostBeforeThePuback_PublishesTheWill()
    {
        var (client, published) = await ConnectOneShotReaderAsync(qualityOfService: 1);

        client.Send(Subscribe(1, ("t", 1), ("u", 1)));
        CollectionAssert.AreEqual(SubackBothQos1, await client.ReadPacketAsync());
        CollectionAssert.AreEqual(RetainedQos1OnT, await client.ReadPacketAsync());
        client.Abort();

        Assert.IsEmpty(await client.ServingEndedAsync());
        Assert.ContainsSingle(published.Where(message => message.Topic == "w"));
    }

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWithNoPubackWithinTheKeepAlive_SendsDisconnect0x8DAndPublishesTheWill_MQTT5_3_1_2_22()
    {
        var clock = new ManualTimeProvider();
        var (client, published) = await ConnectOneShotReaderAsync(qualityOfService: 1, clock: clock);

        client.Send(Subscribe(1, ("t", 1), ("u", 1)));
        CollectionAssert.AreEqual(SubackBothQos1, await client.ReadPacketAsync());
        CollectionAssert.AreEqual(RetainedQos1OnT, await client.ReadPacketAsync());
        // The broker may still be on its way to the read whose Keep Alive timer the clock must fire.
        Assert.IsTrue(SpinWait.SpinUntil(() => clock.PendingTimerCount == 1, TimeSpan.FromSeconds(30)));
        // One and a half times the Keep Alive of 30 seconds.
        clock.Advance(TimeSpan.FromSeconds(45));

        CollectionAssert.AreEqual(Disconnect(0x8D), await client.ReadPacketAsync());
        Assert.IsEmpty(await client.ServingEndedAsync());
        Assert.ContainsSingle(published.Where(message => message.Topic == "w"));
    }

    // A client with Receive Maximum 1 and a Will, on a one-shot broker retaining "hi" on "t" and "u",
    // and what is published on that broker's bus from then on.
    private async Task<(Mqtt5TestClient Client, IEnumerable<BusMessage> Published)> ConnectOneShotReaderAsync(
        int qualityOfService,
        RecordingExchangeLog? log = null,
        ManualTimeProvider? clock = null)
    {
        var state = NewState();
        var published = PublishedOn(state);
        foreach (var topic in (string[])["t", "u"])
        {
            state.Bus.Publish(new BusMessage(topic, "hi"u8.ToArray()) { Retain = true, QualityOfService = (BusQualityOfService)qualityOfService });
        }

        published.Clear();
        var client = await Mqtt5TestClient.ConnectAsync(
            Broker(state, disconnectsAfterRetained: true),
            Context(clock ?? new ManualTimeProvider(), TestContext.CancellationToken, log: log),
            Connect("s", properties: [Mqtt5Property.FromInteger(Mqtt5PropertyIdentifier.ReceiveMaximum, 1)], will: Will()));
        return (client, published);
    }
}
