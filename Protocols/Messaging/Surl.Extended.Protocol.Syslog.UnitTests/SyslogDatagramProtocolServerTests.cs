using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

[TestClass]
public sealed class SyslogDatagramProtocolServerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(SpecificationCases.S1, "syslog/user/notice")]
    [DataRow(SpecificationCases.S2, "syslog/local0/error")]
    [DataRow(SpecificationCases.S3, "syslog/user/notice")]
    [DataRow(SpecificationCases.S4, "syslog/user/notice")]
    [DataRow(SpecificationCases.S6, "syslog/user/notice")]
    [DataRow(SpecificationCases.R1, "syslog/auth/crit")]
    [DataRow(SpecificationCases.R3, "syslog/malformed")]
    [DataRow(SpecificationCases.R4, "syslog/malformed")]
    public async Task ServeAsync_SpecificationCaseInADatagram_PublishesItAsReceived(string message, string topic)
    {
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, Encoding.UTF8.GetBytes(message));

        CollectionAssert.AreEqual(new[] { message }, exchange.Published(topic));
        CollectionAssert.AreEqual(new[] { topic }, exchange.Bus.GetLogTopics().ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_S5InTwoDatagrams_PublishesBothInOrderInOneExchange()
    {
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, Encoding.UTF8.GetBytes(SpecificationCases.S5First), Encoding.UTF8.GetBytes(SpecificationCases.S5Second));

        CollectionAssert.AreEqual(
            new[] { SpecificationCases.S5First, SpecificationCases.S5Second }, exchange.Published("syslog/user/notice"));
        var changes = exchange.Events.Events.OfType<StoreChangedEvent>().ToArray();
        Assert.HasCount(2, changes);
        Assert.IsTrue(changes.All(change => change is { ExchangeId: 7, ByteCount: 46 } && change.Change == StoreChange.Published));
        Assert.IsTrue(changes.All(change => change.Name == "syslog/user/notice"));
    }

    [TestMethod]
    public async Task ServeAsync_R9_ADatagramWithFacilityTwelve_PublishesUnderItsNumber()
    {
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, Encoding.UTF8.GetBytes(SpecificationCases.R9));

        CollectionAssert.AreEqual(new[] { SpecificationCases.R9 }, exchange.Published("syslog/12/error"));
    }

    // RFC 5426 section 3.2: the largest datagram UDP over IPv4 carries. --max-message is for framed messages only.
    [TestMethod]
    public async Task ServeAsync_ADatagramOf65507Bytes_IsPublishedWholeWhateverMaxMessageIs()
    {
        using var exchange = new SyslogExchange { Limits = ExchangeLimits.Default with { MaxMessageBytes = 10 } };
        const string Header = "<13>1 - - - - - - ";
        var message = Header + new string('x', 65507 - Header.Length);

        await ServeAsync(exchange, Encoding.UTF8.GetBytes(message));

        CollectionAssert.AreEqual(new[] { message }, exchange.Published("syslog/user/notice"));
    }

    [TestMethod]
    public async Task ServeAsync_R3ThenS1_KeepsServingAndMarksTheMalformedOne()
    {
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, "hello"u8.ToArray(), [], Encoding.UTF8.GetBytes(SpecificationCases.S1));

        CollectionAssert.AreEqual(new[] { "hello", string.Empty }, exchange.Published("syslog/malformed"));
        CollectionAssert.AreEqual(new[] { SpecificationCases.S1 }, exchange.Published("syslog/user/notice"));
        var header = exchange.Bus.ReadLog("syslog/malformed", 0, long.MaxValue).Records[0].Message.Headers.Single();
        Assert.AreEqual("syslog-malformed", header.Name);
        Assert.AreEqual("no priority", header.Value);
        Assert.IsEmpty(exchange.Bus.ReadLog("syslog/user/notice", 0, long.MaxValue).Records[0].Message.Headers);
    }

    [TestMethod]
    public async Task ServeAsync_DropRule_DoesNotPublishThatMessageAndServesTheNext()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command, Path = "syslog/local0/error" });
        using var exchange = new SyslogExchange { Faults = plan };

        await ServeAsync(exchange, Encoding.UTF8.GetBytes(SpecificationCases.S2), Encoding.UTF8.GetBytes(SpecificationCases.S1));

        CollectionAssert.AreEqual(new[] { "syslog/user/notice" }, exchange.Bus.GetLogTopics().ToArray());
        Assert.AreEqual("f1", exchange.Events.Events.OfType<FaultAppliedEvent>().Single().RuleId);
        var point = plan.Points[0];
        Assert.AreEqual(FaultStage.Command, point.Stage);
        Assert.AreEqual(7L, point.ExchangeId);
        Assert.AreEqual("syslog://127.0.0.1:514/", point.ListenUrl);
        Assert.AreEqual("syslog", point.Scheme);
        Assert.AreEqual("message", point.Command);
        Assert.IsNull(point.Account);
    }

    [TestMethod]
    public void Constructor_NoBus_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new SyslogDatagramProtocolServer(null!));

    [TestMethod]
    public async Task ServeAsync_NoFlowOrContext_Throws()
    {
        using var exchange = new SyslogExchange();
        var server = new SyslogDatagramProtocolServer(exchange.Bus);

        CollectionAssert.AreEqual(new[] { "syslog" }, server.Schemes.ToArray());
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(null!, exchange.Context));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(new ScriptedDatagramFlow([]), null!));
    }

    // Serves the datagrams, then cancels the exchange as the idle timeout would.
    private async Task ServeAsync(SyslogExchange exchange, params byte[][] datagrams)
    {
        var flow = new ScriptedDatagramFlow(datagrams);
        var serving = new SyslogDatagramProtocolServer(exchange.Bus).ServeAsync(flow, exchange.Context);
        await flow.Drained.WaitAsync(TestContext.CancellationToken);
        await exchange.Cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
    }
}
