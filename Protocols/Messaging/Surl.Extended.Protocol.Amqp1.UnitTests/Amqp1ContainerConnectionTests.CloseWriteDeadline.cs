using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// The one-second write deadline of every <c>close</c> carrying an error (ADR-0006 section 5 and
/// amendment 3; NFR-017): it starts at the violation, covers whatever is queued ahead of the close and
/// the completion of writes, and a close that misses it is given up on without an abort.
/// </summary>
public sealed partial class Amqp1ContainerConnectionTests
{
    private const string CloseDeadlineMissed = "The close was not written within its one-second write deadline; the connection is closed without it.";

    // A frame header whose size field is one past the 65536 the container offers.
    private static readonly byte[] OversizeFrameHeader = Convert.FromHexString("0001000102000000");

    [TestMethod]
    public async Task ServeAsync_OversizeFrameFromAStalledClient_EndsAtTheCloseWriteDeadline()
    {
        using var stall = new CancellationTokenSource();
        var clock = new ManualTimeProvider();
        var log = new CancellingExchangeLog(stall, "Closed with ");
        var inner = new InMemoryConnection([ClientOpen, OversizeFrameHeader], peerHalfClosesWhenExhausted: false);
        var connection = new StallingWritesConnection(inner, stall.Token);

        var serving = StalledContainer(connection, clock, log, Options(TimeSpan.FromSeconds(120))).ServeAsync();
        await WaitUntilAsync(() => connection.IsStalled);

        await AssertEndsAtTheCloseWriteDeadlineAsync(serving, clock, inner, log);
        Assert.IsInstanceOfType<Amqp1Open>((await ReadWrittenAsync(inner.WrittenBytes)).Single().Performative);
    }

    [TestMethod]
    public async Task ServeAsync_IdleTimeOutOfAStalledClient_EndsAtTheCloseWriteDeadline()
    {
        using var stall = new CancellationTokenSource();
        var clock = new ManualTimeProvider();
        var log = new CancellingExchangeLog(stall, "Closed with ");
        var inner = new InMemoryConnection([ClientOpen], peerHalfClosesWhenExhausted: false);
        var connection = new StallingWritesConnection(inner, stall.Token);
        var serving = StalledContainer(connection, clock, log, Options(TimeSpan.FromSeconds(10))).ServeAsync();
        await WaitUntilAsync(() => inner.WrittenBytes.Length > 0 && clock.PendingTimerCount == 1);

        clock.Advance(TimeSpan.FromSeconds(10));
        await WaitUntilAsync(() => connection.IsStalled);

        await AssertEndsAtTheCloseWriteDeadlineAsync(serving, clock, inner, log);
        Assert.IsInstanceOfType<Amqp1Open>((await ReadWrittenAsync(inner.WrittenBytes)).Single().Performative);
        CollectionAssert.Contains(log.Notes, "Closed with amqp:resource-limit-exceeded: idle time-out expired.");
    }

    [TestMethod]
    public async Task ServeAsync_PartialDeliveriesPastTheLimitFromAStalledClient_EndsAtTheCloseWriteDeadline()
    {
        using var stall = new CancellationTokenSource();
        var clock = new ManualTimeProvider();
        var log = new CancellingExchangeLog(stall, "Closed with ");
        var inner = OpenEndedConnection(
            Open(),
            Begin(),
            BusFrame(SenderAttach(0, "orders")),
            BusFrame(SenderAttach(1, "orders")),
            BusFrame(new Amqp1Transfer(0) { DeliveryId = 0, DeliveryTag = [1], More = true }, Message.AsMemory(0, 15)),
            BusFrame(new Amqp1Transfer(1) { DeliveryId = 1, DeliveryTag = [2], More = true }, Message.AsMemory(0, 15)));
        var connection = new StallingWritesConnection(inner, stall.Token);
        var bus = new MessageBus.MessageBus(new ManualTimeProvider(), maxMessageBytes: 20);

        var serving = StalledContainer(connection, clock, log, Options(TimeSpan.FromSeconds(120)), bus).ServeAsync();
        await WaitUntilAsync(() => connection.IsStalled);

        await AssertEndsAtTheCloseWriteDeadlineAsync(serving, clock, inner, log);
        Assert.IsFalse((await ReadWrittenAsync(inner.WrittenBytes)).Any(frame => frame.Performative is Amqp1Close));
        CollectionAssert.Contains(log.Notes, "Closed with amqp:resource-limit-exceeded: partial deliveries exceed the message size.");
    }

    [TestMethod]
    public async Task ServeAsync_StalledDeliveryHoldingTheStateGate_EndsAtTheCloseWriteDeadline()
    {
        using var stall = new CancellationTokenSource();
        var clock = new ManualTimeProvider();
        var log = new CancellingExchangeLog(stall, "Closed with ");
        var inner = OpenEndedConnection(
            Open(),
            Begin(),
            BusFrame(ReceiverAttach(0, "/topic/news")),
            BusFrame(new Amqp1Flow(100, 0, 100) { NextIncomingId = 0, Handle = 0, DeliveryCount = 0, LinkCredit = 10, Echo = true }));
        var connection = new StallingWritesConnection(inner, stall.Token);
        var bus = new MessageBus.MessageBus(new ManualTimeProvider());
        var serving = StalledContainer(connection, clock, log, Options(TimeSpan.FromSeconds(10)), bus).ServeAsync();
        await WaitUntilWrittenAsync(async () => (await ReadWrittenAsync(inner.WrittenBytes)).Any(frame => frame.Performative is Amqp1Flow));
        var written = inner.WrittenBytes.Length;
        await stall.CancelAsync();
        Assert.AreEqual(MessageBusOutcome.Succeeded, bus.Publish(new BusMessage("news", Message)).Outcome);
        await WaitUntilAsync(() => connection.IsStalled && clock.PendingTimerCount == 1);

        // The idle time-out: its close waits for the state gate the stalled delivery holds.
        clock.Advance(TimeSpan.FromSeconds(10));
        await WaitUntilAsync(() => clock.PendingTimerCount == 1);

        await AssertEndsAtTheCloseWriteDeadlineAsync(serving, clock, inner, log);
        Assert.HasCount(written, inner.WrittenBytes);
        CollectionAssert.Contains(log.Notes, "Closed with amqp:resource-limit-exceeded: idle time-out expired.");
    }

