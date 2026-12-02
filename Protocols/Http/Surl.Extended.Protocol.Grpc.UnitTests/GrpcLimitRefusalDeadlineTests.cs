using System.Net;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Grpc.GrpcHttp2TestFrames;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The <c>RESOURCE_EXHAUSTED</c> a size limit ends a call with (ADR-0116 decision 8) has one second on
/// the exchange's clock to be written, and given up on, the connection ends without an abort
/// (ADR-0006, section 5 and amendment 7). A status a fault rule chose has no write deadline.
/// </summary>
[TestClass]
public sealed class GrpcLimitRefusalDeadlineTests
{
    // The server's SETTINGS and its acknowledgement of the client's.
    private const int OpeningWrites = 2;

    private const string EchoPath = "/surl.test.Echo/Echo";
    private const string CollectPath = "/surl.test.Echo/Collect";

    private static readonly byte[] Hi = [0x0A, 0x02, 0x68, 0x69];
    private static readonly TimeSpan JustBeforeTheDeadline = TimeSpan.FromMilliseconds(999);

    private readonly ManuallyAdvancedTimeProvider clock = new();
    private readonly RecordingExchangeLog log = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public Task ServeStreamAsync_MessagePastTheMessageLimitNeverWritten_EndsTheExchangeAfterOneSecondWithoutAbort() =>
        AssertTheRefusalIsGivenUpOnAfterOneSecondAsync(
            ExchangeLimits.Default with { MaxMessageBytes = 3 },
            EchoPath,
            Message(Hi),
            "message larger than the limit");

    [TestMethod]
    public Task ServeStreamAsync_CallPastTheUploadLimitNeverWritten_EndsTheExchangeAfterOneSecondWithoutAbort() =>
        AssertTheRefusalIsGivenUpOnAfterOneSecondAsync(
            ExchangeLimits.Default with { MaxUploadBytes = 6 },
            CollectPath,
            [.. Message(Hi), .. Message(Hi)],
            "call larger than the limit");

    [TestMethod]
    public Task ServeStreamAsync_ReplyPastTheMessageLimitNeverWritten_EndsTheExchangeAfterOneSecondWithoutAbort() =>
        AssertTheRefusalIsGivenUpOnAfterOneSecondAsync(
            ExchangeLimits.Default with { MaxMessageBytes = 4 },
            CollectPath,
            [.. Message(Hi), .. Message(Hi), .. Message(Hi)],
            "reply larger than the limit");

    [TestMethod]
    public async Task ServeStreamAsync_ResourceExhaustedAFaultRuleChoseNeverWritten_HasNoWriteDeadline()
    {
        // The rule's reply is the message limit's own code and text.
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Scheme = "grpc", Command = "Echo", Reply = "8 message larger than the limit" });
        var client = new GrpcHttp2TestFrames();
        var connection = new StalledWriteConnection(
            [.. Start, .. client.Call(1, EchoPath, endStream: true)], OpeningWrites, peerHalfClosesWhenExhausted: false);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = Context() with { CancellationToken = shutdown.Token, ShutdownToken = shutdown.Token, Faults = plan };
        var serving = Serve(connection, context, context);
        var refusalToken = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        Assert.AreEqual(0, clock.PendingTimerCount);
        clock.Advance(TimeSpan.FromHours(1));
        Assert.IsFalse(serving.IsCompleted);
        Assert.IsFalse(refusalToken.IsCancellationRequested);

        await shutdown.CancelAsync();
        while (!serving.IsCompleted)
        {
            // The farewell GOAWAY stalls too, until its own deadline.
            clock.Advance(Http2ConnectionServer.FarewellWriteDeadline);
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestContext.CancellationToken);
        }

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.IsFalse(log.Notes.Any(note => note.Contains("of gRPC call", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeStreamAsync_SecondCallOpenWhenTheConnectionIsAbandonedForALimitRefusal_LogsItCancelledByTheServer()
    {
        var client = new GrpcHttp2TestFrames();
        var connection = new StalledWriteConnection(
            [.. Start, .. client.Call(1, CollectPath, endStream: false), .. client.Call(3, EchoPath, endStream: false), .. Data(3, Message(Hi), endStream: true)],
            OpeningWrites + 1,
            peerHalfClosesWhenExhausted: false);
        var serving = Serve(connection, Context(), Context() with { Limits = ExchangeLimits.Default with { MaxMessageBytes = 3 } });
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        clock.Advance(Http2ConnectionServer.FarewellWriteDeadline);
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.Contains($"gRPC call {CollectPath} CANCELLED by the server ending the connection.", log.Notes);
        Assert.IsFalse(log.Notes.Any(note => note.Contains("by the client", StringComparison.Ordinal)));
    }

    // The client stays connected and reads nothing after the server's opening writes and the
    // connection's WINDOW_UPDATE for its DATA, so the refusal's own write is the first to stall.
    private async Task AssertTheRefusalIsGivenUpOnAfterOneSecondAsync(ExchangeLimits limits, string path, byte[] messages, string statusMessage)
    {
        var client = new GrpcHttp2TestFrames();
        var connection = new StalledWriteConnection(
            [.. Start, .. client.Call(1, path, endStream: false), .. Data(1, messages, endStream: true)],
            OpeningWrites + 1,
            peerHalfClosesWhenExhausted: false);
        var serving = Serve(connection, Context(), Context() with { Limits = limits });
        var refusalToken = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        clock.Advance(JustBeforeTheDeadline);
        Assert.IsFalse(serving.IsCompleted);
        Assert.IsFalse(refusalToken.IsCancellationRequested);

        clock.Advance(Http2ConnectionServer.FarewellWriteDeadline - JustBeforeTheDeadline);
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsTrue(refusalToken.IsCancellationRequested);
        Assert.IsEmpty(Response(connection.WrittenBytes, 1).Fields);
        Assert.IsFalse(connection.Aborted);
        Assert.Contains(
            $"Stream 1: the grpc-status 8 ({statusMessage}) of gRPC call {path} was not written within its 1-second write deadline; the connection is closed without it.",
            log.Notes);
    }

    // The connection's own limits stay the defaults; the call's limits are the handler's.
    private static Task Serve(StalledWriteConnection connection, ExchangeContext connectionContext, ExchangeContext callContext)
    {
        var handler = new GrpcStreamHandler([EchoService.Service], UnitTestHttpAuthenticationSession.ProceedingEveryRequest, callContext);

        return new Http2ConnectionServer(handler, connectionContext, connection).ServeAsync();
    }

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("grpc", "127.0.0.1", 80).WithBoundPort(80),
        new IPEndPoint(IPAddress.Loopback, 80),
        new IPEndPoint(IPAddress.Loopback, 50000),
        log,
        clock,
        TestContext.CancellationToken);
}
