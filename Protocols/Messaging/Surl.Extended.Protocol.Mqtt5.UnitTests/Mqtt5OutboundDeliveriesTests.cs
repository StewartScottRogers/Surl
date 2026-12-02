using System.Threading.Channels;
using Surl.MessageBus;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// The broker as the sender of sections 4.3.2 and 4.3.3 toward one client (ADR-0093 decisions 3 and 4).
/// </summary>
[TestClass]
public sealed class Mqtt5OutboundDeliveriesTests
{
    private readonly Channel<byte[]> written = Channel.CreateUnbounded<byte[]>();
    private readonly ManualTimeProvider clock = new();
    private Mqtt5Session session = null!;

    // Run before each packet is taken as written.
    private Action? onWrite;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Acknowledge_ForNoPublishInFlight_IsIgnoredButAPubrecGetsPacketIdentifierNotFound()
    {
        var deliveries = NewDeliveries(receiveMaximum: 2);

        Assert.IsNull(deliveries.Acknowledge(Response(Mqtt5PacketType.PublishAcknowledgement, 1)));
        Assert.IsNull(deliveries.Acknowledge(Response(Mqtt5PacketType.PublishComplete, 1)));
        Assert.AreEqual(
            new Mqtt5PublishResponsePacket(Mqtt5PacketType.PublishRelease, 1, Mqtt5ReasonCode.PacketIdentifierNotFound, []),
            deliveries.Acknowledge(Response(Mqtt5PacketType.PublishReceived, 1))! with { Properties = [] });
    }

