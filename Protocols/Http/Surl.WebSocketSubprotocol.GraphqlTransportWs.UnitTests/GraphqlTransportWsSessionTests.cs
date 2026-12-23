using System.Text;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

// The messages are written from graphql-ws's PROTOCOL.md (github.com/enisdenjo/graphql-ws), never from a client's output.
[TestClass]
public sealed class GraphqlTransportWsSessionTests
{
    private const string Init = """{"type":"connection_init"}""";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ConnectionInit_IsAnsweredConnectionAck_AndPublishedBothWays()
    {
        using var harness = new GraphqlSessionHarness();

        await harness.ReceiveAsync("""{"type":"connection_init","payload":{"token":"secret"}}""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """{"type":"connection_ack"}""" }, harness.Sender.Sent.ToArray());
        Assert.IsNull(harness.Sender.ClosedWith);
        Assert.AreEqual(0, harness.Clock.ActiveTimerCount);
        var events = harness.SubprotocolEvents;
        Assert.HasCount(2, events);
        Assert.AreEqual(WebSocketSubprotocolPhase.ReceivedMessage, events[0].Phase);
        Assert.AreEqual("connection_init", events[0].MessageType);
        Assert.AreEqual("""{"type":"connection_init","payload":"****"}""", events[0].Text);
        Assert.AreEqual(WebSocketSubprotocolPhase.SentMessage, events[1].Phase);
        Assert.AreEqual("connection_ack", events[1].MessageType);
        Assert.AreEqual("""{"type":"connection_ack"}""", events[1].Text);
        Assert.AreEqual("graphql-transport-ws", events[1].Subprotocol);
        Assert.AreEqual(7, events[1].ExchangeId);
        Assert.AreEqual("ws", events[1].Scheme);
    }

    [TestMethod]
    public async Task Ping_BeforeAnyInit_IsAnsweredPong_AndPongIsIgnored()
    {
        using var harness = new GraphqlSessionHarness();

        await harness.ReceiveAsync("""{"type":"ping"}""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"type":"pong"}""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """{"type":"pong"}""" }, harness.Sender.Sent.ToArray());
        Assert.IsNull(harness.Sender.ClosedWith);
    }

    [TestMethod]
    public async Task Send_DroppedBecauseACloseWasDecided_IsNotPublishedAsSent()
    {
        using var harness = new GraphqlSessionHarness();
        harness.Sender.Close(1000, "the exchange decided it");

        await harness.ReceiveAsync("""{"type":"ping"}""", TestContext.CancellationToken);

        Assert.AreEqual(WebSocketSubprotocolPhase.ReceivedMessage, harness.SubprotocolEvents.Single().Phase);
    }

    [TestMethod]
    public async Task SecondConnectionInit_ClosesWith4429()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync(Init, TestContext.CancellationToken);

        Assert.AreEqual((ushort)4429, harness.Sender.ClosedWith!.Value.Code);
        Assert.AreEqual("Too many initialisation requests", harness.Sender.ClosedWith.Value.Reason);
        Assert.IsEmpty(harness.Sender.Sent);
    }

    [TestMethod]
    public async Task Subscribe_BeforeConnectionAck_ClosesWith4401()
    {
        using var harness = new GraphqlSessionHarness();

        await harness.ReceiveAsync("""{"id":"1","type":"subscribe","payload":{"query":"subscription { a }"}}""", TestContext.CancellationToken);

        Assert.AreEqual(((ushort)4401, "Unauthorized"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task Subscribe_ReusingALiveId_ClosesWith4409NamingIt()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        const string Subscription = """{"id":"abc","type":"subscribe","payload":{"query":"subscription { a }"}}""";
        await harness.ReceiveAsync(Subscription, TestContext.CancellationToken);

        await harness.ReceiveAsync(Subscription, TestContext.CancellationToken);

        Assert.AreEqual(((ushort)4409, "Subscriber for abc already exists"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task Subscribe_ReusingALiveIdOfAnyLength_ClosesWithAReasonThatFitsTheWire()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        var id = new string('€', 200);
        var subscription = $$$"""{"id":"{{{id}}}","type":"subscribe","payload":{"query":"subscription { a }"}}""";
        await harness.ReceiveAsync(subscription, TestContext.CancellationToken);

        await harness.ReceiveAsync(subscription, TestContext.CancellationToken);

        Assert.AreEqual((ushort)4409, harness.Sender.ClosedWith!.Value.Code);
        Assert.StartsWith("Subscriber for " + new string('€', 29) + "… already", harness.Sender.ClosedWith.Value.Reason);
    }

    [TestMethod]
    public async Task NoConnectionInit_AfterTheWait_ClosesWith4408OnTheInjectedClock()
    {
        using var harness = new GraphqlSessionHarness();

        harness.Clock.Advance(TimeSpan.FromSeconds(4.9));
        Assert.IsNull(harness.Sender.ClosedWith);
        harness.Clock.Advance(TimeSpan.FromSeconds(0.1));

        Assert.AreEqual(((ushort)4408, "Connection initialisation timeout"), harness.Sender.ClosedWith!.Value);
        await Task.CompletedTask;
    }

    [TestMethod]
    public async Task ConnectionInit_WithinTheWait_StopsTheTimeout()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);

        harness.Clock.Advance(TimeSpan.FromMinutes(5));

        Assert.IsNull(harness.Sender.ClosedWith);
    }

    [TestMethod]
    public async Task Subscription_SendsEachPublishedObjectAsNext_WithItsId()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"a","type":"subscribe","payload":{"operationName":"orders","query":"subscription orders { x }"}}""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"b","type":"subscribe","payload":{"query":"# live\n, subscription { y }"}}""", TestContext.CancellationToken);

        harness.Bus.Publish(GraphqlSessionHarness.Message("orders", """{"data":{"x":1}}"""));
        harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", """{"data":{"y":2}}"""));
        await harness.Sender.WaitForSentAsync(2, TestContext.CancellationToken);

        CollectionAssert.AreEquivalent(
            new[] { """{"id":"a","type":"next","payload":{"data":{"x":1}}}""", """{"id":"b","type":"next","payload":{"data":{"y":2}}}""" },
            harness.Sender.Sent.ToArray());
        var sentEvents = harness.SubprotocolEvents.Where(e => e.Phase == WebSocketSubprotocolPhase.SentMessage).ToArray();
        Assert.HasCount(2, sentEvents);
        Assert.IsTrue(sentEvents.All(e => e.MessageType == "next"));
        CollectionAssert.AreEquivalent(new[] { "a", "b" }, sentEvents.Select(e => e.MessageId).ToArray());
    }

    [TestMethod]
    public async Task Subscription_PublishedNonObject_IsAnsweredErrorAndEndsTheOperation()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"1","type":"subscribe","payload":{"query":"subscription { a }"}}""", TestContext.CancellationToken);

        harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", "[1]"));
        await harness.Sender.WaitForSentAsync(1, TestContext.CancellationToken);
        var ended = harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", """{"data":1}"""));

        CollectionAssert.AreEqual(
            new[] { """{"id":"1","type":"error","payload":[{"message":"The message on topic graphql is not a JSON object"}]}""" },
            harness.Sender.Sent.ToArray());
        Assert.AreEqual(0, ended.DeliveredSubscriptionCount);
    }

    [TestMethod]
    public async Task Subscription_PublishedInvalidJson_IsAnsweredError()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"1","type":"subscribe","payload":{"query":"subscription { a }"}}""", TestContext.CancellationToken);

        harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", "{not json"));
        await harness.Sender.WaitForSentAsync(1, TestContext.CancellationToken);

        Assert.Contains("\"type\":\"error\"", harness.Sender.Sent[0]);
    }

    [TestMethod]
    public async Task ClientComplete_EndsTheSubscription_AndAnUnknownIdIsIgnored()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"1","type":"subscribe","payload":{"query":"subscription { a }"}}""", TestContext.CancellationToken);

        await harness.ReceiveAsync("""{"id":"1","type":"complete"}""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"never","type":"complete"}""", TestContext.CancellationToken);
        var published = harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", """{"data":1}"""));

        Assert.AreEqual(0, published.DeliveredSubscriptionCount);
        Assert.IsNull(harness.Sender.ClosedWith);
        Assert.IsEmpty(harness.Sender.Sent);
    }

    [TestMethod]
    public async Task Complete_ThenSubscribeWithTheSameId_IsAllowed()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        const string Subscription = """{"id":"1","type":"subscribe","payload":{"query":"subscription { a }"}}""";
        await harness.ReceiveAsync(Subscription, TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"1","type":"complete"}""", TestContext.CancellationToken);

        await harness.ReceiveAsync(Subscription, TestContext.CancellationToken);

        Assert.IsNull(harness.Sender.ClosedWith);
    }

    [TestMethod]
    public async Task MessageForAnOperationCompletedWhileItWasQueued_IsDropped()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"1","type":"subscribe","payload":{"query":"subscription { a }"}}""", TestContext.CancellationToken);
        harness.Sender.HoldNextSend();
        harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", """{"n":1}"""));
        harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", """{"n":2}"""));
        await harness.Sender.SendHeldAsync();
        await harness.ReceiveAsync("""{"id":"1","type":"complete"}""", TestContext.CancellationToken);

        harness.Sender.ReleaseHeldSend();
        await harness.Sender.WaitForSentAsync(1, TestContext.CancellationToken);
        harness.Session.Dispose();

        CollectionAssert.AreEqual(new[] { """{"id":"1","type":"next","payload":{"n":1}}""" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    [DataRow("query { a }")]
    [DataRow("mutation { a }")]
    [DataRow("{ a }")]
    public async Task SingleResultOperation_SendsTheRetainedMessageThenComplete(string query)
    {
        using var harness = new GraphqlSessionHarness();
        harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", """{"data":{"a":1}}""", retain: true));
        await harness.AcknowledgeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync($$$"""{"id":"q","type":"subscribe","payload":{"query":"{{{query}}}"}}""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { """{"id":"q","type":"next","payload":{"data":{"a":1}}}""", """{"id":"q","type":"complete"}""" },
            harness.Sender.Sent.ToArray());
        Assert.AreEqual(0, harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", """{"data":2}""")).DeliveredSubscriptionCount);
        var events = harness.SubprotocolEvents.Where(e => e.Phase == WebSocketSubprotocolPhase.SentMessage).ToArray();
        CollectionAssert.AreEqual(new[] { "next", "complete" }, events.Select(e => e.MessageType).ToArray());
    }

    [TestMethod]
    public async Task SingleResultOperation_WithNothingRetained_IsOnlyComplete()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync("""{"id":"q","type":"subscribe","payload":{"query":"query { a }"}}""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """{"id":"q","type":"complete"}""" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task SingleResultOperation_WithARetainedNonObject_IsErrorAndNoComplete()
    {
        using var harness = new GraphqlSessionHarness();
        harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", "42", retain: true));
        await harness.AcknowledgeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync("""{"id":"q","type":"subscribe","payload":{"query":"query { a }"}}""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { """{"id":"q","type":"error","payload":[{"message":"The message on topic graphql is not a JSON object"}]}""" },
            harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task Subscribe_WithAnOperationNameThatIsNotAGraphqlName_IsAnsweredError()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);

        foreach (var name in new[] { "a-b", "", "1a", "a#" })
        {
            await harness.ReceiveAsync($$$"""{"id":"x","type":"subscribe","payload":{"operationName":"{{{name}}}","query":"subscription { a }"}}""", TestContext.CancellationToken);
        }

        Assert.HasCount(4, harness.Sender.Sent);
        Assert.IsTrue(harness.Sender.Sent.All(sent => sent.Contains("is not a GraphQL name", StringComparison.Ordinal)));
        Assert.IsNull(harness.Sender.ClosedWith);
    }

    [TestMethod]
    public async Task Subscribe_RefusedByTheBusAccessGrants_IsAnsweredErrorForThatAccount()
    {
        var grants = new MessageBusConfiguration { AccessGrants = [new TopicAccessGrant("orders", "alice", TopicAccessRights.Subscribe)] };
        using var bob = new GraphqlSessionHarness("bob", grants);
        using var alice = new GraphqlSessionHarness("alice", grants);
        await bob.AcknowledgeAsync(TestContext.CancellationToken);
        await alice.AcknowledgeAsync(TestContext.CancellationToken);
        const string Stream = """{"id":"1","type":"subscribe","payload":{"operationName":"orders","query":"subscription { a }"}}""";
        const string Single = """{"id":"2","type":"subscribe","payload":{"operationName":"orders","query":"query { a }"}}""";

        await bob.ReceiveAsync(Stream, TestContext.CancellationToken);
        await bob.ReceiveAsync(Single, TestContext.CancellationToken);
        await alice.ReceiveAsync(Stream, TestContext.CancellationToken);

        Assert.AreEqual("""{"id":"1","type":"error","payload":[{"message":"This account may not subscribe to orders"}]}""", bob.Sender.Sent[0]);
        Assert.AreEqual("""{"id":"2","type":"error","payload":[{"message":"This account may not subscribe to orders"}]}""", bob.Sender.Sent[1]);
        Assert.IsEmpty(alice.Sender.Sent);
    }

    [TestMethod]
    public async Task Subscribe_PastTheBusLimit_IsAnsweredErrorNamingTheOutcome()
    {
        using var harness = new GraphqlSessionHarness(maxSubscriptions: 1);
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"1","type":"subscribe","payload":{"query":"subscription { a }"}}""", TestContext.CancellationToken);

        await harness.ReceiveAsync("""{"id":"2","type":"subscribe","payload":{"query":"subscription { a }"}}""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"3","type":"subscribe","payload":{"query":"query { a }"}}""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[]
            {
                """{"id":"2","type":"error","payload":[{"message":"The message bus refused the subscription to graphql: TooManySubscriptions"}]}""",
                """{"id":"3","type":"error","payload":[{"message":"The message bus refused the subscription to graphql: TooManySubscriptions"}]}""",
            },
            harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    [DataRow("not json")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("""{"type":7}""")]
    [DataRow("""{"type":"subscribe","payload":{"query":"q"}}""")]
    [DataRow("""{"id":"1","type":"subscribe"}""")]
    [DataRow("""{"id":"1","type":"subscribe","payload":[]}""")]
    [DataRow("""{"id":"1","type":"subscribe","payload":{}}""")]
    [DataRow("""{"id":"1","type":"subscribe","payload":{"query":"q","operationName":5}}""")]
    [DataRow("""{"type":"complete"}""")]
    [DataRow("""{"type":"next","id":"1","payload":{}}""")]
    [DataRow("""{"type":"connection_ack"}""")]
    [DataRow("""{"type":"nonsense"}""")]
    public async Task InvalidMessage_ClosesWith4400(string text)
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync(text, TestContext.CancellationToken);

        Assert.AreEqual((ushort)4400, harness.Sender.ClosedWith!.Value.Code);
        Assert.StartsWith("Invalid message: ", harness.Sender.ClosedWith.Value.Reason);
        Assert.IsEmpty(harness.Sender.Sent);
        Assert.AreEqual(text, harness.SubprotocolEvents.Single().Text);
    }

    [TestMethod]
    public async Task BinaryMessage_ClosesWith4400()
    {
        using var harness = new GraphqlSessionHarness();

        await harness.Session.ReceiveMessageAsync(new WebSocketMessage(WebSocketOpcode.Binary, [1, 2]), TestContext.CancellationToken);

        Assert.AreEqual(((ushort)4400, "Invalid message: it is not text"), harness.Sender.ClosedWith!.Value);
        Assert.IsEmpty(harness.SubprotocolEvents);
    }

    [TestMethod]
    public async Task ReceiveMessage_Null_Throws()
    {
        using var harness = new GraphqlSessionHarness();

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => harness.Session.ReceiveMessageAsync(null!, TestContext.CancellationToken));
    }

    [TestMethod]
    [DataRow("""{"type":"connection_init","payload":{"token":"t"},"extra":1}""", """{"type":"connection_init","payload":"****","extra":1}""")]
    [DataRow("""{"type":"connection_init","payload":null}""", """{"type":"connection_init","payload":null}""")]
    [DataRow("""{"type":"connection_init"}""", """{"type":"connection_init"}""")]
    [DataRow("""{"type":"ping","payload":{"a":1}}""", """{"type":"ping","payload":{"a":1}}""")]
    [DataRow("""{"type":5,"payload":1}""", """{"type":5,"payload":1}""")]
    [DataRow("""{"payload":1}""", """{"payload":1}""")]
    [DataRow("[1]", "[1]")]
    [DataRow("{broken", "{broken")]
    public void RedactMessage_HidesOnlyAConnectionInitPayload(string text, string expected)
    {
        using var harness = new GraphqlSessionHarness();

        Assert.AreEqual(expected, harness.Session.RedactMessage(text));
    }

    [TestMethod]
    public async Task Dispose_EndsTheSubscriptions_AndIsHarmlessTwice()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""{"id":"1","type":"subscribe","payload":{"query":"subscription { a }"}}""", TestContext.CancellationToken);

        harness.Session.Dispose();
        harness.Session.Dispose();
        var published = harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", """{"data":1}"""));

        Assert.AreEqual(0, published.DeliveredSubscriptionCount);
        await ((GraphqlTransportWsSession)harness.Session).Pump;
        Assert.IsEmpty(harness.Sender.Sent);
    }

    [TestMethod]
    public async Task Pump_WhenTheConnectionFailsOrIsGone_EndsQuietly()
    {
        foreach (Exception failure in new Exception[] { new IOException("gone"), new ObjectDisposedException("exchange"), new OperationCanceledException() })
        {
            using var harness = new GraphqlSessionHarness();
            await harness.AcknowledgeAsync(TestContext.CancellationToken);
            await harness.ReceiveAsync("""{"id":"1","type":"subscribe","payload":{"query":"subscription { a }"}}""", TestContext.CancellationToken);
            harness.Sender.FailSendsWith = failure;

            harness.Bus.Publish(GraphqlSessionHarness.Message("graphql", """{"data":1}"""));
            await ((GraphqlTransportWsSession)harness.Session).Pump;

            Assert.IsEmpty(harness.Sender.Sent);
        }
    }

    [TestMethod]
    public async Task Pump_StopsWhenTheSessionIsDisposedWhileWaiting()
    {
        using var harness = new GraphqlSessionHarness();
        await harness.AcknowledgeAsync(TestContext.CancellationToken);

        harness.Session.Dispose();

        await ((GraphqlTransportWsSession)harness.Session).Pump;
    }
}
