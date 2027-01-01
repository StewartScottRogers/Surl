using System.Threading.Channels;
using Surl.Http3;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// ADR-0237: ShutdownGracePeriod is how long disposing a server waits for a client that keeps its connection open.
// No test asks that anything was quick, so a slow machine cannot fail one. The engine ends a grace period by the
// first of the server's clock and the system clock, so a test of what an ended exchange leaves behind picks a
// grace period no run can spend on the system clock, and runs it out on the server's clock.
public sealed partial class SurlServerTests
{
    // Unlike any other timer a server arms, so waiting for a timer this long waits for the shutdown grace.
    private static readonly TimeSpan UnspendableGrace = TimeSpan.FromMinutes(77);

    // Just under the default 5 s, since a timer may fire a few milliseconds early.
    private static readonly TimeSpan DefaultGraceLowerBound = TimeSpan.FromSeconds(4.5);

    [TestMethod]
    [DataRow("http", "GET /hello.txt HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n", "hello")]
    [DataRow("smtp", "EHLO test\r\n", "250 ")]
    public async Task DisposeAsync_ShutdownGraceOfZeroWithAnOpenConnection_CancelsItAndEndsItsLingeringClose(
        string scheme, string request, string answer)
    {
        var connection = new LiveFakeConnection();
        var (server, _) = await StartWithOpenConnectionAsync(scheme, connection, request, answer, TimeSpan.Zero);

        await server.DisposeAsync();

        await connection.Disposed;
        Assert.IsTrue(connection.LingeringCloseEnd.IsCancellationRequested);
        Assert.AreEqual(SurlExitCode.Ok, await server.StopAsync());
    }

    [TestMethod]
    [DataRow("http", "GET /hello.txt HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n", "hello")]
    [DataRow("smtp", "EHLO test\r\n", "250 ")]
    public async Task DisposeAsync_DefaultShutdownGraceWithAnOpenConnection_ArmsFiveSecondsOnTheServersClock(
        string scheme, string request, string answer)
    {
        var connection = new LiveFakeConnection();
        var (server, clock) = await StartWithOpenConnectionAsync(scheme, connection, request, answer, grace: null);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(Http3HangLimit);
        var stopping = server.DisposeAsync().AsTask();

        await clock.WaitForTimerAsync(TimeSpan.FromSeconds(5), patience.Token);
        clock.Advance(TimeSpan.FromSeconds(5));

        await stopping.WaitAsync(patience.Token);
        await connection.Disposed;
        Assert.AreEqual(SurlExitCode.Ok, await server.StopAsync());
    }

    [TestMethod]
    [DataRow("http", "GET /hello.txt HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n", "hello")]
    [DataRow("smtp", "EHLO test\r\n", "250 ")]
    public async Task DisposeAsync_ShutdownGraceRunOutWithAnOpenConnection_CancelsItAndLeavesItsLingeringClose(
        string scheme, string request, string answer)
    {
        var connection = new LiveFakeConnection();
        var (server, clock) = await StartWithOpenConnectionAsync(scheme, connection, request, answer, UnspendableGrace);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(Http3HangLimit);
        var stopping = server.DisposeAsync().AsTask();
        await clock.WaitForTimerAsync(UnspendableGrace, patience.Token);
        Assert.IsFalse(stopping.IsCompleted);

        clock.Advance(UnspendableGrace);

        await stopping.WaitAsync(patience.Token);
        await connection.Disposed;
        Assert.IsTrue(connection.LingeringCloseEnd.CanBeCanceled);
        Assert.IsFalse(connection.LingeringCloseEnd.IsCancellationRequested);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(null)]
    public async Task DisposeAsync_AnOpenHttp3Connection_SendsConnectionCloseAfterTheShutdownGrace(int? graceSeconds)
    {
        using var client = new Http3TestQuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var seams = new ApiTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var options = ApiTestSeams.Options("https://127.0.0.1:0");
        options.SelfSigned = true;
        options.AdditionalArguments.Add("--http3");
        options.Files["hello.txt"] = "hello"u8.ToArray();
        options.ShutdownGracePeriod = graceSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null;
        options.TimeProvider = new ManualTimeProvider();
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(Http3HangLimit);
        var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await client.OpenAsync(patience.Token);
        client.Send(0, client.Request("GET", "/hello.txt"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), patience.Token);
        var started = TimeProvider.System.GetTimestamp();

        await server.DisposeAsync();

        var elapsed = TimeProvider.System.GetElapsedTime(started);
        await client.UntilAsync(client.HasClosed, patience.Token);
        Assert.AreEqual((ulong)Http3ErrorCode.NoError, client.CloseCode);
        Assert.IsTrue(graceSeconds == 0 || elapsed >= DefaultGraceLowerBound, $"Stopped after {elapsed}.");
    }

    [TestMethod]
    public async Task DisposeAsync_ALongShutdownGrace_WaitsUntilTheClockHasRunItOut()
    {
        var connection = new LiveFakeConnection();
        var (server, clock) = await StartWithOpenConnectionAsync(
            "smtp", connection, "EHLO test\r\n", "250 ", TimeSpan.FromHours(1));
        var stopping = server.DisposeAsync().AsTask();

        clock.Advance(TimeSpan.FromMinutes(59));

        Assert.IsFalse(stopping.IsCompleted);
        while (!stopping.IsCompleted)
        {
            clock.Advance(TimeSpan.FromHours(1));
            await Task.WhenAny(stopping, Task.Delay(TimeSpan.FromMilliseconds(10), TestContext.CancellationToken));
        }

        await stopping;
    }

    private async Task<(SurlServer Server, ManualTimeProvider Clock)> StartWithOpenConnectionAsync(
        string scheme, LiveFakeConnection connection, string request, string answer, TimeSpan? grace)
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options($"{scheme}://127.0.0.1:0");
        options.Files["hello.txt"] = "hello"u8.ToArray();
        options.AllowAnonymous = true;
        options.ShutdownGracePeriod = grace;
        var clock = new ManualTimeProvider();
        options.TimeProvider = clock;
        var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        seams.ListenerFactory.Accept(connection);
        connection.Send(request);
        await connection.WaitForOutputAsync(answer, 0, Http3HangLimit, TestContext.CancellationToken);
        return (server, clock);
    }
}
