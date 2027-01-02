using System.Text;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using static Surl.WebSocketSubprotocol.Stomp.StompSessionHarness;

namespace Surl.WebSocketSubprotocol.Stomp;

// The frames and their headers are written from the STOMP 1.2 specification (stomp.github.io/stomp-specification-1.2.html:
// "STOMP Frames", "Client Frames", "Server Frames", "Value Encoding", "Heart-beating"), never from a client's output. Ids are drawn
// from a counting source: the session is 1, and the next id each session draws is 2, then 3.
[TestClass]
public sealed class StompSessionTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task Connect_IsAnsweredConnected_AndPublishedBothWaysWithThePasscodeHidden()
    {
        using var harness = new StompSessionHarness();
        var connect = Frame("CONNECT", "accept-version:1.2\nhost:stomp.example\nlogin:guest\npasscode:s3cret");

        await harness.ReceiveAsync(connect, Token);

        CollectionAssert.AreEqual(new[] { "CONNECTED\nversion:1.2\nheart-beat:0,0\nsession:1\nserver:Surl\n\n\0" }, harness.Sender.Sent.ToArray());
        Assert.IsNull(harness.Sender.ClosedWith);
        var events = harness.SubprotocolEvents;
        Assert.HasCount(2, events);
        Assert.AreEqual(WebSocketSubprotocolPhase.ReceivedMessage, events[0].Phase);
        Assert.AreEqual("CONNECT", events[0].MessageType);
        Assert.AreEqual(Frame("CONNECT", "accept-version:1.2\nhost:stomp.example\nlogin:guest\npasscode:****"), events[0].Text);
        Assert.AreEqual(WebSocketSubprotocolPhase.SentMessage, events[1].Phase);
        Assert.AreEqual("CONNECTED", events[1].MessageType);
        Assert.AreEqual("v12.stomp", events[1].Subprotocol);
        Assert.AreEqual(7, events[1].ExchangeId);
        Assert.AreEqual("ws", events[1].Scheme);
    }

    [TestMethod]
    public async Task Stomp_IsHandledLikeConnect()
    {
        using var harness = new StompSessionHarness();

        await harness.ReceiveAsync(Frame("STOMP", "accept-version:1.0,1.1,1.2\nhost:stomp.example"), Token);

        Assert.StartsWith("CONNECTED\nversion:1.2\n", harness.Sender.Sent.Single());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("accept-version:1.0,1.1\n")]
    [DataRow("accept-version:1.3\n")]
    public async Task Connect_NotOfferingVersion12_IsAnsweredErrorNamingTheVersion_AndCloses(string headers)
    {
        using var harness = new StompSessionHarness();

        await harness.ReceiveAsync(Frame("CONNECT", headers + "host:stomp.example"), Token);

        Assert.StartsWith("ERROR\nmessage:Unsupported protocol version\nversion:1.2\ncontent-type:text/plain\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1002, "Unsupported protocol version"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task Connect_WithABadHeartBeat_IsAnsweredError()
    {
        using var harness = new StompSessionHarness();

        await harness.ReceiveAsync(Frame("CONNECT", "accept-version:1.2\nheart-beat:often\nreceipt:ignored"), Token);

        Assert.StartsWith("ERROR\nmessage:Invalid heart-beat\ncontent-type:text/plain\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1002, "Invalid heart-beat"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task AFrameBeforeConnect_IsAnsweredErrorNamingItsReceipt_AndCloses()
    {
        using var harness = new StompSessionHarness();

        await harness.ReceiveAsync(Frame("SEND", "destination:/topic/a\nreceipt:r1", "x"), Token);

        Assert.StartsWith("ERROR\nmessage:Not connected\nreceipt-id:r1\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1002, "Not connected"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task ASecondConnect_IsAnsweredError_NamingNoReceipt()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame("CONNECT", "accept-version:1.2\nreceipt:r2"), Token);

        Assert.StartsWith("ERROR\nmessage:Already connected\ncontent-type:text/plain\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1002, "Already connected"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    [DataRow("garbage", "Malformed frame")]
    [DataRow("SEND\ndestination:/topic/a\n\nbody-without-a-nul", "Malformed frame")]
    [DataRow("SEND\nno-colon\n\n\0", "Malformed frame")]
    public async Task AMalformedMessage_IsAnsweredError_AndCloses_EvenBeforeConnect(string text, string expected)
    {
        using var harness = new StompSessionHarness();

        await harness.ReceiveAsync(text, Token);

        Assert.StartsWith("ERROR\nmessage:" + expected + "\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1002, expected), harness.Sender.ClosedWith!.Value);
        var received = harness.SubprotocolEvents[0];
        Assert.AreEqual(WebSocketSubprotocolPhase.ReceivedMessage, received.Phase);
        Assert.AreEqual(string.Empty, received.MessageType);
        Assert.AreEqual(text, received.Text);
    }

    [TestMethod]
    public async Task ABinaryMessage_IsAnsweredError_AndClosesUnsupportedData()
    {
        using var harness = new StompSessionHarness();

        await harness.Session.ReceiveMessageAsync(new WebSocketMessage(WebSocketOpcode.Binary, [1, 2, 3]), Token);

        Assert.StartsWith("ERROR\nmessage:Message is not text\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1003, "Message is not text"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task ANullMessage_Throws()
    {
        using var harness = new StompSessionHarness();

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => harness.Session.ReceiveMessageAsync(null!, Token));
    }

    [TestMethod]
    public async Task AHeartBeatFromTheClient_IsAnsweredWithNothing_AndPublishesNothing()
    {
        using var harness = new StompSessionHarness();

        await harness.ReceiveAsync("\n", Token);
        await harness.ReceiveAsync("\r\n\r\n", Token);

        Assert.IsEmpty(harness.Sender.Sent);
        Assert.IsEmpty(harness.SubprotocolEvents);
    }

    [TestMethod]
    public async Task Subscribe_IsAnsweredReceipt_ThenEachBusMessageIsAMessageFrame()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:sub-0\ndestination:/topic/orders\nreceipt:r1"), Token);
        harness.Bus.Connect(null).Publish(Message("orders", "hello"));
        await harness.Sender.WaitForSentAsync(2, Token);
        // The MESSAGE is published as sent only after the send returns, so wait for the delivery task to end.
        harness.Dispose();
        await ((StompSession)harness.Session).Pump.WaitAsync(Token);

        CollectionAssert.AreEqual(
            new[]
            {
                "RECEIPT\nreceipt-id:r1\n\n\0",
                "MESSAGE\ndestination:/topic/orders\nmessage-id:2\nsubscription:sub-0\ncontent-length:5\n\nhello\0",
            },
            harness.Sender.Sent.ToArray());
        var sent = harness.SubprotocolEvents.Where(published => published.Phase == WebSocketSubprotocolPhase.SentMessage).ToArray();
        Assert.AreEqual("RECEIPT", sent[1].MessageType);
        Assert.AreEqual("r1", sent[1].MessageId);
        Assert.AreEqual("MESSAGE", sent[2].MessageType);
        Assert.AreEqual("2", sent[2].MessageId);
    }

    [TestMethod]
    [DataRow("client")]
    [DataRow("client-individual")]
    public async Task AMessageToASubscriptionNeedingAcknowledgement_CarriesAnAckHeader(string ack)
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/orders\nack:" + ack), Token);

        harness.Bus.Connect(null).Publish(Message("orders", "x"));
        await harness.Sender.WaitForSentAsync(1, Token);

        Assert.AreEqual("MESSAGE\ndestination:/topic/orders\nmessage-id:2\nsubscription:s\nack:2\ncontent-length:1\n\nx\0", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task Subscribe_WithAckAuto_NeedsNoAckHeader()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/orders\nack:auto"), Token);

        harness.Bus.Connect(null).Publish(Message("orders", "x"));
        await harness.Sender.WaitForSentAsync(1, Token);

        Assert.DoesNotContain("ack:", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task Send_WithAReceipt_IsAnsweredReceipt_AndReachesAnotherSubscriberWithItsHeadersAndTheBodyExact()
    {
        using var subscriber = new StompSessionHarness();
        using var publisher = new StompSessionHarness(bus: subscriber.Bus);
        await subscriber.ConnectAsync(Token);
        await publisher.ConnectAsync(Token);
        await subscriber.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/orders"), Token);

        await publisher.ReceiveAsync(Frame("SEND", "destination:/topic/orders\ncontent-type:text/plain\nx-custom:a\\cb\nreceipt:r9", "hi"), Token);
        await subscriber.Sender.WaitForSentAsync(1, Token);

        CollectionAssert.AreEqual(new[] { "RECEIPT\nreceipt-id:r9\n\n\0" }, publisher.Sender.Sent.ToArray());
        Assert.AreEqual(
            "MESSAGE\ndestination:/topic/orders\nmessage-id:2\nsubscription:s\ncontent-type:text/plain\ncontent-length:2\nx-custom:a\\cb\n\nhi\0",
            subscriber.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task Send_WithoutAReceipt_IsAnsweredWithNothing_AndASenderSubscribedItselfGetsTheMessage()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/orders"), Token);

        await harness.ReceiveAsync(Frame("SEND", "destination:/topic/orders", "mine"), Token);
        await harness.Sender.WaitForSentAsync(1, Token);

        Assert.StartsWith("MESSAGE\n", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task Send_WithAContentLength_KeepsNulOctetsInTheBody()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        var received = new List<byte[]>();
        using var reader = harness.Bus.Connect(null);
        reader.Subscribe("a", message => received.Add(message.Payload.ToArray()));

        await harness.ReceiveAsync(Frame("SEND", "destination:/topic/a\ncontent-length:3", "a\0b"), Token);

        CollectionAssert.AreEqual(new[] { (byte)'a', (byte)0, (byte)'b' }, received.Single());
    }

    [TestMethod]
    public async Task AMessageFromAnotherProtocolsBusConnection_IsDeliveredWithItsBusHeadersEscapedAndStompsOwnLeftOut()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/orders"), Token);
        var message = Message("orders", "x") with
        {
            ContentType = "text/plain",
            Headers =
            [
                new BusMessageHeader("note", "a:b"),
                new BusMessageHeader("destination", "elsewhere"),
                new BusMessageHeader("nul\0name", "v"),
                new BusMessageHeader("nul", "v\0alue"),
                new BusMessageHeader("last", "line\nbreak"),
            ],
        };

        harness.Bus.Connect(null).Publish(message);
        await harness.Sender.WaitForSentAsync(1, Token);

        Assert.AreEqual(
            "MESSAGE\ndestination:/topic/orders\nmessage-id:2\nsubscription:s\ncontent-type:text/plain\ncontent-length:1\nnote:a\\cb\nlast:line\\nbreak\n\nx\0",
            harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task AMessageWhoseBodyIsNotUtf8_IsAnsweredErrorAndClosesInternalError()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/orders"), Token);

        harness.Bus.Connect(null).Publish(new BusMessage("orders", new byte[] { 0xFF, 0xFE }));
        await harness.Sender.WaitForSentAsync(1, Token);
        await harness.Sender.WaitForCloseAsync(Token);

        Assert.StartsWith("ERROR\nmessage:Message is not text\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1011, "Message is not text"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task Unsubscribe_EndsTheSubscription_AndAnUnknownIdIsIgnored()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/orders"), Token);

        await harness.ReceiveAsync(Frame("UNSUBSCRIBE", "id:s\nreceipt:u1"), Token);
        await harness.ReceiveAsync(Frame("UNSUBSCRIBE", "id:nobody\nreceipt:u2"), Token);
        var delivered = harness.Bus.Connect(null).Publish(Message("orders", "late")).DeliveredSubscriptionCount;

        Assert.AreEqual(0, delivered);
        CollectionAssert.AreEqual(new[] { "RECEIPT\nreceipt-id:u1\n\n\0", "RECEIPT\nreceipt-id:u2\n\n\0" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task ASubscriptionIdMayBeReusedOnceItsSubscriptionEnded()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/a"), Token);
        await harness.ReceiveAsync(Frame("UNSUBSCRIBE", "id:s"), Token);

        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/a\nreceipt:again"), Token);

        CollectionAssert.AreEqual(new[] { "RECEIPT\nreceipt-id:again\n\n\0" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task Disconnect_WithAReceipt_IsAnsweredReceipt_ThenTheConnectionClosesNormally()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame("DISCONNECT", "receipt:bye"), Token);

        CollectionAssert.AreEqual(new[] { "RECEIPT\nreceipt-id:bye\n\n\0" }, harness.Sender.Sent.ToArray());
        Assert.AreEqual(((ushort)1000, "DISCONNECT"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task Disconnect_WithoutAReceipt_ClosesWithNothingSent()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);

        await harness.ReceiveFrameAsync("DISCONNECT", string.Empty, Token);

        Assert.IsEmpty(harness.Sender.Sent);
        Assert.AreEqual(((ushort)1000, "DISCONNECT"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    [DataRow("ACK")]
    [DataRow("NACK")]
    public async Task AckAndNack_AreAnsweredReceipt_WhetherOrNotTheMessageIsKnown(string command)
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame(command, "id:12345\nreceipt:a1"), Token);

        CollectionAssert.AreEqual(new[] { "RECEIPT\nreceipt-id:a1\n\n\0" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task Ack_InAnOpenTransaction_IsAnsweredReceipt()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("BEGIN", "transaction:t"), Token);

        await harness.ReceiveAsync(Frame("ACK", "id:1\ntransaction:t\nreceipt:a1"), Token);

        CollectionAssert.AreEqual(new[] { "RECEIPT\nreceipt-id:a1\n\n\0" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task ASendInATransaction_ReachesTheBusOnlyAtCommit_AndNeverAfterAbort()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        var received = new List<string>();
        using var reader = harness.Bus.Connect(null);
        reader.Subscribe("a", message => received.Add(Encoding.UTF8.GetString(message.Payload.Span)));

        await harness.ReceiveAsync(Frame("BEGIN", "transaction:keep"), Token);
        await harness.ReceiveAsync(Frame("BEGIN", "transaction:drop"), Token);
        await harness.ReceiveAsync(Frame("SEND", "destination:/topic/a\ntransaction:keep", "one"), Token);
        await harness.ReceiveAsync(Frame("SEND", "destination:/topic/a\ntransaction:drop", "never"), Token);
        await harness.ReceiveAsync(Frame("SEND", "destination:/topic/a\ntransaction:keep", "two"), Token);
        var before = received.Count;
        await harness.ReceiveAsync(Frame("COMMIT", "transaction:keep\nreceipt:c"), Token);
        await harness.ReceiveAsync(Frame("ABORT", "transaction:drop\nreceipt:x"), Token);

        Assert.AreEqual(0, before);
        CollectionAssert.AreEqual(new[] { "one", "two" }, received);
        CollectionAssert.AreEqual(new[] { "RECEIPT\nreceipt-id:c\n\n\0", "RECEIPT\nreceipt-id:x\n\n\0" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task ACommitWhoseHeldSendTheBusRefuses_IsAnsweredError()
    {
        using var harness = new StompSessionHarness(maxMessageBytes: 3);
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("BEGIN", "transaction:t"), Token);
        await harness.ReceiveAsync(Frame("SEND", "destination:/topic/a\ntransaction:t", "too long"), Token);

        await harness.ReceiveAsync(Frame("COMMIT", "transaction:t\nreceipt:c"), Token);

        Assert.StartsWith("ERROR\nmessage:Resource limit exceeded\nreceipt-id:c\n", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task Begin_PastTheLimitOnOpenTransactions_IsAnsweredError()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        for (var index = 0; index < StompSession.MaxOpenTransactions; index++)
        {
            await harness.ReceiveAsync(Frame("BEGIN", "transaction:t" + index), Token);
        }

        await harness.ReceiveAsync(Frame("BEGIN", "transaction:one-more"), Token);

        Assert.StartsWith("ERROR\nmessage:Resource limit exceeded\n", harness.Sender.Sent.Single());
        Assert.IsNotNull(harness.Sender.ClosedWith);
    }

    [TestMethod]
    [DataRow("SUBSCRIBE", "id:1", "Missing destination header")]
    [DataRow("SUBSCRIBE", "destination:/topic/a", "Missing id header")]
    [DataRow("SUBSCRIBE", "id:1\ndestination:/nowhere", "Unknown destination")]
    [DataRow("SUBSCRIBE", "id:1\ndestination:/topic/", "Unknown destination")]
    [DataRow("SUBSCRIBE", "id:1\ndestination:/topic/a\nack:sometimes", "Invalid ack mode")]
    [DataRow("SEND", "body:none", "Missing destination header")]
    [DataRow("SEND", "destination:/nowhere", "Unknown destination")]
    [DataRow("SEND", "destination:/topic/a\ntransaction:ghost", "Unknown transaction")]
    [DataRow("UNSUBSCRIBE", "receipt:r", "Missing id header")]
    [DataRow("ACK", "receipt:r", "Missing id header")]
    [DataRow("ACK", "id:1\ntransaction:ghost", "Unknown transaction")]
    [DataRow("BEGIN", "receipt:r", "Missing transaction header")]
    [DataRow("COMMIT", "transaction:ghost", "Unknown transaction")]
    [DataRow("COMMIT", "receipt:r", "Missing transaction header")]
    [DataRow("ABORT", "transaction:ghost", "Unknown transaction")]
    [DataRow("FROBNICATE", "receipt:r", "Unknown command")]
    [DataRow("SEND", "destination:/topic/a\nx:bad\\tescape", "Malformed frame")]
    [DataRow("SEND", "destination:/topic/a\ncontent-length:many", "Malformed frame")]
    public async Task AFrameTheSessionCannotServe_IsAnsweredError_AndCloses(string command, string headers, string expected)
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame(command, headers), Token);

        Assert.StartsWith("ERROR\nmessage:" + expected + "\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1002, expected), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task AnErrorNamesTheReceiptOfTheFrameAtFault()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame("SUBSCRIBE", "destination:/topic/a\nreceipt:r-7"), Token);

        Assert.StartsWith("ERROR\nmessage:Missing id header\nreceipt-id:r-7\n", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task ABodyOnAFrameThatMayHaveNone_IsAnsweredError()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:1\ndestination:/topic/a", "body"), Token);

        Assert.StartsWith("ERROR\nmessage:Frame must not have a body\n", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task Begin_OfATransactionAlreadyOpen_AndSubscribe_OfALiveId_AreAnsweredError()
    {
        using var transactions = new StompSessionHarness();
        using var subscriptions = new StompSessionHarness();
        await transactions.ConnectAsync(Token);
        await subscriptions.ConnectAsync(Token);
        await transactions.ReceiveAsync(Frame("BEGIN", "transaction:t"), Token);
        await subscriptions.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/a"), Token);

        await transactions.ReceiveAsync(Frame("BEGIN", "transaction:t"), Token);
        await subscriptions.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/b"), Token);

        Assert.StartsWith("ERROR\nmessage:Duplicate transaction\n", transactions.Sender.Sent.Single());
        Assert.StartsWith("ERROR\nmessage:Duplicate subscription id\n", subscriptions.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task Subscribe_AtTheBusLimit_IsAnsweredErrorTooManySubscriptions()
    {
        using var harness = new StompSessionHarness(maxSubscriptions: 1);
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:1\ndestination:/topic/a"), Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:2\ndestination:/topic/b"), Token);

        Assert.StartsWith("ERROR\nmessage:Too many subscriptions\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1002, "Too many subscriptions"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task Subscribe_RefusedByTheBusAccessGrants_IsAnsweredErrorAccessRefused()
    {
        var grants = new MessageBusConfiguration { AccessGrants = [new TopicAccessGrant("orders", "alice", TopicAccessRights.Subscribe)] };
        using var bob = new StompSessionHarness("bob", configuration: grants);
        using var alice = new StompSessionHarness("alice", configuration: grants);
        await bob.ConnectAsync(Token);
        await alice.ConnectAsync(Token);

        await bob.ReceiveAsync(Frame("SUBSCRIBE", "id:1\ndestination:/topic/orders"), Token);
        await alice.ReceiveAsync(Frame("SUBSCRIBE", "id:1\ndestination:/topic/orders\nreceipt:ok"), Token);

        Assert.StartsWith("ERROR\nmessage:Access refused\n", bob.Sender.Sent.Single());
        CollectionAssert.AreEqual(new[] { "RECEIPT\nreceipt-id:ok\n\n\0" }, alice.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task Send_ThatTheBusRefuses_IsAnsweredErrorNamingTheReceipt()
    {
        using var harness = new StompSessionHarness(maxMessageBytes: 3);
        await harness.ConnectAsync(Token);

        await harness.ReceiveAsync(Frame("SEND", "destination:/topic/a\nreceipt:big", "too long"), Token);

        Assert.StartsWith("ERROR\nmessage:Resource limit exceeded\nreceipt-id:big\n", harness.Sender.Sent.Single());
    }

    [TestMethod]
    public async Task AMessageIsNeverSentBeforeTheReceiptThatAnswersItsSubscribe()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        harness.Sender.HoldNextSend();

        var receiving = harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/t\nreceipt:first"), Token);
        await harness.Sender.SendHeldAsync();
        var published = harness.Bus.Connect(null).Publish(Message("t", "early"));
        harness.Sender.ReleaseHeldSend();
        await receiving;
        await harness.Sender.WaitForSentAsync(2, Token);

        Assert.AreEqual(1, published.DeliveredSubscriptionCount);
        Assert.AreEqual("RECEIPT\nreceipt-id:first\n\n\0", harness.Sender.Sent[0]);
        Assert.StartsWith("MESSAGE\n", harness.Sender.Sent[1]);
    }

    [TestMethod]
    public async Task AMessageQueuedForASessionThatEnded_IsNotSent()
    {
        var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/t"), Token);
        harness.Sender.HoldNextSend();
        using var other = harness.Bus.Connect(null);
        other.Publish(Message("t", "first"));
        await harness.Sender.SendHeldAsync();
        other.Publish(Message("t", "second"));

        harness.Dispose();
        harness.Dispose();
        harness.Sender.ReleaseHeldSend();
        await ((StompSession)harness.Session).Pump.WaitAsync(Token);

        Assert.HasCount(1, harness.Sender.Sent);
        Assert.Contains("first", harness.Sender.Sent[0]);
        Assert.AreEqual(0, other.Publish(Message("t", "third")).DeliveredSubscriptionCount);
    }

    [TestMethod]
    public async Task AMessageQueuedForAnUnsubscribedSubscription_IsNotSent()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/t"), Token);
        harness.Sender.HoldNextSend();
        using var other = harness.Bus.Connect(null);
        other.Publish(Message("t", "first"));
        await harness.Sender.SendHeldAsync();
        other.Publish(Message("t", "second"));

        var unsubscribing = harness.ReceiveAsync(Frame("UNSUBSCRIBE", "id:s\nreceipt:u"), Token);
        harness.Sender.ReleaseHeldSend();
        await unsubscribing;
        await harness.Sender.WaitForSentAsync(2, Token);

        Assert.HasCount(2, harness.Sender.Sent);
        Assert.Contains("first", harness.Sender.Sent[0]);
        Assert.AreEqual("RECEIPT\nreceipt-id:u\n\n\0", harness.Sender.Sent[1]);
    }

    [TestMethod]
    public async Task AFailedSend_EndsTheSessionsDeliveryWithoutAnException()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        await harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/t"), Token);
        harness.Sender.FailSendsWith = new IOException("The connection was lost");

        harness.Bus.Connect(null).Publish(Message("t", "x"));

        await ((StompSession)harness.Session).Pump.WaitAsync(Token);
        Assert.IsEmpty(harness.Sender.Sent);
    }

    [TestMethod]
    public async Task Subscribe_WhoseReceiptCannotBeSent_ThrowsToTheExchange_AndLeavesTheDeliveryFree()
    {
        using var harness = new StompSessionHarness();
        await harness.ConnectAsync(Token);
        harness.Sender.FailSendsWith = new IOException("The connection was lost");

        await Assert.ThrowsExactlyAsync<IOException>(() => harness.ReceiveAsync(Frame("SUBSCRIBE", "id:s\ndestination:/topic/t\nreceipt:r"), Token));
        harness.Bus.Connect(null).Publish(Message("t", "x"));

        await ((StompSession)harness.Session).Pump.WaitAsync(Token);
    }

    [TestMethod]
    public async Task Connected_OffersTheConfiguredHeartBeat_AndSendsALineEndEveryNegotiatedInterval()
    {
        using var harness = new StompSessionHarness(heartBeatMilliseconds: 1000);

        await harness.ReceiveAsync(Frame("CONNECT", "accept-version:1.2\nheart-beat:0,500"), Token);
        harness.Clock.Advance(TimeSpan.FromMilliseconds(999));
        var early = harness.Sender.Sent.Count;
        harness.Clock.Advance(TimeSpan.FromMilliseconds(1));
        harness.Clock.Advance(TimeSpan.FromMilliseconds(1000));

        Assert.AreEqual(1, early);
        Assert.Contains("heart-beat:1000,1000\n", harness.Sender.Sent[0]);
        CollectionAssert.AreEqual(new[] { "\n", "\n" }, harness.Sender.Sent.Skip(1).ToArray());
        Assert.HasCount(1, harness.SubprotocolEvents.Where(published => published.Phase == WebSocketSubprotocolPhase.SentMessage));
    }

    [TestMethod]
    public async Task ASilentClient_IsAnsweredErrorAndClosed_OnceTwiceTheIntervalPasses_ButEachMessageStartsTheWaitAgain()
    {
        using var harness = new StompSessionHarness(heartBeatMilliseconds: 1000);
        await harness.ReceiveAsync(Frame("CONNECT", "accept-version:1.2\nheart-beat:500,0"), Token);
        harness.Sender.ForgetSent();

        harness.Clock.Advance(TimeSpan.FromMilliseconds(1999));
        await harness.ReceiveAsync("\n", Token);
        harness.Clock.Advance(TimeSpan.FromMilliseconds(1999));
        var alive = harness.Sender.Sent.Count;
        harness.Clock.Advance(TimeSpan.FromMilliseconds(1));
        await harness.Sender.WaitForSentAsync(1, Token);

        Assert.AreEqual(0, alive);
        Assert.StartsWith("ERROR\nmessage:Heart-beat timeout\n", harness.Sender.Sent.Single());
        Assert.AreEqual(((ushort)1002, "Heart-beat timeout"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task WithNoHeartBeatAgreed_NoTimerRuns()
    {
        using var offering = new StompSessionHarness(heartBeatMilliseconds: 1000);
        using var declining = new StompSessionHarness();

        await offering.ReceiveAsync(Frame("CONNECT", "accept-version:1.2"), Token);
        await declining.ReceiveAsync(Frame("CONNECT", "accept-version:1.2\nheart-beat:100,100"), Token);

        Assert.AreEqual(0, offering.Clock.ActiveTimerCount);
        Assert.AreEqual(0, declining.Clock.ActiveTimerCount);
    }

    [TestMethod]
    public async Task ASendThatFailsOnAHeartBeat_IsIgnored_AndDisposeEndsTheTimers()
    {
        var harness = new StompSessionHarness(heartBeatMilliseconds: 1000);
        await harness.ReceiveAsync(Frame("CONNECT", "accept-version:1.2\nheart-beat:1000,1000"), Token);
        harness.Sender.FailSendsWith = new IOException("The connection was lost");

        harness.Clock.Advance(TimeSpan.FromMilliseconds(1000));
        var running = harness.Clock.ActiveTimerCount;
        harness.Dispose();

        Assert.AreEqual(2, running);
        Assert.AreEqual(0, harness.Clock.ActiveTimerCount);
    }

    [TestMethod]
    public async Task AConnectAfterTheSessionEnded_StartsNoTimer()
    {
        var harness = new StompSessionHarness(heartBeatMilliseconds: 1000);
        harness.Dispose();

        await harness.ReceiveAsync(Frame("CONNECT", "accept-version:1.2\nheart-beat:1000,1000"), Token);

        Assert.AreEqual(0, harness.Clock.ActiveTimerCount);
    }

    [TestMethod]
    public void RedactMessage_HidesAPasscode()
    {
        using var harness = new StompSessionHarness();

        Assert.AreEqual("CONNECT\npasscode:****\n\n\0", harness.Session.RedactMessage("CONNECT\npasscode:pw\n\n\0"));
    }
}
