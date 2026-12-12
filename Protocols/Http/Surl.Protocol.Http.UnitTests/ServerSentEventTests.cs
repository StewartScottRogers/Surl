using System.Text;

namespace Surl.Protocol.Http;

/// <summary>One event or comment item and its stream text (WHATWG HTML section 9.2.5; ADR-0220 decision 2).</summary>
[TestClass]
public sealed class ServerSentEventTests
{
    [TestMethod]
    public void ToText_AnEventWithEveryField_WritesIdEventAndOneDataLinePerLine()
    {
        var item = ServerSentEvent.CreateEvent("first\nsecond", "7", "update");

        Assert.AreEqual("id: 7\nevent: update\ndata: first\ndata: second\n\n", item.ToText());
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(item.ToText()), item.ToBytes());
        Assert.IsFalse(item.IsComment);
    }

    [TestMethod]
    public void ToText_NoIdAndTheDefaultType_WritesOnlyData()
    {
        Assert.AreEqual("data: hello\n\n", ServerSentEvent.CreateEvent("hello", null, "message").ToText());
        Assert.AreEqual("data: hello\n\n", ServerSentEvent.CreateEvent("hello", null, string.Empty).ToText());
    }

    [TestMethod]
    public void ToText_EmptyIdAndEmptyDataLine_WritesNoSpaceAfterTheColon()
    {
        Assert.AreEqual("id:\ndata:\ndata: x\n\n", ServerSentEvent.CreateEvent("\nx", string.Empty).ToText());
    }

    [TestMethod]
    public void CreateEvent_CarriageReturns_AreReadAsLineFeeds()
    {
        Assert.AreEqual("a\nb\nc", ServerSentEvent.CreateEvent("a\r\nb\rc").Data);
    }

    [TestMethod]
    public void ToText_AComment_WritesOneColonLinePerLine()
    {
        var item = ServerSentEvent.CreateComment("keep-alive\r\nagain");

        Assert.AreEqual(": keep-alive\n: again\n\n", item.ToText());
        Assert.IsTrue(item.IsComment);
        Assert.IsNull(item.Data);
    }

    [TestMethod]
    public void CreateEvent_AnIdOrTypeWithALineBreakOrNul_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ServerSentEvent.CreateEvent("x", "a\nb"));
        Assert.ThrowsExactly<ArgumentException>(() => ServerSentEvent.CreateEvent("x", "a\0b"));
        Assert.ThrowsExactly<ArgumentException>(() => ServerSentEvent.CreateEvent("x", null, "a\rb"));
    }

    [TestMethod]
    public void CreateEvent_DataPastTheLimit_IsRefusedAndTheLimitItself_IsKept()
    {
        var atLimit = new string('x', ServerSentEvent.MaxDataBytes);

        Assert.AreEqual(atLimit, ServerSentEvent.CreateEvent(atLimit).Data);
        Assert.ThrowsExactly<ArgumentException>(() => ServerSentEvent.CreateEvent(atLimit + "x"));
    }

    [TestMethod]
    public void Create_NullArguments_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ServerSentEvent.CreateEvent(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ServerSentEvent.CreateComment(null!));
    }
}
