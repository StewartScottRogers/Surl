using System.Text;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.WebSocketSubprotocol.Wamp;

// The messages and their numbers are written from the WAMP Basic Profile (wamp-proto.org: Messages, Sessions, Publish and
// Subscribe, Building Blocks, Basic Profile URIs), never from a client's output. Ids are drawn from a counting source: the session
// is 1, and the next id each session draws is 2, then 3.
[TestClass]
public sealed class WampSessionTests
{
    private const string ProtocolViolationClose = "wamp.error.protocol_violation";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Hello_IsAnsweredWelcomeWithTheBrokerRole_AndPublishedBothWays()
    {
        using var harness = new WampSessionHarness();
        const string Hello = """[1,"somerealm",{"agent":"AutobahnJS-0.9.14","roles":{"subscriber":{},"publisher":{}}}]""";

        await harness.ReceiveAsync(Hello, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """[2,1,{"roles":{"broker":{}}}]""" }, harness.Sender.Sent.ToArray());
        Assert.IsNull(harness.Sender.ClosedWith);
        var events = harness.SubprotocolEvents;
        Assert.HasCount(2, events);
        Assert.AreEqual(WebSocketSubprotocolPhase.ReceivedMessage, events[0].Phase);
        Assert.AreEqual("HELLO", events[0].MessageType);
        Assert.AreEqual(Hello, events[0].Text);
        Assert.AreEqual(WebSocketSubprotocolPhase.SentMessage, events[1].Phase);
        Assert.AreEqual("WELCOME", events[1].MessageType);
        Assert.AreEqual("1", events[1].MessageId);
        Assert.AreEqual("wamp.2.json", events[1].Subprotocol);
        Assert.AreEqual(7, events[1].ExchangeId);
        Assert.AreEqual("ws", events[1].Scheme);
    }

    [TestMethod]
    public async Task Hello_WithARealmThatIsNotAUri_IsAbortedWithInvalidUri()
    {
        using var harness = new WampSessionHarness();

        await harness.ReceiveAsync("""[1,"a..b",{}]""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """[3,{"message":"The realm is not a URI"},"wamp.error.invalid_uri"]""" }, harness.Sender.Sent.ToArray());
        Assert.AreEqual(((ushort)1002, "wamp.error.invalid_uri"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task SecondHello_IsAbortedWithProtocolViolation()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync("""[1,"somerealm",{}]""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { """[3,{"message":"Received HELLO message after session was established."},"wamp.error.protocol_violation"]""" },
            harness.Sender.Sent.ToArray());
        Assert.AreEqual(((ushort)1002, ProtocolViolationClose), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    [DataRow("""[32,1,{},"a.b"]""")]
    [DataRow("""[6,{},"wamp.close.close_realm"]""")]
    [DataRow("""[16,1,{},"a.b"]""")]
    public async Task AMessageBeforeHello_IsAbortedWithProtocolViolation_AndTheConnectionCloses(string message)
    {
        using var harness = new WampSessionHarness();

        await harness.ReceiveAsync(message, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """[3,{"message":"The first message must be HELLO"},"wamp.error.protocol_violation"]""" }, harness.Sender.Sent.ToArray());
        Assert.AreEqual(((ushort)1002, ProtocolViolationClose), harness.Sender.ClosedWith!.Value);
        var events = harness.SubprotocolEvents;
        Assert.AreEqual(WebSocketSubprotocolPhase.ReceivedMessage, events[0].Phase);
        Assert.AreEqual("ABORT", events[1].MessageType);
    }

    [TestMethod]
    [DataRow("this is not json", "The message is not JSON")]
    [DataRow("", "The message is not JSON")]
    [DataRow("{}", "The message is not a non-empty JSON array")]
    [DataRow("[]", "The message is not a non-empty JSON array")]
    [DataRow("[\"HELLO\"]", "The message type is not an integer")]
    [DataRow("[1.5]", "The message type is not an integer")]
    [DataRow("[1,\"somerealm\"]", "A HELLO message does not have the elements WAMP gives it")]
    [DataRow("[1,5,{}]", "A HELLO message does not have the elements WAMP gives it")]
    [DataRow("[1,\"somerealm\",[]]", "A HELLO message does not have the elements WAMP gives it")]
    public async Task AMalformedMessage_IsAbortedWithProtocolViolation_AndTheConnectionCloses(string message, string problem)
    {
        using var harness = new WampSessionHarness();

        await harness.ReceiveAsync(message, TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { $$"""[3,{"message":"{{problem}}"},"wamp.error.protocol_violation"]""" },
            harness.Sender.Sent.ToArray());
        Assert.AreEqual(((ushort)1002, ProtocolViolationClose), harness.Sender.ClosedWith!.Value);
        Assert.AreEqual(string.Empty, harness.SubprotocolEvents[0].MessageType);
    }

    [TestMethod]
    [DataRow("[3,{}]", "ABORT")]
    [DataRow("[3,{},\"wamp.close.system_shutdown\",[],{},1]", "ABORT")]
    [DataRow("[6,{}]", "GOODBYE")]
    [DataRow("[6,{},1]", "GOODBYE")]
    [DataRow("[32,0,{},\"a.b\"]", "SUBSCRIBE")]
    [DataRow("[32,9007199254740993,{},\"a.b\"]", "SUBSCRIBE")]
    [DataRow("[32,1.5,{},\"a.b\"]", "SUBSCRIBE")]
    [DataRow("[32,\"1\",{},\"a.b\"]", "SUBSCRIBE")]
    [DataRow("[32,1,{},5]", "SUBSCRIBE")]
    [DataRow("[32,1,[],\"a.b\"]", "SUBSCRIBE")]
    [DataRow("[34,1]", "UNSUBSCRIBE")]
    [DataRow("[34,1,\"x\"]", "UNSUBSCRIBE")]
    [DataRow("[16,1,{\"acknowledge\":1},\"a.b\"]", "PUBLISH")]
    [DataRow("[16,1,{},\"a.b\",{}]", "PUBLISH")]
    [DataRow("[16,1,{},\"a.b\",[],[]]", "PUBLISH")]
    [DataRow("[16,1,{},\"a.b\",[],{},5]", "PUBLISH")]
    [DataRow("[48,1,{}]", "CALL")]
    [DataRow("[48,1,{},\"a.b\",[],{},5]", "CALL")]
    [DataRow("[64,1,{},\"a.b\",[]]", "REGISTER")]
    [DataRow("[66,1]", "UNREGISTER")]
    public async Task AnEstablishedSession_AMessageNotInTheFormatWampGivesIt_IsAbortedWithProtocolViolation(string message, string name)
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync(message, TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { $$"""[3,{"message":"A {{name}} message does not have the elements WAMP gives it"},"wamp.error.protocol_violation"]""" },
            harness.Sender.Sent.ToArray());
        Assert.AreEqual(((ushort)1002, ProtocolViolationClose), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    [DataRow(2, "WELCOME")]
    [DataRow(5, "AUTHENTICATE")]
    [DataRow(8, "ERROR")]
    [DataRow(17, "PUBLISHED")]
    [DataRow(33, "SUBSCRIBED")]
    [DataRow(35, "UNSUBSCRIBED")]
    [DataRow(36, "EVENT")]
    [DataRow(99, "99")]
    public async Task AMessageAClientDoesNotSendABroker_IsAbortedWithProtocolViolation(int typeCode, string name)
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync($"[{typeCode},1,{{}}]", TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { $$"""[3,{"message":"A client does not send a {{name}} message to a broker"},"wamp.error.protocol_violation"]""" },
            harness.Sender.Sent.ToArray());
        Assert.AreEqual(((ushort)1002, ProtocolViolationClose), harness.Sender.ClosedWith!.Value);
        Assert.AreEqual(name, harness.SubprotocolEvents[^2].MessageType);
    }

    [TestMethod]
    public async Task ABinaryMessage_IsAbortedWithProtocolViolation_AndTheConnectionClosesAsUnsupportedData()
    {
        using var harness = new WampSessionHarness();

        await harness.Session.ReceiveMessageAsync(new WebSocketMessage(WebSocketOpcode.Binary, [1, 2, 3]), TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { """[3,{"message":"A wamp.2.json message is a text message"},"wamp.error.protocol_violation"]""" },
            harness.Sender.Sent.ToArray());
        Assert.AreEqual(((ushort)1003, ProtocolViolationClose), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task ReceiveMessage_NullMessage_Throws()
    {
        using var harness = new WampSessionHarness();

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => harness.Session.ReceiveMessageAsync(null!, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Send_DroppedBecauseACloseWasDecided_IsNotPublishedAsSent()
    {
        using var harness = new WampSessionHarness();
        harness.Sender.Close(1000, "the exchange decided it");

        await harness.WelcomeAsync(TestContext.CancellationToken);

        Assert.AreEqual(WebSocketSubprotocolPhase.ReceivedMessage, harness.SubprotocolEvents.Single().Phase);
    }

    [TestMethod]
    public async Task Goodbye_IsAnsweredGoodbyeAndOut_AndTheConnectionClosesNormally()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync("""[6,{"message":"The host is shutting down now."},"wamp.close.system_shutdown"]""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """[6,{},"wamp.close.goodbye_and_out"]""" }, harness.Sender.Sent.ToArray());
        Assert.AreEqual(((ushort)1000, "wamp.close.goodbye_and_out"), harness.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task AClientAbort_IsNotAnswered_AndTheConnectionClosesNormally()
    {
        using var established = new WampSessionHarness();
        await established.WelcomeAsync(TestContext.CancellationToken);
        using var beforeHello = new WampSessionHarness();

        await established.ReceiveAsync("""[3,{"message":"bye"},"wamp.error.system_shutdown"]""", TestContext.CancellationToken);
        await beforeHello.ReceiveAsync("""[3,{},"wamp.error.no_such_realm"]""", TestContext.CancellationToken);

        Assert.IsEmpty(established.Sender.Sent);
        Assert.IsEmpty(beforeHello.Sender.Sent);
        Assert.AreEqual(((ushort)1000, "The client aborted the session"), established.Sender.ClosedWith!.Value);
        Assert.AreEqual(((ushort)1000, "The client aborted the session"), beforeHello.Sender.ClosedWith!.Value);
    }

    [TestMethod]
    public async Task Subscribe_IsAnsweredSubscribed_ThenEachMessageOnTheTopicIsAnEvent()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync("""[32,713845233,{},"com.myapp.mytopic1"]""", TestContext.CancellationToken);
        var published = harness.Bus.Connect(null).Publish(WampSessionHarness.Message("com/myapp/mytopic1", """["Hello, world!"]"""));
        await harness.Sender.WaitForSentAsync(2, TestContext.CancellationToken);

        Assert.AreEqual(1, published.DeliveredSubscriptionCount);
        CollectionAssert.AreEqual(
            new[] { "[33,713845233,2]", """[36,2,3,{},["Hello, world!"]]""" },
            harness.Sender.Sent.ToArray());
        var sent = harness.SubprotocolEvents.Where(candidate => candidate.Phase == WebSocketSubprotocolPhase.SentMessage).ToArray();
        Assert.AreEqual("SUBSCRIBED", sent[^2].MessageType);
        Assert.AreEqual("713845233", sent[^2].MessageId);
        Assert.AreEqual("EVENT", sent[^1].MessageType);
        Assert.AreEqual("2", sent[^1].MessageId);
        Assert.AreEqual("""[36,2,3,{},["Hello, world!"]]""", sent[^1].Text);
    }

    [TestMethod]
    public async Task Subscribe_ToTheSameTopicAgain_IsAnsweredWithTheExistingSubscription_AndAnotherTopicGetsAnother()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync("""[32,1,{},"a.b"]""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""[32,2,{},"a.b"]""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""[32,3,{},"a.c"]""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "[33,1,2]", "[33,2,2]", "[33,3,3]" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    [DataRow("a..b")]
    [DataRow("")]
    [DataRow("a b")]
    [DataRow("a#b")]
    [DataRow("a/b")]
    [DataRow("a+b")]
    public async Task Subscribe_ToATopicThatIsNotAUriTheBusCanName_IsAnsweredErrorInvalidUri(string topic)
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync($$"""[32,9,{},"{{topic}}"]""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """[8,32,9,{},"wamp.error.invalid_uri"]""" }, harness.Sender.Sent.ToArray());
        Assert.IsNull(harness.Sender.ClosedWith);
    }

    [TestMethod]
    public async Task Subscribe_AtTheBusLimit_IsAnsweredErrorAuthorizationFailed()
    {
        using var harness = new WampSessionHarness(maxSubscriptions: 1);
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync("""[32,1,{},"a.b"]""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""[32,2,{},"a.c"]""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "[33,1,2]", """[8,32,2,{},"wamp.error.authorization_failed"]""" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task Subscribe_AndPublish_RefusedByTheBusAccessGrants_AreAnsweredErrorNotAuthorized()
    {
        var grants = new MessageBusConfiguration { AccessGrants = [new TopicAccessGrant("orders", "alice", TopicAccessRights.Subscribe)] };
        using var bob = new WampSessionHarness("bob", configuration: grants);
        using var alice = new WampSessionHarness("alice", configuration: grants);
        await bob.WelcomeAsync(TestContext.CancellationToken);
        await alice.WelcomeAsync(TestContext.CancellationToken);

        await bob.ReceiveAsync("""[32,1,{},"orders"]""", TestContext.CancellationToken);
        await alice.ReceiveAsync("""[32,1,{},"orders"]""", TestContext.CancellationToken);
        await alice.ReceiveAsync("""[16,2,{"acknowledge":true},"orders",["x"]]""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """[8,32,1,{},"wamp.error.not_authorized"]""" }, bob.Sender.Sent.ToArray());
        CollectionAssert.AreEqual(new[] { "[33,1,2]", """[8,16,2,{},"wamp.error.not_authorized"]""" }, alice.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task Unsubscribe_EndsTheSubscription_AndAnUnknownOneIsAnsweredError()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""[32,1,{},"a.b"]""", TestContext.CancellationToken);

        await harness.ReceiveAsync("[34,85346237,2]", TestContext.CancellationToken);
        await harness.ReceiveAsync("[34,85346238,2]", TestContext.CancellationToken);
        var published = harness.Bus.Connect(null).Publish(WampSessionHarness.Message("a/b", "[1]"));
        await harness.ReceiveAsync("""[32,3,{},"a.b"]""", TestContext.CancellationToken);

        Assert.AreEqual(0, published.DeliveredSubscriptionCount);
        CollectionAssert.AreEqual(
            new[] { "[33,1,2]", "[35,85346237]", """[8,34,85346238,{},"wamp.error.no_such_subscription"]""", "[33,3,3]" },
            harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task Publish_Acknowledged_IsAnsweredPublished_AndEveryOtherSessionSubscribedGetsTheEventWithTheSameId()
    {
        using var subscriber = new WampSessionHarness();
        using var publisher = new WampSessionHarness(bus: subscriber.Bus, firstRandom: 1000);
        await subscriber.WelcomeAsync(TestContext.CancellationToken);
        await publisher.WelcomeAsync(TestContext.CancellationToken);
        await subscriber.ReceiveAsync("""[32,1,{},"com.myapp.mytopic1"]""", TestContext.CancellationToken);
        subscriber.Sender.ForgetSent();

        await publisher.ReceiveAsync("""[16,239714735,{"acknowledge":true},"com.myapp.mytopic1",["Hello"],{"color":"orange","sizes":[23,42,7]}]""", TestContext.CancellationToken);
        await subscriber.Sender.WaitForSentAsync(1, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "[17,239714735,1002]" }, publisher.Sender.Sent.ToArray());
        CollectionAssert.AreEqual(new[] { """[36,2,1002,{},["Hello"],{"color":"orange","sizes":[23,42,7]}]""" }, subscriber.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task Publish_ByASubscriber_IsNotDeliveredBackToIt()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""[32,1,{},"t.x"]""", TestContext.CancellationToken);
        harness.Sender.ForgetSent();

        await harness.ReceiveAsync("""[16,5,{"acknowledge":true},"t.x",["mine"]]""", TestContext.CancellationToken);
        harness.Bus.Connect(null).Publish(WampSessionHarness.Message("t/x", """["theirs"]"""));
        await harness.Sender.WaitForSentAsync(2, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "[17,5,3]", """[36,2,4,{},["theirs"]]""" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("{\"acknowledge\":false}")]
    public async Task Publish_NotAcknowledged_IsAnsweredWithNothing_AndPutsTheMessageOnTheBus(string options)
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);
        var received = new List<BusMessage>();
        using var bus = harness.Bus.Connect(null);
        Assert.IsNotNull(bus.Subscribe("t/x", received.Add).Subscription);

        await harness.ReceiveAsync($$"""[16,5,{{options}},"t.x",["quiet"],{"k":1}]""", TestContext.CancellationToken);
        await harness.ReceiveAsync($$"""[16,6,{{options}},"t.x"]""", TestContext.CancellationToken);

        Assert.IsEmpty(harness.Sender.Sent);
        Assert.HasCount(2, received);
        Assert.AreEqual("""["quiet"]""", Encoding.UTF8.GetString(received[0].Payload.Span));
        Assert.IsTrue(received[0].Utf8Payload);
        Assert.AreEqual("application/json", received[0].ContentType);
        CollectionAssert.AreEqual(
            new[] { new BusMessageHeader("wamp-publication", "2"), new BusMessageHeader("wamp-arguments-kw", """{"k":1}""") },
            received[0].Headers.ToArray());
        Assert.IsTrue(received[1].Payload.IsEmpty);
        Assert.IsFalse(received[1].Utf8Payload);
        Assert.IsNull(received[1].ContentType);
        CollectionAssert.AreEqual(new[] { new BusMessageHeader("wamp-publication", "3") }, received[1].Headers.ToArray());
    }

    [TestMethod]
    public async Task Publish_Refused_IsAnsweredErrorOnlyWhenAcknowledged()
    {
        using var harness = new WampSessionHarness(maxMessageBytes: 10);
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync("""[16,1,{"acknowledge":true},"a..b",["x"]]""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""[16,2,{},"a..b",["x"]]""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""[16,3,{"acknowledge":true},"a.b",["a long message"]]""", TestContext.CancellationToken);
        await harness.ReceiveAsync("""[16,4,{},"a.b",["a long message"]]""", TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { """[8,16,1,{},"wamp.error.invalid_uri"]""", """[8,16,3,{},"wamp.error.payload_size_exceeded"]""" },
            harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    [DataRow("[48,7814135,{},\"com.myapp.proc\"]", "[8,48,7814135,{},\"wamp.error.no_such_procedure\"]")]
    [DataRow("[48,2,{},\"com.myapp.proc\",[1],{\"k\":1}]", "[8,48,2,{},\"wamp.error.no_such_procedure\"]")]
    [DataRow("[48,3,{},\"a..b\"]", "[8,48,3,{},\"wamp.error.invalid_uri\"]")]
    [DataRow("[64,25349185,{},\"com.myapp.proc\"]", "[8,64,25349185,{},\"wamp.error.not_authorized\"]")]
    [DataRow("[64,4,{},\"\"]", "[8,64,4,{},\"wamp.error.invalid_uri\"]")]
    [DataRow("[66,788923562,3]", "[8,66,788923562,{},\"wamp.error.no_such_registration\"]")]
    public async Task ADealersMessage_IsAnsweredError_AsNoDealerRoleIsServed(string message, string expected)
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync(message, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { expected }, harness.Sender.Sent.ToArray());
        Assert.IsNull(harness.Sender.ClosedWith);
    }

    [TestMethod]
    public async Task AMessageAnotherProtocolPublished_ReachesASubscriberAsOneArgumentInTheWayItsPayloadIs()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""[32,1,{},"t.x"]""", TestContext.CancellationToken);
        harness.Sender.ForgetSent();
        using var other = harness.Bus.Connect(null);

        other.Publish(new BusMessage("t/x", ReadOnlyMemory<byte>.Empty));
        other.Publish(WampSessionHarness.Message("t/x", "hello"));
        other.Publish(WampSessionHarness.Message("t/x", """{"a":1}"""));
        other.Publish(new BusMessage("t/x", new byte[] { 0xFF, 0x01 }));
        other.Publish(new BusMessage("t/x", ReadOnlyMemory<byte>.Empty) { Headers = [new("wamp-arguments-kw", """{"k":1}""")] });
        other.Publish(new BusMessage("t/x", ReadOnlyMemory<byte>.Empty) { Headers = [new("wamp-arguments-kw", "[1]"), new("wamp-publication", "42")] });
        other.Publish(new BusMessage("t/x", ReadOnlyMemory<byte>.Empty) { Headers = [new("wamp-publication", "not a number")] });
        await harness.Sender.WaitForSentAsync(7, TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[]
            {
                "[36,2,3,{}]",
                """[36,2,4,{},["hello"]]""",
                "[36,2,5,{},[\"{\\u0022a\\u0022:1}\"]]",
                "[36,2,6,{},[\"\\u0000/wE=\"]]",
                """[36,2,7,{},[],{"k":1}]""",
                "[36,2,42,{}]",
                "[36,2,8,{}]",
            },
            harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task AnEvent_IsNeverSentBeforeTheSubscribedThatAnnouncesItsSubscription()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);
        harness.Sender.HoldNextSend();

        var receiving = harness.ReceiveAsync("""[32,1,{},"t.x"]""", TestContext.CancellationToken);
        await harness.Sender.SendHeldAsync();
        var published = harness.Bus.Connect(null).Publish(WampSessionHarness.Message("t/x", """["early"]"""));
        harness.Sender.ReleaseHeldSend();
        await receiving;
        await harness.Sender.WaitForSentAsync(2, TestContext.CancellationToken);

        Assert.AreEqual(1, published.DeliveredSubscriptionCount);
        CollectionAssert.AreEqual(new[] { "[33,1,2]", """[36,2,3,{},["early"]]""" }, harness.Sender.Sent.ToArray());
    }

    [TestMethod]
    public async Task AnEventQueuedForASessionThatEnded_IsNotSent()
    {
        var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""[32,1,{},"t.x"]""", TestContext.CancellationToken);
        harness.Sender.ForgetSent();
        harness.Sender.HoldNextSend();
        using var other = harness.Bus.Connect(null);
        other.Publish(WampSessionHarness.Message("t/x", """["first"]"""));
        await harness.Sender.SendHeldAsync();
        other.Publish(WampSessionHarness.Message("t/x", """["second"]"""));

        harness.Dispose();
        harness.Dispose();
        harness.Sender.ReleaseHeldSend();
        await ((WampSession)harness.Session).Pump.WaitAsync(TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { """[36,2,3,{},["first"]]""" }, harness.Sender.Sent.ToArray());
        Assert.AreEqual(0, other.Publish(WampSessionHarness.Message("t/x", "[3]")).DeliveredSubscriptionCount);
    }

    [TestMethod]
    public async Task AFailedSend_EndsTheSessionsDeliveryWithoutAnException()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);
        await harness.ReceiveAsync("""[32,1,{},"t.x"]""", TestContext.CancellationToken);
        harness.Sender.FailSendsWith = new IOException("The connection was lost");

        harness.Bus.Connect(null).Publish(WampSessionHarness.Message("t/x", "[1]"));

        await ((WampSession)harness.Session).Pump.WaitAsync(TestContext.CancellationToken);
        Assert.HasCount(1, harness.Sender.Sent);
    }

    [TestMethod]
    public async Task Subscribe_WhoseSubscribedCannotBeSent_ThrowsToTheExchange_AndLeavesTheDeliveryFree()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);
        harness.Sender.FailSendsWith = new IOException("The connection was lost");

        await Assert.ThrowsExactlyAsync<IOException>(() => harness.ReceiveAsync("""[32,1,{},"t.x"]""", TestContext.CancellationToken));
        harness.Bus.Connect(null).Publish(WampSessionHarness.Message("t/x", "[1]"));

        await ((WampSession)harness.Session).Pump.WaitAsync(TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task RedactMessage_HidesAnAuthenticateSignature_InTheLogAndTheEvents()
    {
        using var harness = new WampSessionHarness();
        await harness.WelcomeAsync(TestContext.CancellationToken);

        await harness.ReceiveAsync("""[5,"s3cret-ticket",{}]""", TestContext.CancellationToken);

        Assert.AreEqual("""[5,"****",{}]""", harness.Session.RedactMessage("""[5,"s3cret-ticket",{}]"""));
        Assert.AreEqual("""[5,"****",{}]""", harness.SubprotocolEvents.Single(candidate => candidate.MessageType == "AUTHENTICATE").Text);
        Assert.DoesNotContain("s3cret", string.Join('\n', harness.SubprotocolEvents.Select(candidate => candidate.Text)));
    }
}
