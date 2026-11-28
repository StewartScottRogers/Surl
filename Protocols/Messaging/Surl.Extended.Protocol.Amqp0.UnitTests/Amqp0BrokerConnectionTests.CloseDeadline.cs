using System.Net;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0ChannelTestBytes;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0TestBytes;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// The one second the broker's own <c>connection.close</c>, what is queued ahead of it and the
/// completion of writes have from the violation (ADR-0006 section 5 and amendment 3; BL-2182).
/// </summary>
public sealed partial class Amqp0BrokerConnectionTests
{
    private const string MissedCloseDeadline = "The writes did not end within the connection.close's 1-second write deadline.";

    private static readonly byte[] BadFrameEnd = [0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

    [TestMethod]
    [DataRow(false, DisplayName = "a frame with a wrong frame-end")]
    [DataRow(true, DisplayName = "a frame above frame-max")]
    public async Task FrameError_CloseWriteStalled_EndsAtTheDeadlineWithoutAnAbort(bool oversize)
    {
        var badFrame = oversize ? Frame(1, 0, new byte[4100]) : BadFrameEnd;
        var inner = StayingClient(ProtocolHeader, PlainStartOk, TuneOk(0, 4096, 0), Open("/"), badFrame);
        var opened = Concat(Start("PLAIN AMQPLAIN"), Tune(), OpenOk());
        var connection = new UnitTestOpenOkThenStallingConnection(inner, opened.Length);
        var (serving, clock, log) = Serve(NewBroker(NewBus()), connection);
        await WaitForAsync(() => connection.Stalled && HasNote(log, "Closed the connection with 501"));

        await AssertEndsAtTheCloseDeadlineAsync(serving, clock);

        CollectionAssert.AreEqual(opened, inner.WrittenBytes);
        Assert.IsFalse(inner.Aborted);
        Assert.Contains(MissedCloseDeadline, log.Notes);
    }

    [TestMethod]
    public async Task FrameError_CloseOkWhileTheCloseWriteIsStalled_EndsAtTheDeadline()
    {
        var inner = StayingClient(ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), BadFrameEnd, CloseOk());
        var connection = new UnitTestOpenOkThenStallingConnection(inner, Concat(Start("PLAIN AMQPLAIN"), Tune(), OpenOk()).Length);
        var (serving, clock, log) = Serve(NewBroker(NewBus()), connection);
        await WaitForAsync(() => connection.Stalled && HasNote(log, "Closed the connection with 501"));

        await AssertEndsAtTheCloseDeadlineAsync(serving, clock);

        Assert.IsFalse(inner.Aborted);
        Assert.Contains(MissedCloseDeadline, log.Notes);
        Assert.DoesNotContain("No connection.close-ok arrived within one second.", log.Notes);
    }

    [TestMethod]
    public async Task ResourceError_DeliveryStalledAheadOfTheClose_EndsAtTheDeadlineWithoutAnAbort()
    {
        var inner = StayingClient(
            ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), ChannelOpen(1), ChannelOpen(2),
            QueueDeclare(1, "q"), PublishText(1, string.Empty, "q", "one"), Consume(1, "q", "c1"),
            Publish(1, string.Empty, "q"), ContentHeader(1, 60), Publish(2, string.Empty, "q"), ContentHeader(2, 60));
        var beforeDelivery = Concat(Prefix(), ChannelOpenOk(2), QueueDeclareOk(1, "q"), ConsumeOk(1, "c1"));
        var connection = new UnitTestOpenOkThenStallingConnection(inner, beforeDelivery.Length);
        var (serving, clock, log) = Serve(NewBroker(new MessageBus.MessageBus(new ManualTimeProvider(), maxMessageBytes: 100)), connection);
        await WaitForAsync(() => connection.Stalled && HasNote(log, "Closed the connection with 506"));

        await AssertEndsAtTheCloseDeadlineAsync(serving, clock);