    [TestMethod]
    public async Task Acknowledge_PubrecWithAnErrorCode_EndsTheMessageAndFreesItsSlot()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var deliveries = NewDeliveries(receiveMaximum: 1);
        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);

        session.Offer(Message(BusQualityOfService.ExactlyOnce), 2, retain: false, []);
        CollectionAssert.AreEqual(new byte[] { 0x34, 0x06, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00 }, await ReadWrittenAsync());
        session.Offer(Message(BusQualityOfService.ExactlyOnce), 2, retain: false, []);
        Assert.IsNull(deliveries.Acknowledge(Response(Mqtt5PacketType.PublishReceived, 1, Mqtt5ReasonCode.UnspecifiedError)));

        CollectionAssert.AreEqual(new byte[] { 0x34, 0x06, 0x00, 0x01, 0x74, 0x00, 0x02, 0x00 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task Offer_NextPacketIdentifierStillInFlight_SkipsIt()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var deliveries = NewDeliveries(receiveMaximum: 2);
        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);
        session.LastPacketIdentifier = ushort.MaxValue;

        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        CollectionAssert.AreEqual(new byte[] { 0x32, 0x06, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00 }, await ReadWrittenAsync());
        session.LastPacketIdentifier = 0;
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);

        CollectionAssert.AreEqual(new byte[] { 0x32, 0x06, 0x00, 0x01, 0x74, 0x00, 0x02, 0x00 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task RunAsync_SessionWithMessagesInFlight_ResendsThePublishesWithDupAndThePubrelsInTheirOrder()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var deliveries = NewDeliveries(receiveMaximum: 10, inFlight:
        [
            (7, new(2, Mqtt5PacketType.PublishComplete, Delivery(2))),
            (3, new(1, Mqtt5PacketType.PublishAcknowledgement, Delivery(1))),
            (9, new(3, Mqtt5PacketType.PublishReceived, Delivery(2))),
        ]);

        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);

        CollectionAssert.AreEqual(new byte[] { 0x3A, 0x06, 0x00, 0x01, 0x74, 0x00, 0x03, 0x00 }, await ReadWrittenAsync());
        CollectionAssert.AreEqual(new byte[] { 0x62, 0x02, 0x00, 0x07 }, await ReadWrittenAsync());
        CollectionAssert.AreEqual(new byte[] { 0x3C, 0x06, 0x00, 0x01, 0x74, 0x00, 0x09, 0x00 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task RunAsync_MessageInFlightExpired_DropsItAndFreesItsSlot()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var expired = Delivery(1) with { Message = Message(BusQualityOfService.AtLeastOnce) with { ExpiresAt = clock.GetUtcNow() } };
        var deliveries = NewDeliveries(receiveMaximum: 1, inFlight: [(4, new(1, Mqtt5PacketType.PublishAcknowledgement, expired))]);
        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);

        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);

        CollectionAssert.AreEqual(new byte[] { 0x32, 0x06, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task Acknowledge_MoreInFlightThanTheReceiveMaximum_FreesASlotOnlyOnceTheExcessIsAcknowledged()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var deliveries = NewDeliveries(receiveMaximum: 1, inFlight:
        [
            (1, new(1, Mqtt5PacketType.PublishAcknowledgement, Delivery(1))),
            (2, new(2, Mqtt5PacketType.PublishAcknowledgement, Delivery(1))),
        ]);
        session.LastPacketIdentifier = 2;
        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);
        await ReadWrittenAsync();
        await ReadWrittenAsync();

        Assert.IsNull(deliveries.Acknowledge(Response(Mqtt5PacketType.PublishAcknowledgement, 1)));
        Assert.IsNull(deliveries.Acknowledge(Response(Mqtt5PacketType.PublishAcknowledgement, 2)));
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);

        CollectionAssert.AreEqual(new byte[] { 0x32, 0x06, 0x00, 0x01, 0x74, 0x00, 0x03, 0x00 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task RunAsync_MessageTakenFromTheSessionWhileItWaitsForASlot_IsNotSentAndItsSlotGoesToTheNext()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var deliveries = NewDeliveries(receiveMaximum: 1);
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        // The loop runs up to the second message's wait for the slot the first holds.
        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);
        await ReadWrittenAsync();

        Assert.IsTrue(session.TryTake(await session.PeekAsync(cancellation.Token)));
        session.Offer(Message(BusQualityOfService.AtLeastOnce) with { Payload = new byte[] { 0x63 } }, 1, retain: false, []);
        Assert.IsNull(deliveries.Acknowledge(Response(Mqtt5PacketType.PublishAcknowledgement, 1)));

        CollectionAssert.AreEqual(new byte[] { 0x32, 0x07, 0x00, 0x01, 0x74, 0x00, 0x02, 0x00, 0x63 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task Acknowledge_LatePubackForADroppedPublish_FreesNoRoomPastTheReceiveMaximum()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var deliveries = NewDeliveries(receiveMaximum: 1);
        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        await ReadWrittenAsync();
        session.DropDeliveries();
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        CollectionAssert.AreEqual(new byte[] { 0x32, 0x06, 0x00, 0x01, 0x74, 0x00, 0x02, 0x00 }, await ReadWrittenAsync());
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);

        Assert.IsNull(deliveries.Acknowledge(Response(Mqtt5PacketType.PublishAcknowledgement, 1)));

        Assert.IsFalse(deliveries.HasRoomFor(1));
        Assert.HasCount(1, session.InFlight);
        Assert.IsNull(deliveries.Acknowledge(Response(Mqtt5PacketType.PublishAcknowledgement, 2)));
        CollectionAssert.AreEqual(new byte[] { 0x32, 0x06, 0x00, 0x01, 0x74, 0x00, 0x03, 0x00 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task RunAsync_DeliveriesDroppedWhileAMessageWaitsForRoom_SendsTheNextWithoutAnAcknowledgement()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var deliveries = NewDeliveries(receiveMaximum: 1);
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        // The loop runs up to the second message's wait for the room the first holds.
        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);
        await ReadWrittenAsync();

        session.DropDeliveries();
        session.Offer(Message(BusQualityOfService.AtLeastOnce) with { Payload = new byte[] { 0x63 } }, 1, retain: false, []);

        CollectionAssert.AreEqual(new byte[] { 0x32, 0x07, 0x00, 0x01, 0x74, 0x00, 0x02, 0x00, 0x63 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task RunAsync_DeliveriesDroppedAsAMessageIsBeingSent_NeitherSendsItNorPutsItInFlight()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var sendingClock = new UnitTestCallbackTimeProvider();
        var deliveries = NewDeliveries(receiveMaximum: 2, timeProvider: sendingClock);
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        // The sending reads the clock after it has peeked the message and before it writes it.
        sendingClock.OnNextRead = () =>
        {
            session.DropDeliveries();
            session.Offer(Message(BusQualityOfService.AtLeastOnce) with { Payload = new byte[] { 0x63 } }, 1, retain: false, []);
        };

        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);

        CollectionAssert.AreEqual(new byte[] { 0x32, 0x07, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00, 0x63 }, await ReadWrittenAsync());
        Assert.HasCount(1, session.InFlight);
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task RunAsync_DeliveriesDroppedWhileResending_DoesNotResendTheDroppedPublishes()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var deliveries = NewDeliveries(receiveMaximum: 10, inFlight:
        [
            (1, new(1, Mqtt5PacketType.PublishAcknowledgement, Delivery(1))),
            (2, new(2, Mqtt5PacketType.PublishAcknowledgement, Delivery(1))),
        ]);
        session.LastPacketIdentifier = 2;
        onWrite = () =>
        {
            onWrite = null;
            session.DropDeliveries();
            session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        };

        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);

        CollectionAssert.AreEqual(new byte[] { 0x3A, 0x06, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00 }, await ReadWrittenAsync());
        CollectionAssert.AreEqual(new byte[] { 0x32, 0x06, 0x00, 0x01, 0x74, 0x00, 0x03, 0x00 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task RunAsync_PubrecArrivesForAPublishWaitingToBeResent_SendsItsPubrelAndNotThePublishAgain()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var deliveries = NewDeliveries(receiveMaximum: 10, inFlight:
        [
            (1, new(1, Mqtt5PacketType.PublishReceived, Delivery(2))),
            (2, new(2, Mqtt5PacketType.PublishReceived, Delivery(2))),
        ]);
        onWrite = () =>
        {
            onWrite = null;
            Assert.IsNotNull(deliveries.Acknowledge(Response(Mqtt5PacketType.PublishReceived, 2)));
        };

        var running = deliveries.RunAsync(CancellationToken.None, cancellation.Token);

        CollectionAssert.AreEqual(new byte[] { 0x3C, 0x06, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00 }, await ReadWrittenAsync());
        CollectionAssert.AreEqual(new byte[] { 0x62, 0x02, 0x00, 0x02 }, await ReadWrittenAsync());
        await cancellation.CancelAsync();
        await running;
    }

    [TestMethod]
    public async Task RunAsync_FinishRequestedWhileResending_ResendsTheRestAndTakesNoWaitingMessage()
    {
        using var finishing = new CancellationTokenSource();
        var deliveries = NewDeliveries(receiveMaximum: 10, inFlight:
        [
            (1, new(1, Mqtt5PacketType.PublishAcknowledgement, Delivery(1))),
            (2, new(2, Mqtt5PacketType.PublishAcknowledgement, Delivery(1))),
        ]);
        session.Offer(Message(BusQualityOfService.AtLeastOnce), 1, retain: false, []);
        onWrite = finishing.Cancel;

        await deliveries.RunAsync(finishing.Token, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new byte[] { 0x3A, 0x06, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00 }, await ReadWrittenAsync());
        CollectionAssert.AreEqual(new byte[] { 0x3A, 0x06, 0x00, 0x01, 0x74, 0x00, 0x02, 0x00 }, await ReadWrittenAsync());
        Assert.IsFalse(written.Reader.TryRead(out _));
        Assert.HasCount(2, session.InFlight);
    }

    private static BusMessage Message(BusQualityOfService qualityOfService) => new("t", Array.Empty<byte>()) { QualityOfService = qualityOfService };

    private static Mqtt5Delivery Delivery(int qualityOfService) =>
        new(Message((BusQualityOfService)qualityOfService), qualityOfService, false, []);

    private static Mqtt5PublishResponsePacket Response(Mqtt5PacketType type, ushort identifier, Mqtt5ReasonCode reasonCode = Mqtt5ReasonCode.Success) =>
        new(type, identifier, reasonCode, []);

    private Mqtt5OutboundDeliveries NewDeliveries(int receiveMaximum, (ushort Identifier, Mqtt5InFlightPublish Publish)[]? inFlight = null, TimeProvider? timeProvider = null)
    {
        var bus = new Surl.MessageBus.MessageBus(clock);
        session = new Mqtt5Session("c", bus.Connect(), bus.Names, "mqtt5", Mqtt5Session.MaxQueuedMessages, Mqtt5Session.MaxQueuedPayloadBytes);
        foreach (var (identifier, publish) in inFlight ?? [])
        {
            session.InFlight[identifier] = publish;
        }

        var client = new Mqtt5ConnectedClient("c", new Mqtt5ClientRegistration(Task.CompletedTask), null, TimeSpan.FromSeconds(30), null, TimeSpan.Zero, null) { ReceiveMaximum = receiveMaximum };
        return new Mqtt5OutboundDeliveries(
            session,
            client,
            bus.Names,
            Context(timeProvider ?? clock, TestContext.CancellationToken),
            (bytes, _) =>
            {
                onWrite?.Invoke();
                return written.Writer.WriteAsync(bytes);
            });
    }

    private async Task<byte[]> ReadWrittenAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        return await written.Reader.ReadAsync(timeout.Token);
    }
}