    [TestMethod]
    public async Task ServeAsync_StalledEmptyFrameHoldingTheWriteGate_EndsAtTheCloseWriteDeadline()
    {
        using var stall = new CancellationTokenSource();
        var clock = new ManualTimeProvider();
        var log = new CancellingExchangeLog(stall, "Closed with ");
        var inner = OpenEndedConnection(Frame(0, new Amqp1Open("client") { IdleTimeOut = 1000 }));
        var connection = new StallingWritesConnection(inner, stall.Token);
        var serving = StalledContainer(connection, clock, log, Options(TimeSpan.FromSeconds(10))).ServeAsync();
        await WaitUntilAsync(() => inner.WrittenBytes.Length > 0 && clock.PendingTimerCount == 2);
        var written = inner.WrittenBytes.Length;
        await stall.CancelAsync();
        clock.Advance(TimeSpan.FromMilliseconds(500));
        await WaitUntilAsync(() => connection.IsStalled);

        // The idle time-out: its close waits for the write gate the stalled empty frame holds.
        clock.Advance(TimeSpan.FromMilliseconds(9500));
        await WaitUntilAsync(() => clock.PendingTimerCount == 1);

        await AssertEndsAtTheCloseWriteDeadlineAsync(serving, clock, inner, log);
        Assert.HasCount(written, inner.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_RefusedOpenFromAStalledClient_EndsAtTheCloseWriteDeadline()
    {
        using var stall = new CancellationTokenSource();
        await stall.CancelAsync();
        var clock = new ManualTimeProvider();
        var log = new CancellingExchangeLog(stall, "Closed with ");
        var inner = OpenEndedConnection(Frame(0, new Amqp1Open("client") { MaxFrameSize = 511 }));
        var connection = new StallingWritesConnection(inner, stall.Token);

        var serving = StalledContainer(connection, clock, log, Options(TimeSpan.FromSeconds(120))).ServeAsync();
        await WaitUntilAsync(() => connection.IsStalled);

        await AssertEndsAtTheCloseWriteDeadlineAsync(serving, clock, inner, log);
        Assert.IsEmpty(inner.WrittenBytes);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "a close for an oversize frame")]
    [DataRow(true, DisplayName = "the close of an exchange cancelled for a limit")]
    public async Task ServeAsync_CompletionOfWritesThatTakesNoToken_EndsAtTheCloseWriteDeadline(bool isCancelledForALimit)
    {
        using var cancellation = new CancellationTokenSource();
        using var unused = new CancellationTokenSource();
        var clock = new ManualTimeProvider();
        var log = new CancellingExchangeLog(unused, "Closed with ");
        var inner = isCancelledForALimit ? OpenEndedConnection(ClientOpen) : OpenEndedConnection(ClientOpen, OversizeFrameHeader);
        var connection = new StallingWritesConnection(inner, CancellationToken.None) { StallsCompletionOfWrites = true };
        var context = Context(clock, log, cancellation.Token);
        var serving = new Amqp1ContainerConnection(connection, context, Options(TimeSpan.FromSeconds(120)), new MessageBus.MessageBus(new ManualTimeProvider()), "alice").ServeAsync();
        if (isCancelledForALimit)
        {
            await WaitUntilAsync(() => inner.WrittenBytes.Length > 0 && clock.PendingTimerCount == 1);
            await cancellation.CancelAsync();
        }

        await WaitUntilAsync(() => connection.IsStalled);

        await AssertEndsAtTheCloseWriteDeadlineAsync(serving, clock, inner, log);
        Assert.IsInstanceOfType<Amqp1Close>((await ReadWrittenAsync(inner.WrittenBytes)).Last().Performative);
    }

    private static InMemoryConnection OpenEndedConnection(params byte[][] frames) =>
        new(frames.Select(frame => (ReadOnlyMemory<byte>)frame), peerHalfClosesWhenExhausted: false);

    private static Amqp1ContainerConnection StalledContainer(
        StallingWritesConnection connection, TimeProvider clock, IExchangeLog log, Amqp1ContainerOptions options, MessageBus.MessageBus? bus = null) =>
        new(connection, Context(clock, log, CancellationToken.None), options, bus ?? new MessageBus.MessageBus(new ManualTimeProvider()), "alice");

    // Not before the second has passed, then at once; closed without an abort, the miss noted.
    private async Task AssertEndsAtTheCloseWriteDeadlineAsync(Task serving, ManualTimeProvider clock, InMemoryConnection connection, CancellingExchangeLog log)
    {
        clock.Advance(Amqp1ContainerConnection.ErrorCloseWriteDeadline - TimeSpan.FromMilliseconds(1));
        await Task.Yield();
        Assert.IsFalse(serving.IsCompleted);
        CollectionAssert.DoesNotContain(log.Notes, CloseDeadlineMissed);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsFalse(connection.Aborted);
        CollectionAssert.Contains(log.Notes, CloseDeadlineMissed);
    }
}
