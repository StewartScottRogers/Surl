using Surl.MessageBus;

namespace Surl.WebSocketSubprotocol.Wamp;

[TestClass]
public sealed class WampEventPayloadsTests
{
    [TestMethod]
    [DataRow("""{"k":1}""", """{"k":1}""")]
    [DataRow("[1]", null)]
    [DataRow("not json", null)]
    public void ArgumentsKwOf_AHeaderHoldingAJsonObject_IsTheDictionary(string header, string? expected)
    {
        var message = new BusMessage("a/b", ReadOnlyMemory<byte>.Empty) { Headers = [new(WampEventPayloads.ArgumentsKwHeader, header)] };

        Assert.AreEqual(expected, WampEventPayloads.ArgumentsKwOf(message));
    }

    [TestMethod]
    public void ArgumentsKwOf_NoHeader_IsNull()
    {
        Assert.IsNull(WampEventPayloads.ArgumentsKwOf(new BusMessage("a/b", ReadOnlyMemory<byte>.Empty)));
    }

    [TestMethod]
    [DataRow("42", 42L)]
    [DataRow("-1", null)]
    [DataRow("abc", null)]
    public void PublicationOf_AHeaderHoldingAnId_IsTheId(string header, long? expected)
    {
        var message = new BusMessage("a/b", ReadOnlyMemory<byte>.Empty) { Headers = [new(WampEventPayloads.PublicationHeader, header)] };

        Assert.AreEqual(expected, WampEventPayloads.PublicationOf(message));
    }

    [TestMethod]
    public void PublicationOf_NoHeader_IsNull()
    {
        Assert.IsNull(WampEventPayloads.PublicationOf(new BusMessage("a/b", ReadOnlyMemory<byte>.Empty)));
    }

    [TestMethod]
    [DataRow(2, "WELCOME")]
    [DataRow(17, "PUBLISHED")]
    [DataRow(33, "SUBSCRIBED")]
    [DataRow(35, "UNSUBSCRIBED")]
    [DataRow(36, "EVENT")]
    [DataRow(5, "AUTHENTICATE")]
    [DataRow(1, "HELLO")]
    [DataRow(3, "ABORT")]
    [DataRow(6, "GOODBYE")]
    [DataRow(8, "ERROR")]
    [DataRow(16, "PUBLISH")]
    [DataRow(32, "SUBSCRIBE")]
    [DataRow(34, "UNSUBSCRIBE")]
    [DataRow(48, "CALL")]
    [DataRow(64, "REGISTER")]
    [DataRow(66, "UNREGISTER")]
    [DataRow(1000, "1000")]
    public void NameOf_ATypeCode_IsTheNameWampGivesIt(int typeCode, string expected)
    {
        Assert.AreEqual(expected, WampMessageTypes.NameOf(typeCode));
    }
}
