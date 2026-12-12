using System.Reflection;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class WebSocketSubprotocolEventTests
{
    [TestMethod]
    public void WriteMembers_ANegotiation_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();
        var negotiated = new WebSocketSubprotocolEvent(
            3, "ws", "alice", WebSocketSubprotocolPhase.Negotiated, "v12.stomp", ["v11.stomp", "v12.stomp"], string.Empty, string.Empty, string.Empty);

        negotiated.WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ExchangeId", "3"), ("Scheme", "ws"), ("Account", "alice"), ("Phase", "Negotiated"), ("Subprotocol", "v12.stomp"),
                ("Offered", "v11.stomp|v12.stomp"), ("MessageType", string.Empty), ("MessageId", string.Empty), ("Text", string.Empty),
            },
            writer.Members);
    }

    [TestMethod]
    public void WriteMembers_AMessage_WritesNoOfferedList()
    {
        var writer = new RecordingSurlEventMemberWriter();

        new WebSocketSubprotocolEvent(3, "wss", null, WebSocketSubprotocolPhase.SentMessage, "wamp.2.json", null, "SUBSCRIBED", "7", "[33,7,1]").WriteMembers(writer);

        Assert.IsNull(writer.ValueOf("Offered"));
        Assert.IsNull(writer.ValueOf("Account"));
        Assert.AreEqual("SentMessage", writer.ValueOf("Phase"));
        Assert.AreEqual("SUBSCRIBED", writer.ValueOf("MessageType"));
    }

    [TestMethod]
    public void Facts_AnEvent_SaysItsExchangeSchemeAndAccount()
    {
        SurlEvent received = new WebSocketSubprotocolEvent(4, "ws", "bob", WebSocketSubprotocolPhase.ReceivedMessage, "graphql-transport-ws", null, "subscribe", "1", "{}");

        Assert.AreEqual(4L, received.ExchangeId);
        Assert.AreEqual("ws", received.Scheme);
        Assert.AreEqual("bob", received.Account);
        Assert.AreEqual("web_socket_subprotocol", received.KindName);
    }

    [TestMethod]
    public void Members_HoldNoFrameBytes()
    {
        var properties = typeof(WebSocketSubprotocolEvent)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.Name != "EqualityContract");

        Assert.IsEmpty(properties.Where(property => property.PropertyType == typeof(byte[]) || property.PropertyType == typeof(ReadOnlyMemory<byte>)));
    }

    [TestMethod]
    public void Phases_AreNegotiatedReceivedAndSent() =>
        CollectionAssert.AreEqual(
            new[] { WebSocketSubprotocolPhase.Negotiated, WebSocketSubprotocolPhase.ReceivedMessage, WebSocketSubprotocolPhase.SentMessage },
            Enum.GetValues<WebSocketSubprotocolPhase>());
}
