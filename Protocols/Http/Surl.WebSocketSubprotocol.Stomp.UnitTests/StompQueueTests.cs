using System.Text;
using Surl.MessageBus;
using Surl.WebSocket;
using static Surl.WebSocketSubprotocol.Stomp.StompSessionHarness;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

// /queue/<q> destinations, written from the STOMP 1.2 text ("SEND", "SUBSCRIBE", "ACK", "NACK", "MESSAGE") and the way the stomp://
// server settles a bus queue: delivery to one consumer, ACK settles, NACK requeues, an ended subscription puts unacknowledged
// messages back. The first message a session sends has id 2 (the session itself is 1), then 3, 4.
[TestClass]
public sealed class StompQueueTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static int ReadyIn(MessageBusStore bus) => bus.Connect(null).InspectQueue("jobs").ReadyMessageCount;

    // A session subscribed to /queue/jobs with the ack mode, after it has been sent <messages> messages ("m0", "m1" ...).
    private async Task<StompSessionHarness> SubscribedAsync(string ack, int messages)
    {
        var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/queue/jobs\nack:" + ack), Token);
        for (var index = 0; index < messages; index++)
        {
            await harness.ReceiveAsync(Frame("SEND", "destination:/queue/jobs", "m" + index), Token);
        }

        await harness.Sender.WaitForSentAsync(messages, Token);
        harness.Sender.ForgetSent();

        return harness;
    }

    [TestMethod]
    public async Task ASendToAQueue_IsDeliveredToALaterSubscription_OnlyAfterItsReceipt()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SEND", "destination:/queue/jobs\nreceipt:s1", "a"), Token);

        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/queue/jobs\nreceipt:r1"), Token);
        await harness.Sender.WaitForSentAsync(3, Token);

        Assert.AreEqual("RECEIPT\nreceipt-id:s1\n\n\0", harness.Sender.Sent[0]);
        Assert.AreEqual("RECEIPT\nreceipt-id:r1\n\n\0", harness.Sender.Sent[1]);
        Assert.AreEqual("MESSAGE\ndestination:/queue/jobs\nmessage-id:2\nsubscription:s\ncontent-length:1\n\na\0", harness.Sender.Sent[2]);
    }

    [TestMethod]
    public async Task AQueueMessage_GoesToOneOfTwoSubscribers()
    {
        var bus = new MessageBusStore(TimeProvider.System);
        using var first = new StompSessionHarness(bus: bus);
        using var second = new StompSessionHarness(bus: bus);
        foreach (var harness in new[] { first, second })
        {
            await harness.ConnectAsync(Token);
            await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/queue/jobs"), Token);
        }

        await first.ReceiveAsync(Frame("SEND", "destination:/queue/jobs", "a"), Token);
        await first.ReceiveAsync(Frame("SEND", "destination:/queue/jobs", "b"), Token);
        await first.Sender.WaitForSentAsync(1, Token);
        await second.Sender.WaitForSentAsync(1, Token);

        Assert.HasCount(1, first.Sender.Sent);
        Assert.HasCount(1, second.Sender.Sent);
        Assert.AreNotEqual(first.Sender.Sent[0], second.Sender.Sent[0]);
    }

    [TestMethod]
    public async Task AMessageSentOverTheSession_IsConsumedFromTheBus()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SEND", "destination:/queue/jobs\ncontent-type:text/plain\nx-k:v", "from-stomp"), Token);
        using var other = harness.Bus.Connect(null);
        var received = new List<BusQueueDelivery>();
        var consumer = other.Consume("jobs", received.Add).Consumer!;

        consumer.Start();

        var delivery = received.Single();
        Assert.AreEqual("from-stomp", Encoding.UTF8.GetString(delivery.Message.Payload.Span));
        Assert.AreEqual("text/plain", delivery.Message.ContentType);
        Assert.AreEqual("x-k", delivery.Message.Headers.Single().Name);
    }

    [TestMethod]
    public async Task AMessageSentOverTheBus_IsDeliveredToTheSession()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/queue/jobs"), Token);

        Assert.AreEqual(MessageBusOutcome.Succeeded, harness.Bus.PublishToQueue("jobs", Message("jobs", "from-bus")));
        await harness.Sender.WaitForSentAsync(1, Token);

        Assert.AreEqual("MESSAGE\ndestination:/queue/jobs\nmessage-id:2\nsubscription:s\ncontent-length:8\n\nfrom-bus\0", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task ClientAck_SettlesTheNamedMessageAndEveryEarlierOne()
    {
        var first = await SubscribedAsync("client", 3);
        var bus = first.Bus;
        await first.ReceiveAsync(Frame("ACK", "id:3\nreceipt:a"), Token);
        first.Dispose();

        Assert.AreEqual(1, ReadyIn(bus));
        using var second = new StompSessionHarness(bus: bus);
        await second.ConnectAsync(Token);
        await second.ReceiveAsync(Frame("SUBSCRIBE", "id:t\ndestination:/queue/jobs"), Token);
        await second.Sender.WaitForSentAsync(1, Token);
        Assert.Contains("\n\nm2\0", second.Sender.Sent[0]);
    }

    [TestMethod]
    public async Task ClientAck_NeverSettlesAnotherSubscriptionsMessages()
    {
        var harness = new StompSessionHarness();
        var bus = harness.Bus;
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/queue/jobs\nack:client"), Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:t\ndestination:/queue/other\nack:client"), Token);
        await harness.ReceiveAsync(Frame("SEND", "destination:/queue/jobs", "a"), Token);
        await harness.Sender.WaitForSentAsync(1, Token);
        await harness.ReceiveAsync(Frame("SEND", "destination:/queue/other", "b"), Token);
        await harness.Sender.WaitForSentAsync(1, Token);

        await harness.ReceiveAsync(Frame("ACK", "id:3"), Token);
        harness.Dispose();

        Assert.AreEqual(1, ReadyIn(bus));
    }

    [TestMethod]
    public async Task ClientIndividualAck_SettlesOnlyTheNamedMessage()
    {
        var harness = await SubscribedAsync("client-individual", 3);
        var bus = harness.Bus;
        await harness.ReceiveAsync(Frame("ACK", "id:4"), Token);
        harness.Dispose();

        Assert.AreEqual(2, ReadyIn(bus));
    }

    [TestMethod]
    public async Task Nack_PutsTheMessageBackOnTheQueue()
    {
        using var harness = await SubscribedAsync("client-individual", 1);

        await harness.ReceiveAsync(Frame("NACK", "id:2\nreceipt:n"), Token);
        await harness.Sender.WaitForSentAsync(2, Token);

        Assert.Contains("RECEIPT\nreceipt-id:n\n\n\0", harness.Sender.Sent);
        Assert.IsTrue(harness.Sender.Sent.Any(sent => sent.StartsWith("MESSAGE\ndestination:/queue/jobs\nmessage-id:3\n", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task EndingASubscription_PutsItsUnacknowledgedMessagesBack_AndALateAckHasNoEffect()
    {
        using var harness = await SubscribedAsync("client", 1);

        await harness.ReceiveAsync(Frame("UNSUBSCRIBE", "id:s\nreceipt:u"), Token);
        await harness.ReceiveAsync(Frame("ACK", "id:2"), Token);

        Assert.AreEqual(1, ReadyIn(harness.Bus));
    }

    [TestMethod]
    public async Task EndingTheSession_PutsItsUnacknowledgedMessagesBack()
    {
        var harness = await SubscribedAsync("client", 2);
        var bus = harness.Bus;

        harness.Dispose();

        Assert.AreEqual(2, ReadyIn(bus));
    }

    [TestMethod]
    public async Task AutoAck_SettlesEachMessageOnceItIsSent()
    {
        var harness = await SubscribedAsync("auto", 2);
        var bus = harness.Bus;

        harness.Dispose();

        Assert.AreEqual(0, ReadyIn(bus));
    }

    [TestMethod]
    [DataRow("COMMIT", 0)]
    [DataRow("ABORT", 1)]
    public async Task AnAckInATransaction_SettlesOnlyAtCommit(string end, int expectedReady)
    {
        var harness = await SubscribedAsync("client-individual", 1);
        var bus = harness.Bus;
        await harness.ReceiveAsync(Frame("BEGIN", "transaction:t"), Token);
        await harness.ReceiveAsync(Frame("ACK", "id:2\ntransaction:t"), Token);

        await harness.ReceiveAsync(Frame(end, "transaction:t"), Token);
        harness.Dispose();

        Assert.AreEqual(expectedReady, ReadyIn(bus));
    }

    [TestMethod]
    public async Task ASendToAQueueInATransaction_ReachesTheQueueOnlyAtCommit()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("BEGIN", "transaction:t"), Token);
        await harness.ReceiveAsync(Frame("SEND", "destination:/queue/jobs\ntransaction:t", "a"), Token);
        Assert.AreEqual(0, ReadyIn(harness.Bus));

        await harness.ReceiveAsync(Frame("COMMIT", "transaction:t"), Token);

        Assert.AreEqual(1, ReadyIn(harness.Bus));
    }

    [TestMethod]
    [DataRow("abc")]
    [DataRow("999")]
    public async Task AnAckNamingNoOutstandingMessage_TakesNoEffect(string id)
    {
        var harness = await SubscribedAsync("client", 1);
        var bus = harness.Bus;

        await harness.ReceiveAsync(Frame("ACK", "id:" + id + "\nreceipt:a"), Token);
        harness.Dispose();

        Assert.AreEqual(1, ReadyIn(bus));
    }

    [TestMethod]
    [DataRow("SUBSCRIBE", "id:s\ndestination:/queue/jobs")]
    [DataRow("SEND", "destination:/queue/jobs")]
    public async Task AQueueTheGrantsDoNotOpenToTheAccount_IsRefused(string command, string headers)
    {
        var grants = new MessageBusConfiguration { AccessGrants = [new TopicAccessGrant("$queue/jobs", "alice", TopicAccessRights.Subscribe | TopicAccessRights.Publish)] };
        using var bob = new StompSessionHarness(account: "bob", configuration: grants);
        await bob.ConnectAsync(Token);

        await bob.ReceiveAsync(Frame(command, headers), Token);

        Assert.StartsWith("ERROR\nmessage:Access refused\n", bob.Sender.Sent.Single());
        Assert.AreEqual(MessageBusOutcome.UnknownQueue, bob.Bus.Connect("alice").InspectQueue("jobs").Outcome);
    }

    [TestMethod]
    [DataRow("SUBSCRIBE", "id:s\ndestination:/queue/jobs")]
    [DataRow("SEND", "destination:/queue/jobs")]
    public async Task AQueueBeyondTheBusLimit_IsRefusedAsAResourceLimit(string command, string headers)
    {
        var bus = new MessageBusStore(TimeProvider.System, maxQueues: 1);
        using var other = bus.Connect(null);
        _ = other.DeclareQueue("taken", new BusQueueFlags(Durable: true));
        using var harness = new StompSessionHarness(bus: bus);
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame(command, headers), Token);

        Assert.StartsWith("ERROR\nmessage:Resource limit exceeded\n", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task ASubscriptionBeyondTheBusLimit_IsRefused_WhateverItsDestination()
    {
        using var harness = new StompSessionHarness(maxSubscriptions: 1);
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:a\ndestination:/topic/t"), Token);

        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:b\ndestination:/queue/jobs"), Token);

        Assert.StartsWith("ERROR\nmessage:Too many subscriptions\n", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task AQueueMessageThatIsNotText_IsAnsweredError_AndStaysOnTheQueue()
    {
        var harness = new StompSessionHarness();
        var bus = harness.Bus;
        await harness.ConnectAsync(Token);
        using var other = bus.Connect(null);
        _ = other.DeclareQueue("jobs", new BusQueueFlags(Durable: true));
        _ = bus.PublishToQueue("jobs", new BusMessage("jobs", new byte[] { 0xFF, 0xFE }));

        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/queue/jobs"), Token);
        await harness.Sender.WaitForSentAsync(1, Token);
        await harness.Sender.WaitForCloseAsync(Token);
        harness.Dispose();

        Assert.AreEqual(((ushort)1011, "Message is not text"), harness.Sender.ClosedWith!.Value);
        Assert.AreEqual(1, ReadyIn(bus));
    }

    [TestMethod]
    public async Task AQueueMessageThatCouldNotBeSent_IsNotAcknowledged()
    {
        var harness = new StompSessionHarness();
        var bus = harness.Bus;
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/queue/jobs"), Token);
        harness.Sender.FailSendsWith = new IOException("The connection was lost");

        _ = bus.PublishToQueue("jobs", Message("jobs", "x"));
        await ((StompSession)harness.Session).Pump.WaitAsync(Token);
        harness.Dispose();

        Assert.AreEqual(1, ReadyIn(bus));
    }
}
