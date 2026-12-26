using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.MessageBus;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

[TestClass]
public sealed class SyslogConnectionProtocolServerTests
{
    private const string Whole = "48 " + SpecificationCases.S1;
    private const string Half = "48 <13>1 half";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(Whole, "syslog/user/notice", SpecificationCases.S1)]
    [DataRow("59 " + SpecificationCases.S2, "syslog/local0/error", SpecificationCases.S2)]
    [DataRow("81 " + SpecificationCases.S3, "syslog/user/notice", SpecificationCases.S3)]
    [DataRow("48 " + SpecificationCases.S4, "syslog/user/notice", SpecificationCases.S4)]
    [DataRow("42 " + SpecificationCases.S6, "syslog/user/notice", SpecificationCases.S6)]
    [DataRow(SpecificationCases.R1 + "\n", "syslog/auth/crit", SpecificationCases.R1)]
    [DataRow(SpecificationCases.S1 + "\n", "syslog/user/notice", SpecificationCases.S1)]
    [DataRow(SpecificationCases.R4 + "\n", "syslog/malformed", SpecificationCases.R4)]
    public async Task ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming(string stream, string topic, string message)
    {
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, Connection(stream));

        CollectionAssert.AreEqual(new[] { message }, exchange.Published(topic));
        CollectionAssert.AreEqual(new[] { topic }, exchange.Bus.GetLogTopics().ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_S5_PublishesBothInOrder()
    {
        using var exchange = new SyslogExchange { Scheme = "syslogs" };

        await ServeAsync(exchange, Connection("46 " + SpecificationCases.S5First + "46 " + SpecificationCases.S5Second));

        CollectionAssert.AreEqual(
            new[] { SpecificationCases.S5First, SpecificationCases.S5Second }, exchange.Published("syslog/user/notice"));
        Assert.IsTrue(exchange.Events.Events.OfType<StoreChangedEvent>().All(change => change.ExchangeId == 7));
    }

    [TestMethod]
    public async Task ServeAsync_R5_S1OneByteAtATimeUnderAHeadTimeout_PublishesIt()
    {
        using var exchange = new SyslogExchange { Limits = ExchangeLimits.Default };
        var chunks = Encoding.UTF8.GetBytes(Whole).Select(value => new[] { value });

        await ServeAsync(exchange, new ScriptedConnection(chunks, answersLater: true));

        CollectionAssert.AreEqual(new[] { SpecificationCases.S1 }, exchange.Published("syslog/user/notice"));
    }

    [TestMethod]
    [DataRow(Half, "<13>1 half", "connection ended after 10 of 48 bytes")]
    [DataRow("<13>half", "<13>half", "connection ended before the line feed")]
    public async Task ServeAsync_SenderEndsInsideAFrame_PublishesItAsMalformed(string stream, string bytes, string reason)
    {
        foreach (var resets in new[] { false, true })
        {
            using var exchange = new SyslogExchange { Limits = ExchangeLimits.Default };

            await ServeAsync(exchange, new ScriptedConnection([Encoding.UTF8.GetBytes(stream)], resets));

            CollectionAssert.AreEqual(new[] { bytes }, exchange.Published("syslog/malformed"));
            Assert.AreEqual(reason, exchange.Bus.ReadLog("syslog/malformed", 0, long.MaxValue).Records[0].Message.Headers.Single().Value);
            Assert.IsFalse(exchange.Log.Notes.Any(note => note.Contains("unfinished", StringComparison.Ordinal)));
        }
    }

    // The idle timeout and --max-time both cancel the exchange's token; shutdown cancels its shutdown token too.
    [TestMethod]
    [DataRow(Half, 13, false)]
    [DataRow(Half, 13, true)]
    [DataRow("<13>half", 8, false)]
    [DataRow("48 ", 3, true)]
    [DataRow("junk", 4, true)]
    public async Task ServeAsync_SurlCancelsInsideAFrame_LogsItAndPublishesNothing(string stream, int byteCount, bool readThrowsIOException)
    {
        using var exchange = new SyslogExchange();
        var connection = new ScriptedConnection([Encoding.UTF8.GetBytes(stream)])
        {
            AtTheEnd = async cancellationToken =>
            {
                await exchange.Cancellation.CancelAsync();
                return readThrowsIOException
                    ? throw new IOException("The connection was aborted.")
                    : throw new OperationCanceledException(cancellationToken);
            },
        };
        var serving = new SyslogConnectionProtocolServer(exchange.Bus).ServeAsync(connection, exchange.Context);

        if (readThrowsIOException)
        {
            await serving;
        }
        else
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        }

        Assert.IsEmpty(exchange.Bus.GetLogTopics());
        CollectionAssert.Contains(
            exchange.Log.Notes.ToArray(),
            $"syslog frame unfinished when Surl closed the connection: {byteCount} bytes not published");
    }

    [TestMethod]
    public async Task ServeAsync_SurlCancelsBetweenFrames_LogsNoUnfinishedFrame()
    {
        using var exchange = new SyslogExchange();
        var connection = new ScriptedConnection([Encoding.UTF8.GetBytes(Whole)])
        {
            AtTheEnd = async _ =>
            {
                await exchange.Cancellation.CancelAsync();
                throw new IOException("The connection was aborted.");
            },
        };

        await ServeAsync(exchange, connection);

        CollectionAssert.AreEqual(new[] { SpecificationCases.S1 }, exchange.Published("syslog/user/notice"));
        Assert.IsFalse(exchange.Log.Notes.Any(note => note.Contains("unfinished", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("", false)]
    [DataRow("48 <13>1 half", false)]
    [DataRow("", true)]
    [DataRow("48 <13>1 half", true)]
    public async Task ServeAsync_FirstFrameNotCompleteWithinTheHeadTimeout_ClosesAndPublishesNothing(string stream, bool readThrowsIOException)
    {
        var time = new ManualTimeProvider();
        using var exchange = new SyslogExchange { Limits = ExchangeLimits.Default, Time = time };
        var connection = new ScriptedConnection(stream.Length == 0 ? [] : [Encoding.UTF8.GetBytes(stream)])
        {
            AtTheEnd = cancellationToken =>
            {
                time.FireAll();
                return readThrowsIOException
                    ? throw new IOException("The connection was aborted.")
                    : throw new OperationCanceledException(cancellationToken);
            },
        };

        await ServeAsync(exchange, connection);

        Assert.IsEmpty(exchange.Bus.GetLogTopics());
        CollectionAssert.Contains(exchange.Log.Notes.ToArray(), "The first syslog frame was not complete within the head timeout; closed.");
        Assert.AreEqual(
            stream.Length > 0,
            exchange.Log.Notes.Contains($"syslog frame unfinished when Surl closed the connection: {stream.Length} bytes not published"));
    }

    [TestMethod]
    public async Task ServeAsync_HeadTimerFiringAsTheFirstFrameArrivesWhole_PublishesIt()
    {
        var time = new ManualTimeProvider();
        using var exchange = new SyslogExchange { Limits = ExchangeLimits.Default, Time = time };
        var connection = new ScriptedConnection([Encoding.UTF8.GetBytes(Whole)]) { OnRead = time.FireAll };

        await ServeAsync(exchange, connection);

        CollectionAssert.AreEqual(new[] { SpecificationCases.S1 }, exchange.Published("syslog/user/notice"));
    }

    [TestMethod]
    public async Task ServeAsync_SurlCancelsInsideTheFirstFrameUnderAHeadTimeout_LogsItAsSurlsClose()
    {
        using var exchange = new SyslogExchange { Limits = ExchangeLimits.Default };
        var connection = new ScriptedConnection([Encoding.UTF8.GetBytes(Half)])
        {
            AtTheEnd = async cancellationToken =>
            {
                await exchange.Cancellation.CancelAsync();
                throw new OperationCanceledException(cancellationToken);
            },
        };

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => new SyslogConnectionProtocolServer(exchange.Bus).ServeAsync(connection, exchange.Context));

        Assert.IsEmpty(exchange.Bus.GetLogTopics());
        CollectionAssert.AreEqual(
            new[] { "syslog frame unfinished when Surl closed the connection: 13 bytes not published" }, exchange.Log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_FrameLongerThanMaxMessage_ClosesAndPublishesNothing()
    {
        using var exchange = new SyslogExchange { Limits = ExchangeLimits.Default with { MaxMessageBytes = 47 } };
        var connection = Connection(Whole + Whole);

        await ServeAsync(exchange, connection);

        Assert.IsEmpty(exchange.Bus.GetLogTopics());
        CollectionAssert.Contains(exchange.Log.Notes.ToArray(), "A syslog frame was longer than --max-message allows; closed, nothing published.");
        Assert.AreEqual(1, connection.ReadCount);
    }

    [TestMethod]
    public async Task ServeAsync_DropRule_AbortsTheConnectionAndPublishesNeitherThatFrameNorTheNext()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command });
        using var exchange = new SyslogExchange { Faults = plan };
        var connection = Connection(Whole + Half);

        await ServeAsync(exchange, connection);

        Assert.IsTrue(connection.Aborted);
        Assert.IsEmpty(exchange.Bus.GetLogTopics());
        CollectionAssert.Contains(exchange.Log.Notes.ToArray(), "message dropped the connection, unanswered, by fault rule f1.");
    }

    [TestMethod]
    public async Task ServeAsync_DelayRule_PublishesAfterTheHold()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 0 });
        using var exchange = new SyslogExchange { Faults = plan };

        await ServeAsync(exchange, Connection(Whole));

        CollectionAssert.AreEqual(new[] { SpecificationCases.S1 }, exchange.Published("syslog/user/notice"));
        Assert.AreEqual(FaultKind.Delay, exchange.Events.Events.OfType<FaultAppliedEvent>().Single().Kind);
    }

    [TestMethod]
    [DataRow(FaultKind.Error, null)]
    [DataRow(FaultKind.Drop, 3L)]
    public async Task ServeAsync_RuleThatIsNotAppliedToAMessage_IsNotedAndTheMessagePublished(FaultKind kind, long? afterReceivedBytes)
    {
        var rule = new FaultRule("f1", kind) { Stage = FaultStage.Command, AfterReceivedBytes = afterReceivedBytes };
        using var exchange = new SyslogExchange { Faults = new ScriptedFaultPlan(rule) };

        await ServeAsync(exchange, Connection(Whole));

        CollectionAssert.AreEqual(new[] { SpecificationCases.S1 }, exchange.Published("syslog/user/notice"));
        CollectionAssert.Contains(
            exchange.Log.Notes.ToArray(), $"Fault rule f1 not applied: a {kind} rule is not applied to a syslog message.");
    }

    [TestMethod]
    public async Task ServeAsync_BusGrantsAnonymousNoPublish_LogsAndKeepsServing()
    {
        var grants = new MessageBusConfiguration { AccessGrants = [new TopicAccessGrant("syslog/local0/error", TopicAccessGrant.Everyone, TopicAccessRights.Publish), new TopicAccessGrant("syslog/#", "alice", TopicAccessRights.Publish)] };
        var bus = new MessageBus.MessageBus(TimeProvider.System, configuration: grants);

        await AssertRefusedThenServedAsync(new SyslogExchange(bus), MessageBusOutcome.AccessDenied);
    }

    [TestMethod]
    public async Task ServeAsync_BusRefusesTheSize_LogsAndKeepsServing()
    {
        var bus = new MessageBus.MessageBus(TimeProvider.System, maxMessageBytes: 59);
        var longer = SpecificationCases.S1 + new string('x', 20);
        using var exchange = new SyslogExchange(bus);

        await ServeAsync(exchange, Connection($"68 {longer}59 {SpecificationCases.S2}"));

        CollectionAssert.AreEqual(new[] { "syslog/local0/error" }, bus.GetLogTopics().ToArray());
        CollectionAssert.Contains(exchange.Log.Notes.ToArray(), "syslog message not published to syslog/user/notice: MessageTooLarge");
    }

    [TestMethod]
    public async Task ServeAsync_BusStoreFull_LogsAndKeepsServing()
    {
        var outOfSpace = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.OutOfSpace) { Stage = FaultStage.StoreWrite, Path = "syslog/user/notice" });
        var bus = new MessageBus.MessageBus(TimeProvider.System, faults: outOfSpace);

        await AssertRefusedThenServedAsync(new SyslogExchange(bus), MessageBusOutcome.StoreFull);
    }

    [TestMethod]
    public async Task ServeAsync_ControlCharactersAndLineFeeds_ReachTheLogOnlyInNotesThatEscapeThem()
    {
        const string hostile = "<13>a\u001b[2J\r\n#9 * forged\0\\";
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, Connection($"{hostile.Length} {hostile}"));

        var note = exchange.Log.Notes.Single();
        Assert.AreEqual($"syslog message: format=bsd facility=user severity=notice time=- host=- tag=- bytes={hostile.Length} topic=syslog/user/notice msg={hostile[4..]}", note);
        var written = ExchangeLogEscaping.Escape(Encoding.UTF8.GetBytes(note));
        Assert.IsTrue(written.All(character => character is >= ' ' and <= '~'));
        StringAssert.EndsWith(written, @"msg=a\x1B[2J\r\n#9 * forged\x00\x5C");
        Assert.IsTrue(exchange.Log.Entries.All(entry => entry.Kind == ExchangeLogEntryKind.Note), "Bytes are logged by the engine's recording connection, not by the server.");
    }

    [TestMethod]
    [DataRow(SpecificationCases.S2, "syslog message: format=rfc5424 facility=local0 severity=error time=2026-12-25T10:00:00Z host=web1 app=backup procid=42 msgid=DISK sd=- bytes=59 topic=syslog/local0/error msg=disk full")]
    [DataRow(SpecificationCases.S3, "syslog message: format=rfc5424 facility=user severity=notice time=2026-12-25T10:00:00Z host=web1 app=curl procid=- msgid=- sd=\"[order@32473 id=\"7\" note=\"a\\]b\"]\" bytes=81 topic=syslog/user/notice msg=shipped")]
    [DataRow(SpecificationCases.S6, "syslog message: format=rfc5424 facility=user severity=notice time=2026-12-25T10:00:00Z host=web1 app=curl procid=- msgid=- sd=- bytes=42 topic=syslog/user/notice msg=-")]
    [DataRow(SpecificationCases.R1, "syslog message: format=bsd facility=auth severity=crit time=\"Oct 11 22:14:15\" host=mymachine tag=su bytes=76 topic=syslog/auth/crit msg=: 'su root' failed for lonvick on /dev/pts/8")]
    [DataRow(SpecificationCases.R3, "syslog message: format=malformed reason=\"frame starts with neither a digit nor '<'\" bytes=5 topic=syslog/malformed")]
    public async Task ServeAsync_AMessage_NotesItsFields(string message, string note)
    {
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, Connection(message + "\n"));

        Assert.AreEqual(note, exchange.Log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_SenderWithACertificate_NotesItsSubjectOnce()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var certificate = new CertificateRequest("CN=sender", key, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(100));
        using var exchange = new SyslogExchange { Scheme = "syslogs" };
        var connection = new ScriptedConnection([Encoding.UTF8.GetBytes(Whole + Whole)])
        {
            TlsSession = new TlsSession(SslProtocols.Tls13, default, null, null, certificate),
        };

        await ServeAsync(exchange, connection);

        Assert.AreEqual("syslogs sender certificate: subject=CN=sender", exchange.Log.Notes[0]);
        Assert.HasCount(3, exchange.Log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_NoConnectionOrContext_Throws()
    {
        using var exchange = new SyslogExchange();
        var server = new SyslogConnectionProtocolServer(exchange.Bus);

        CollectionAssert.AreEqual(new[] { "syslog", "syslogs" }, server.Schemes.ToArray());
        Assert.ThrowsExactly<ArgumentNullException>(() => new SyslogConnectionProtocolServer(null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(null!, exchange.Context));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(Connection(string.Empty), null!));
    }

    [TestMethod]
    public async Task ServeAsync_R6_HelloEndedByALineFeedThenCountedS1_PublishesMalformedThenS1()
    {
        await AssertMalformedThenS1Async(SpecificationCases.R6);
    }

    [TestMethod]
    [DataRow(SpecificationCases.R7CountStartingWithZero, DisplayName = "048 hello")]
    [DataRow(SpecificationCases.R7CountNotFollowedByASpace, DisplayName = "12x")]
    public async Task ServeAsync_R7_AnUnreadableLengthThenCountedS1_PublishesMalformedThenS1(string frame)
    {
        await AssertMalformedThenS1Async(frame);
    }

    [TestMethod]
    public async Task ServeAsync_R8_ACountedFrameTheSenderCutsOff_PublishesTheBytesReceivedAsMalformed()
    {
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, Connection("48 <13>1"));

        CollectionAssert.AreEqual(new[] { "<13>1" }, exchange.Published("syslog/malformed"));
        CollectionAssert.AreEqual(new[] { "syslog/malformed" }, exchange.Bus.GetLogTopics().ToArray());
        AssertMalformedHeader(exchange);
    }

    [TestMethod]
    [DataRow(SpecificationCases.R9 + "\n", DisplayName = "ended by a line feed")]
    [DataRow("17 " + SpecificationCases.R9, DisplayName = "counted")]
    public async Task ServeAsync_R9_FacilityTwelve_PublishesUnderItsNumber(string stream)
    {
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, Connection(stream));

        CollectionAssert.AreEqual(new[] { SpecificationCases.R9 }, exchange.Published("syslog/12/error"));
        CollectionAssert.AreEqual(new[] { "syslog/12/error" }, exchange.Bus.GetLogTopics().ToArray());
        Assert.IsEmpty(exchange.Bus.ReadLog("syslog/12/error", 0, long.MaxValue).Records[0].Message.Headers);
    }

    // R6 and R7: the frame, a line feed, then S1 with its length, over one connection.
    private async Task AssertMalformedThenS1Async(string frame)
    {
        using var exchange = new SyslogExchange();

        await ServeAsync(exchange, Connection(frame + "\n" + Whole));

        CollectionAssert.AreEqual(new[] { frame }, exchange.Published("syslog/malformed"));
        CollectionAssert.AreEqual(new[] { SpecificationCases.S1 }, exchange.Published("syslog/user/notice"));
        CollectionAssert.AreEqual(
            new[] { "syslog/malformed", "syslog/user/notice" },
            exchange.Events.Events.OfType<StoreChangedEvent>().Select(change => change.Name).ToArray());
        AssertMalformedHeader(exchange);
    }

    // The specification puts the reason in this header and leaves its words to Surl.
    private static void AssertMalformedHeader(SyslogExchange exchange)
    {
        var header = exchange.Bus.ReadLog("syslog/malformed", 0, long.MaxValue).Records[0].Message.Headers.Single();
        Assert.AreEqual("syslog-malformed", header.Name);
        Assert.AreNotEqual(string.Empty, header.Value);
    }

    private static ScriptedConnection Connection(string stream) => new([Encoding.UTF8.GetBytes(stream)]);

    private Task ServeAsync(SyslogExchange exchange, ScriptedConnection connection) =>
        new SyslogConnectionProtocolServer(exchange.Bus).ServeAsync(connection, exchange.Context)
            .WaitAsync(TestContext.CancellationToken);

    // S1 is refused; S2 after it on the same connection is published.
    private async Task AssertRefusedThenServedAsync(SyslogExchange exchange, MessageBusOutcome outcome)
    {
        using (exchange)
        {
            await ServeAsync(exchange, Connection(Whole + "59 " + SpecificationCases.S2));

            CollectionAssert.AreEqual(new[] { "syslog/local0/error" }, exchange.Bus.GetLogTopics().ToArray());
            CollectionAssert.Contains(exchange.Log.Notes.ToArray(), $"syslog message not published to syslog/user/notice: {outcome}");
        }
    }
}
