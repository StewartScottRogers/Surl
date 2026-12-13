namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class WebSocketOpenedEventTests
{
    [TestMethod]
    public void WriteMembers_AnOpen_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();

        new WebSocketOpenedEvent(3, "wss", "alice", "2", "/chat", "v12.stomp").WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ExchangeId", "3"), ("Scheme", "wss"), ("Account", "alice"), ("HttpVersion", "2"), ("Path", "/chat"), ("Subprotocol", "v12.stomp"),
            },
            writer.Members);
    }

    [TestMethod]
    public void Facts_AnEvent_SaysItsExchangeSchemeAndAccount()
    {
        SurlEvent opened = new WebSocketOpenedEvent(4, "ws", null, "1.1", "/", string.Empty);

        Assert.AreEqual(4L, opened.ExchangeId);
        Assert.AreEqual("ws", opened.Scheme);
        Assert.IsNull(opened.Account);
        Assert.AreEqual("web_socket_opened", opened.KindName);
    }
}