        CollectionAssert.AreEqual(beforeDelivery, inner.WrittenBytes);
        Assert.IsFalse(inner.Aborted);
        Assert.Contains(MissedCloseDeadline, log.Notes);
    }

    [TestMethod]
    public async Task CloseBeforeOpenOk_WriteStalled_EndsAtTheDeadlineWithoutAnAbort()
    {
        var inner = StayingClient(ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("tenant-a"));
        var tuned = Concat(Start("PLAIN AMQPLAIN"), Tune());
        var connection = new UnitTestOpenOkThenStallingConnection(inner, tuned.Length);
        var (serving, clock, log) = Serve(NewBroker(NewBus()), connection);
        await WaitForAsync(() => connection.Stalled);

        await AssertEndsAtTheCloseDeadlineAsync(serving, clock);

        CollectionAssert.AreEqual(tuned, inner.WrittenBytes);
        Assert.IsFalse(inner.Aborted);
        Assert.Contains(MissedCloseDeadline, log.Notes);
    }

    [TestMethod]
    public async Task Close_CompletionOfWritesStalled_EndsAtTheDeadlineWithoutAnAbort()
    {
        var inner = StayingClient(ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), BadFrameEnd, CloseOk());
        var connection = new UnitTestWriteCompletionConnection(inner, new TaskCompletionSource().Task);
        var (serving, clock, log) = Serve(NewBroker(NewBus()), connection);
        await WaitForAsync(() => connection.CompletionStarted);

        await AssertEndsAtTheCloseDeadlineAsync(serving, clock);

        CollectionAssert.AreEqual(
            Concat(Start("PLAIN AMQPLAIN"), Tune(), OpenOk(), BrokerClose(501, "FRAME_ERROR - malformed frame", 0, 0)), inner.WrittenBytes);
        Assert.IsFalse(inner.Aborted);
        Assert.Contains(MissedCloseDeadline, log.Notes);
    }

    [TestMethod]
    public async Task Close_CloseOkInTime_CompletesTheWrites()
    {
        var inner = StayingClient(ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), BadFrameEnd, CloseOk());
        var (serving, _, log) = Serve(NewBroker(NewBus()), inner);

        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(inner.WritesCompleted);
        Assert.DoesNotContain(MissedCloseDeadline, log.Notes);
    }

    [TestMethod]
    public async Task Close_WrittenButNoCloseOk_MissesNoWriteDeadline()
    {
        var inner = StayingClient(ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), BadFrameEnd);
        var expected = Concat(Start("PLAIN AMQPLAIN"), Tune(), OpenOk(), BrokerClose(501, "FRAME_ERROR - malformed frame", 0, 0));
        var (serving, clock, log) = Serve(NewBroker(NewBus()), inner);
        await WaitForAsync(() => inner.WrittenBytes.Length == expected.Length);

        await AssertEndsAtTheCloseDeadlineAsync(serving, clock);

        CollectionAssert.AreEqual(expected, inner.WrittenBytes);
        Assert.Contains("No connection.close-ok arrived within one second.", log.Notes);
        Assert.DoesNotContain(MissedCloseDeadline, log.Notes);
    }

    [TestMethod]
    public async Task Close_ClientGoneBeforeTheCompletionOfWrites_EndsWithANote()
    {
        var inner = StayingClient(ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), BadFrameEnd, CloseOk());
        var connection = new UnitTestWriteCompletionConnection(inner, Task.FromException(new IOException("reset")));
        var (serving, _, log) = Serve(NewBroker(NewBus()), connection);

        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.Contains("The writes after connection.close could not be completed (reset).", log.Notes);
    }

    private static InMemoryConnection StayingClient(params byte[][] chunks) =>
        new(chunks.Select(chunk => (ReadOnlyMemory<byte>)chunk), peerHalfClosesWhenExhausted: false);

    private (Task Serving, ManualTimeProvider Clock, RecordingExchangeLog Log) Serve(Amqp0Broker broker, IConnection connection)
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        return (broker.ServeAsync(connection, Context(log) with { TimeProvider = clock }), clock, log);
    }

    private static bool HasNote(RecordingExchangeLog log, string start) =>
        log.Notes.ToList().Exists(note => note.StartsWith(start, StringComparison.Ordinal));

    private async Task AssertEndsAtTheCloseDeadlineAsync(Task serving, ManualTimeProvider clock)
    {
        clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
    }

    private async Task WaitForAsync(Func<bool> condition)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (!condition())
        {
            if (TimeProvider.System.GetElapsedTime(started) > TimeSpan.FromSeconds(30))
            {
                Assert.Fail("The broker did not reach the expected state in time.");
            }

            await Task.Delay(1, TestContext.CancellationToken);
        }
    }
}
