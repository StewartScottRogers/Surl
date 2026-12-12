using Surl.Protocol.Abstractions;

namespace Surl.Api;

[TestClass]
public sealed class SurlFaultTests
{
    [TestMethod]
    public void ProtocolError_ANullReply_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SurlFault.ProtocolError(null!));
    }

    [TestMethod]
    public void Factories_EachKind_SetOnlyItsKindAndItsOwnParameter()
    {
        var delay = SurlFault.Delay(TimeSpan.FromSeconds(1));

        Assert.AreEqual(FaultKind.Delay, delay.Kind);
        Assert.AreEqual(TimeSpan.FromSeconds(1), delay.DelayDuration);
        Assert.AreEqual(FaultKind.Drop, SurlFault.DropConnection().Kind);
        Assert.AreEqual(FaultKind.RefuseLogin, SurlFault.RefuseLogin().Kind);
        Assert.AreEqual("421 Bye", SurlFault.ProtocolError("421 Bye").Reply);
        Assert.AreEqual(FaultKind.OutOfSpace, SurlFault.OutOfSpace().Kind);
        Assert.IsNull(SurlFault.OutOfSpace().Listener);
    }

    [TestMethod]
    public void Close_Unset_IsResetAndLeavesTheItemWithoutAKey()
    {
        var fault = SurlFault.DropConnection() with { AfterBytes = 10 };

        Assert.AreEqual(FaultClose.Reset, fault.Close);
        Assert.AreEqual("drop;after-bytes=10", fault.ToItem());
    }

    [TestMethod]
    public void ToItem_AfterReceivedBytes_IsWrittenAndSurvivesAPlanRule()
    {
        var fault = SurlFault.DropConnection() with { Command = "PATCH", AfterReceivedBytes = 600 };
        var rule = new FaultRule("f1", FaultKind.Drop) { Command = "PATCH", AfterReceivedBytes = 600 };

        Assert.AreEqual("drop;command=PATCH;after-received-bytes=600", fault.ToItem());
        Assert.AreEqual(fault.ToItem(), SurlFault.WithoutCountFrom(rule).ToItem());
    }

    [TestMethod]
    public void ToItem_AGracefulClose_IsWrittenAfterAfterBytes()
    {
        var fault = SurlFault.DropConnection() with { Close = FaultClose.Graceful, AfterBytes = 10, Times = 2 };

        Assert.AreEqual("drop;after-bytes=10;close=graceful;times=2", fault.ToItem());
    }

    [TestMethod]
    public void WithoutCountFrom_ARuleWithAGracefulClose_KeepsItInTheItem()
    {
        var rule = new FaultRule("f1", FaultKind.Drop) { AfterBytes = 5, Close = FaultClose.Graceful };

        var fault = SurlFault.WithoutCountFrom(rule);

        Assert.AreEqual(FaultClose.Graceful, fault.Close);
        Assert.AreEqual("drop;after-bytes=5;close=graceful", fault.ToItem());
    }

    [TestMethod]
    public void ToItem_EncodesOnlyTheItemGrammarsDelimiters()
    {
        var fault = SurlFault.ProtocolError("503 Busy; later") with { Scheme = "http", Path = "/a b=c;%" };

        var control = SurlFault.ProtocolError("a\u0001b\u0085c");

        Assert.AreEqual("error;scheme=http;path=/a b%3Dc%3B%25;reply=503 Busy%3B later", fault.ToItem());
        Assert.AreEqual("error;reply=a%01b%C2%85c", control.ToItem());
    }
    [TestMethod]
    public void ToItem_AFractionOfAMillisecond_IsLeftForTheReaderToRefuse()
    {
        var fault = SurlFault.Delay(TimeSpan.FromTicks(15_000));

        Assert.AreEqual("delay;ms=1.5", fault.ToItem());
    }
}
