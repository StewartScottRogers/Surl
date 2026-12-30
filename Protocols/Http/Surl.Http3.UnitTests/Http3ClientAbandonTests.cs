using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Http3;

/// <summary>
/// <see cref="Http3RequestStream.UntilClientAbandonsAsync{T}"/>: work that neither reads nor writes its stream ends
/// when the client resets or stops that stream (RFC 9000 sections 3.1 and 3.5), and no other token does.
/// </summary>
[TestClass]
public sealed class Http3ClientAbandonTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    [DataRow(false, DisplayName = "RESET_STREAM")]
    [DataRow(true, DisplayName = "STOP_SENDING")]
    public async Task ClientAbandonsTheStream_CancelsTheHoldAndNotTheHandlersToken(bool stopsSending)
    {
        using var client = new Http3TestQuicClient();
        var holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource<(bool HoldCancelled, bool HandlerCancelled)>(TaskCreationOptions.RunContinuationsAsynchronously);
        await StartAsync(client, async (stream, token) =>
        {
            var holdCancelled = await stream.UntilClientAbandonsAsync(
                async hold =>
                {
                    holding.SetResult();
                    try
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, hold);
                        return false;
                    }
                    catch (OperationCanceledException)
                    {
                        return true;
                    }
                },
                token);
            ended.SetResult((holdCancelled, token.IsCancellationRequested));
        });
        client.Send(0, client.Request("GET", "/"), fin: true);
        await holding.Task.WaitAsync(Patience, Token);

        if (stopsSending)
        {
            client.StopSending(0);
        }
        else
        {
            client.Reset(0);
        }

        var (cancelled, handlerCancelled) = await ended.Task.WaitAsync(Patience, Token);
        Assert.IsTrue(cancelled);
        Assert.IsFalse(handlerCancelled);
    }

    [TestMethod]
    public async Task HoldThatEndsFirst_AnswersItsResultAndLeavesTheStreamUsable()
    {
        using var client = new Http3TestQuicClient();
        await StartAsync(client, async (stream, token) =>
        {
            var status = await stream.UntilClientAbandonsAsync(_ => Task.FromResult("204"), token);
            await stream.WriteHeadersAsync([new(":status", status)], endStream: true, token);
        });

        client.Send(0, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        Assert.AreEqual("204", client.Response(0).Status);
    }

    [TestMethod]
    public async Task HandlersTokenCancelled_CancelsTheHold()
    {
        using var client = new Http3TestQuicClient();
        using var cutOff = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await StartAsync(client, async (stream, _) =>
        {
            await cutOff.CancelAsync();
            ended.SetResult(await stream.UntilClientAbandonsAsync(hold => Task.FromResult(hold.IsCancellationRequested), cutOff.Token));
        });

        client.Send(0, client.Request("GET", "/"), fin: true);

        Assert.IsTrue(await ended.Task.WaitAsync(Patience, Token));
    }

    [TestMethod]
    public async Task HoldThatOutlastsItsCancellation_IsStillAwaited()
    {
        using var client = new Http3TestQuicClient();
        var holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await StartAsync(client, async (stream, token) => ended.SetResult(await stream.UntilClientAbandonsAsync(
            async hold =>
            {
                await using var registration = hold.Register(() => cancelled.TrySetResult());
                holding.SetResult();
                return await release.Task;
            },
            token)));
        client.Send(0, client.Request("GET", "/"), fin: true);
        await holding.Task.WaitAsync(Patience, Token);

        client.Reset(0);
        await cancelled.Task.WaitAsync(Patience, Token);
        Assert.IsFalse(ended.Task.IsCompleted);
        release.SetResult("done");

        Assert.AreEqual("done", await ended.Task.WaitAsync(Patience, Token));
    }

    [TestMethod]
    public async Task HoldThatThrows_ThrowsItToTheHandler()
    {
        using var client = new Http3TestQuicClient();
        var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await StartAsync(client, async (stream, token) =>
        {
            try
            {
                await stream.UntilClientAbandonsAsync<bool>(_ => throw new IOException("the hold failed"), token);
                ended.SetResult("nothing thrown");
            }
            catch (IOException thrown)
            {
                ended.SetResult(thrown.Message);
            }
        });

        client.Send(0, client.Request("GET", "/"), fin: true);

        Assert.AreEqual("the hold failed", await ended.Task.WaitAsync(Patience, Token));
    }

    [TestMethod]
    public async Task NoHold_ThrowsArgumentNull()
    {
        using var client = new Http3TestQuicClient();
        var ended = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await StartAsync(client, async (stream, token) =>
        {
            try
            {
                await stream.UntilClientAbandonsAsync<bool>(null!, token);
                ended.SetResult(null);
            }
            catch (ArgumentNullException thrown)
            {
                ended.SetResult(thrown);
            }
        });

        client.Send(0, client.Request("GET", "/"), fin: true);

        Assert.IsNotNull(await ended.Task.WaitAsync(Patience, Token));
    }

    private async Task StartAsync(Http3TestQuicClient client, Func<Http3RequestStream, CancellationToken, Task> script)
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 9, 28, 12, 0, 0, TimeSpan.Zero));
        var context = new ExchangeContext(
            1,
            new ListenUrl("https", "127.0.0.1", 18050).WithBoundPort(18050),
            new IPEndPoint(IPAddress.Loopback, 18050),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            time,
            CancellationToken.None);
        _ = client.Serve(new Http3ConnectionServer(new UnitTestRequestStreamHandler(script), new Http3ServerOptions(), context), time, Token);
        await client.OpenAsync(Token);
    }
}
