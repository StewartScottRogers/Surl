namespace Surl.Extended.Protocol.WebTransport;

/// <summary>The one-writer-at-a-time order of a session's CONNECT stream (ADR-0006 amendment 4, decision 5).</summary>
[TestClass]
public sealed class WebTransportConnectStreamWriterTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task WriteAsync_AWriteAlreadyBegun_IsFinishedBeforeTheNextBegins()
    {
        var writer = new WebTransportConnectStreamWriter();
        var room = new TaskCompletionSource();
        var order = new List<string>();
        var first = writer.WriteAsync(
            async _ =>
            {
                await room.Task;
                order.Add("first");
            },
            Token);
        var second = writer.WriteAsync(
            _ =>
            {
                order.Add("second");
                return Task.CompletedTask;
            },
            Token);
        Assert.IsFalse(second.IsCompleted);

        room.SetResult();
        await Task.WhenAll(first, second);

        CollectionAssert.AreEqual(new[] { "first", "second" }, order);
    }

    [TestMethod]
    public async Task WriteAsync_CallerStopsWaitingForABegunWrite_LeavesItRunningUncancelled()
    {
        var writer = new WebTransportConnectStreamWriter();
        using var caller = new CancellationTokenSource();
        var room = new TaskCompletionSource();
        var wasCancelled = new TaskCompletionSource<bool>();
        var write = writer.WriteAsync(
            async token =>
            {
                await room.Task;
                wasCancelled.SetResult(token.IsCancellationRequested);
            },
            caller.Token);

        await caller.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => write);
        room.SetResult();

        Assert.IsFalse(await wasCancelled.Task.WaitAsync(Token));
    }

    [TestMethod]
    public async Task WriteAsync_CallerCancelledWhileWaitingForItsTurn_NeverBeginsItsWrite()
    {
        var writer = new WebTransportConnectStreamWriter();
        using var caller = new CancellationTokenSource();
        var room = new TaskCompletionSource();
        var first = writer.WriteAsync(_ => room.Task, Token);
        var hasBegun = false;
        var second = writer.WriteAsync(
            _ =>
            {
                hasBegun = true;
                return Task.CompletedTask;
            },
            caller.Token);

        await caller.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => second);
        room.SetResult();
        await first;
        await writer.StopAsync();

        Assert.IsFalse(hasBegun);
    }

    [TestMethod]
    public async Task StopAsync_AWriteWaitingForRoom_CutsItOffAndLetsNoLaterWriteBegin()
    {
        var writer = new WebTransportConnectStreamWriter();
        var blocked = writer.WriteAsync(token => Task.Delay(Timeout.InfiniteTimeSpan, token), Token);

        await writer.StopAsync();
        await blocked;
        var hasBegun = false;
        await writer.WriteAsync(
            _ =>
            {
                hasBegun = true;
                return Task.CompletedTask;
            },
            Token);

        Assert.IsFalse(hasBegun);
    }
}
