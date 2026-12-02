using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Kafka.UnitTests.KafkaRecordBatches;
using static Surl.Extended.Protocol.Kafka.UnitTests.KafkaTestExchanges;

namespace Surl.Extended.Protocol.Kafka.UnitTests;

/// <summary>
/// The Produce answer that refuses a record or batch for passing a limit (error 10) has one second on the
/// exchange's clock to be written, and given up on, the connection ends without an abort (ADR-0006,
/// section 5 and amendment 7). A request size past the limit writes nothing; an answer for no limit has no deadline.
/// </summary>
[TestClass]
public sealed class KafkaLimitRefusalDeadlineTests
{
    private static readonly TimeSpan JustBeforeTheDeadline = TimeSpan.FromMilliseconds(999);

    private readonly ManualTimeProvider clock = new();
    private readonly RecordingExchangeLog log = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_RecordPastTheBusLimitNeverWritten_EndsTheExchangeAfterOneSecondWithoutAbort()
    {
        var bus = new Surl.MessageBus.MessageBus(clock, maxMessageBytes: 4);
        var connection = new UnitTestStalledWriteConnection(Produce(Batch([Record(0, "kkk"u8.ToArray(), "vv"u8.ToArray())])));

        await AssertGivenUpOnAfterOneSecondAsync(bus, ExchangeLimits.Default, connection);
    }

    [TestMethod]
    public async Task ServeAsync_BatchPastTheDecompressionBoundNeverWritten_EndsTheExchangeAfterOneSecondWithoutAbort()
    {
        var limits = new ExchangeLimits(TimeSpan.FromSeconds(30), maxRequestHeadBytes: 102400, maxLineBytes: 8192, maxMessageBytes: 200, maxUploadBytes: 104857600);
        var record = Record(0, new string('x', 801));
        var connection = new UnitTestStalledWriteConnection(Produce(CompressedBatch(1, 1, KafkaCompressedPayloads.Gzip(record))));

        await AssertGivenUpOnAfterOneSecondAsync(new Surl.MessageBus.MessageBus(clock), limits, connection);
    }

    [TestMethod]
    public async Task ServeAsync_RefusalStalledWhenTheServerShutsDown_IsNotNotedAsMissingItsDeadline()
    {
        var bus = new Surl.MessageBus.MessageBus(clock, maxMessageBytes: 4);
        var connection = new UnitTestStalledWriteConnection(Produce(Batch([Record(0, "kkk"u8.ToArray(), "vv"u8.ToArray())])));
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serving = Serve(bus, ExchangeLimits.Default, connection, shutdown.Token);
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken));
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_AnswerForNoLimitNeverWritten_HasNoWriteDeadline()
    {
        var bus = new Surl.MessageBus.MessageBus(clock);
        var connection = new UnitTestStalledWriteConnection(Produce(Batch([Record(0, "a")]), topic: "no way"));
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serving = Serve(bus, ExchangeLimits.Default, connection, shutdown.Token, shutdown.Token);
        var token = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        clock.Advance(TimeSpan.FromHours(1));

        Assert.IsFalse(serving.IsCompleted);
        Assert.IsFalse(token.IsCancellationRequested);
        await shutdown.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ServeAsync_RequestSizePastTheLimit_WritesNothingAndEndsTheExchangeAtOnce()
    {
        var connection = new UnitTestStalledWriteConnection(Int32(1000));
        var limits = ExchangeLimits.Default with { MaxMessageBytes = 100 };

        await Serve(new Surl.MessageBus.MessageBus(clock), limits, connection, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsFalse(connection.Stalled.IsCompleted);
        Assert.IsFalse(connection.Aborted);
    }

    // The client reads nothing, so the refusal's own write is the first to stall.
    private async Task AssertGivenUpOnAfterOneSecondAsync(Surl.MessageBus.MessageBus bus, ExchangeLimits limits, UnitTestStalledWriteConnection connection)
    {
        var serving = Serve(bus, limits, connection, CancellationToken.None);
        var refusalToken = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        clock.Advance(JustBeforeTheDeadline);
        Assert.IsFalse(serving.IsCompleted);
        Assert.IsFalse(refusalToken.IsCancellationRequested);

        clock.Advance(KafkaBrokerConnection.LimitRefusalWriteDeadline - JustBeforeTheDeadline);
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsTrue(refusalToken.IsCancellationRequested);
        Assert.IsFalse(connection.Aborted);
        Assert.Contains("A limit refusal was not written within the one-second write deadline; closed.", log.Notes);
    }

    private Task Serve(Surl.MessageBus.MessageBus bus, ExchangeLimits limits, UnitTestStalledWriteConnection connection, CancellationToken shutdown, CancellationToken? exchange = null)
    {
        var broker = new KafkaBroker(new UnitTestKafkaAuthenticationPolicy(true, "PLAIN"), [new KafkaProduceAnswerer(bus)]);
        var context = Context(exchange ?? TestContext.CancellationToken, log, timeProvider: clock) with { Limits = limits, ShutdownToken = shutdown };

        return broker.ServeAsync(connection, context);
    }

    // A Produce v3 request, acks -1, one topic with one partition.
    private static byte[] Produce(byte[] records, string topic = "orders") =>
        Request(KafkaApiKey.Produce, 3, [0xFF, 0xFF, .. Int16(-1), 0, 0, 0x75, 0x30, 0, 0, 0, 1, .. String(topic), 0, 0, 0, 1, .. Int32(0), .. Int32(records.Length), .. records]);
}
