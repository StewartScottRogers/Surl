using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

[TestClass]
public sealed class GraphqlTransportWsSubprotocolTests
{
    [TestMethod]
    public void Name_IsGraphqlTransportWs()
    {
        var subprotocol = new GraphqlTransportWsSubprotocol(new MessageBusStore(TimeProvider.System));

        Assert.AreEqual("graphql-transport-ws", subprotocol.Name);
    }

    [TestMethod]
    public void New_NullBus_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new GraphqlTransportWsSubprotocol(null!));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void New_NonPositiveWait_Throws(int seconds)
    {
        var bus = new MessageBusStore(TimeProvider.System);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new GraphqlTransportWsSubprotocol(bus, TimeSpan.FromSeconds(seconds)));
    }

    [TestMethod]
    public void StartSession_NullContext_Throws()
    {
        var subprotocol = new GraphqlTransportWsSubprotocol(new MessageBusStore(TimeProvider.System));

        Assert.ThrowsExactly<ArgumentNullException>(() => subprotocol.StartSession(null!));
    }

    [TestMethod]
    public void StartSession_WaitsTheGivenTimeForConnectionInit()
    {
        var clock = new ManualClock();
        var sender = new RecordingSender();
        var subprotocol = new GraphqlTransportWsSubprotocol(new MessageBusStore(TimeProvider.System), TimeSpan.FromSeconds(2));
        using var session = subprotocol.StartSession(new WebSocketSubprotocolContext(clock, new RecordingExchangeLog(), new RecordingSurlEventPublisher(), 1, "ws://127.0.0.1:80/", "ws", null, sender));

        clock.Advance(TimeSpan.FromSeconds(1.9));
        Assert.IsNull(sender.ClosedWith);
        clock.Advance(TimeSpan.FromSeconds(0.1));

        Assert.AreEqual((ushort)4408, sender.ClosedWith!.Value.Code);
    }

    [TestMethod]
    public void DefaultConnectionInitWaitTimeout_IsFiveSeconds()
    {
        Assert.AreEqual(TimeSpan.FromSeconds(5), GraphqlTransportWsSubprotocol.DefaultConnectionInitWaitTimeout);
    }
}
