using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Wamp;

[TestClass]
public sealed class WampSubprotocolTests
{
    [TestMethod]
    public void Name_IsWamp2Json()
    {
        var subprotocol = new WampSubprotocol(new MessageBusStore(TimeProvider.System), new CountingIdentifierRandom(0));

        Assert.AreEqual("wamp.2.json", subprotocol.Name);
    }

    [TestMethod]
    public void New_NullArgument_Throws()
    {
        var bus = new MessageBusStore(TimeProvider.System);

        Assert.ThrowsExactly<ArgumentNullException>(() => new WampSubprotocol(null!, new CountingIdentifierRandom(0)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WampSubprotocol(bus, null!));
    }

    [TestMethod]
    public void StartSession_NullContext_Throws()
    {
        var subprotocol = new WampSubprotocol(new MessageBusStore(TimeProvider.System), new CountingIdentifierRandom(0));

        Assert.ThrowsExactly<ArgumentNullException>(() => subprotocol.StartSession(null!));
    }

    [TestMethod]
    public void StartSession_GivesEachConnectionItsOwnSession()
    {
        var subprotocol = new WampSubprotocol(new MessageBusStore(TimeProvider.System), new CountingIdentifierRandom(0));
        var context = new WebSocketSubprotocolContext(TimeProvider.System, new RecordingExchangeLog(), new RecordingSurlEventPublisher(), 1, "ws://127.0.0.1:80/", "ws", null, new RecordingSender());

        using var first = subprotocol.StartSession(context);
        using var second = subprotocol.StartSession(context);

        Assert.AreNotSame(first, second);
    }

    [TestMethod]
    [DataRow(MessageBusOutcome.AccessDenied, "wamp.error.not_authorized")]
    [DataRow(MessageBusOutcome.InvalidTopic, "wamp.error.invalid_uri")]
    [DataRow(MessageBusOutcome.MessageTooLarge, "wamp.error.payload_size_exceeded")]
    [DataRow(MessageBusOutcome.StoreFull, "wamp.error.authorization_failed")]
    [DataRow(MessageBusOutcome.TooManySubscriptions, "wamp.error.authorization_failed")]
    public void ReasonFor_ABusRefusal_IsTheUriTheBasicProfileNames(MessageBusOutcome outcome, string expected)
    {
        Assert.AreEqual(expected, WampUris.ReasonFor(outcome));
    }

    [TestMethod]
    [DataRow("com.myapp.mytopic1", true)]
    [DataRow("a", true)]
    [DataRow("Com.My_App.Topic-1", true)]
    [DataRow("", false)]
    [DataRow(".a", false)]
    [DataRow("a.", false)]
    [DataRow("a..b", false)]
    [DataRow("a#b", false)]
    [DataRow("a b", false)]
    [DataRow("a\tb", false)]
    public void IsLooseUri_FollowsTheRelaxedRule(string uri, bool expected)
    {
        Assert.AreEqual(expected, WampUris.IsLooseUri(uri));
    }

    [TestMethod]
    [DataRow("""[5,"signature",{}]""", """[5,"****",{}]""")]
    [DataRow("""[5,"signature"]""", """[5,"****"]""")]
    [DataRow("""[5]""", """[5]""")]
    [DataRow("""[1,"realm",{}]""", """[1,"realm",{}]""")]
    [DataRow("""["5","signature"]""", """["5","signature"]""")]
    [DataRow("""[5.5,"signature"]""", """[5.5,"signature"]""")]
    [DataRow("""{"a":5}""", """{"a":5}""")]
    [DataRow("not json", "not json")]
    public void Redact_HidesOnlyAnAuthenticatesSignature(string text, string expected)
    {
        Assert.AreEqual(expected, WampRedactor.Redact(text));
    }
}
