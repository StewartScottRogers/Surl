using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

[TestClass]
public sealed class StompSubprotocolTests
{
    [TestMethod]
    public void Name_IsV12Stomp()
    {
        var subprotocol = new StompSubprotocol(new MessageBusStore(TimeProvider.System), new CountingIdentifierRandom(0));

        Assert.AreEqual("v12.stomp", subprotocol.Name);
    }

    [TestMethod]
    public void New_BadArgument_Throws()
    {
        var bus = new MessageBusStore(TimeProvider.System);

        Assert.ThrowsExactly<ArgumentNullException>(() => new StompSubprotocol(null!, new CountingIdentifierRandom(0)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new StompSubprotocol(bus, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StompSubprotocol(bus, new CountingIdentifierRandom(0), -1));
    }

    [TestMethod]
    public void StartSession_NullContext_Throws()
    {
        var subprotocol = new StompSubprotocol(new MessageBusStore(TimeProvider.System), new CountingIdentifierRandom(0));

        Assert.ThrowsExactly<ArgumentNullException>(() => subprotocol.StartSession(null!));
    }

    [TestMethod]
    public void StartSession_GivesEachConnectionItsOwnSession()
    {
        var subprotocol = new StompSubprotocol(new MessageBusStore(TimeProvider.System), new CountingIdentifierRandom(0));
        var context = new WebSocketSubprotocolContext(TimeProvider.System, new RecordingExchangeLog(), new RecordingSurlEventPublisher(), 1, "ws://127.0.0.1:80/", "ws", null, new RecordingSender());

        using var first = subprotocol.StartSession(context);
        using var second = subprotocol.StartSession(context);

        Assert.AreNotSame(first, second);
    }
}
