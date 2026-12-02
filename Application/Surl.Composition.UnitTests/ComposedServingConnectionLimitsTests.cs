using System.Net;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <see cref="ComposedServing"/> hands the command line's connection limits (NFR-008 to NFR-011) to the one
/// serving engine every listener shares, so an embedded instance obeys the limits a test configures. Each test
/// uses values far from the defaults (1024, 100, 120 s, 3600 s), over <see cref="FakeListenerFactory"/> and a
/// <see cref="ManualTimeProvider"/>, with no network.
/// </summary>
[TestClass]
public sealed class ComposedServingConnectionLimitsTests
{
    private const string FirstListenUrl = "http://127.0.0.1:8081";
    private const string SecondListenUrl = "http://127.0.0.1:8082";
    private static readonly byte[] GetRequest = "GET / HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n"u8.ToArray();
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(30000)]
    public async Task ServeAsync_MaxConnectionsOne_RefusesAConnectionOnTheOtherListenUrl()
    {
        var time = new ManualTimeProvider();
        var (serving, factory) = await StartAsync(
            time, "--max-connections", "1", "--idle-timeout", "0", "--max-time", "0", "--head-timeout", "0", FirstListenUrl, SecondListenUrl);
        await using var running = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        var held = new FakeConnection([], new IPEndPoint(IPAddress.Parse("192.0.2.1"), 50000), holdsOpen: true);
        var refused = new FakeConnection(GetRequest, new IPEndPoint(IPAddress.Parse("192.0.2.2"), 50000), holdsOpen: true);

        await factory.ConnectionsFor(FirstListenUrl).WriteAsync(held, TestContext.CancellationToken);
        await held.ReadStarted.Task.WaitAsync(TestContext.CancellationToken);
        await factory.ConnectionsFor(SecondListenUrl).WriteAsync(refused, TestContext.CancellationToken);
        await AdvanceUntilDisposedAsync(time, refused);

        Assert.IsNotEmpty(refused.WrittenBytes);
        Assert.IsEmpty(held.WrittenBytes);
        Assert.IsFalse(held.Disposed.Task.IsCompleted);
        await stop.CancelAsync();
        await StopAsync(time, serve);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ServeAsync_MaxConnectionsPerAddressOne_RefusesASecondConnectionFromOneAddressAndAdmitsAnother()
    {
        var time = new ManualTimeProvider();
        var (serving, factory) = await StartAsync(
            time, "--max-connections-per-address", "1", "--idle-timeout", "0", "--max-time", "0", "--head-timeout", "0", FirstListenUrl, SecondListenUrl);
        await using var running = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        var held = new FakeConnection([], new IPEndPoint(IPAddress.Parse("192.0.2.1"), 50000), holdsOpen: true);
        var sameAddress = new FakeConnection(GetRequest, new IPEndPoint(IPAddress.Parse("192.0.2.1"), 50001), holdsOpen: true);
        var otherAddress = new FakeConnection([], new IPEndPoint(IPAddress.Parse("192.0.2.2"), 50000), holdsOpen: true);

        await factory.ConnectionsFor(FirstListenUrl).WriteAsync(held, TestContext.CancellationToken);
        await held.ReadStarted.Task.WaitAsync(TestContext.CancellationToken);
        await factory.ConnectionsFor(SecondListenUrl).WriteAsync(sameAddress, TestContext.CancellationToken);
        await AdvanceUntilDisposedAsync(time, sameAddress);
        await factory.ConnectionsFor(SecondListenUrl).WriteAsync(otherAddress, TestContext.CancellationToken);
        await otherAddress.ReadStarted.Task.WaitAsync(TestContext.CancellationToken);

        Assert.IsNotEmpty(sameAddress.WrittenBytes);
        Assert.IsEmpty(held.WrittenBytes);
        Assert.IsEmpty(otherAddress.WrittenBytes);
        Assert.IsFalse(held.Disposed.Task.IsCompleted);
        Assert.IsFalse(otherAddress.Disposed.Task.IsCompleted);
        await stop.CancelAsync();
        await StopAsync(time, serve);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ServeAsync_IdleTimeoutSevenSeconds_EndsASilentConnectionAtSevenSecondsAndNotBefore()
    {
        var time = new ManualTimeProvider();
        var (serving, factory) = await StartAsync(time, "--idle-timeout", "7", "--max-time", "0", FirstListenUrl);
        await using var running = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        var silent = new FakeConnection([], new IPEndPoint(IPAddress.Parse("192.0.2.1"), 50000), holdsOpen: true);
        await factory.ConnectionsFor(FirstListenUrl).WriteAsync(silent, TestContext.CancellationToken);
        await silent.ReadStarted.Task.WaitAsync(TestContext.CancellationToken);

        time.Advance(TimeSpan.FromSeconds(7) - Tick);

        Assert.IsFalse(silent.Disposed.Task.IsCompleted);

        time.Advance(Tick);
        await silent.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await StopAsync(time, serve);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ServeAsync_MaxTimeElevenSecondsWithNoIdleTimeout_EndsAConnectionAtElevenSecondsAndNotBefore()
    {
        var time = new ManualTimeProvider();
        var (serving, factory) = await StartAsync(time, "--idle-timeout", "0", "--max-time", "11", FirstListenUrl);
        await using var running = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        var silent = new FakeConnection([], new IPEndPoint(IPAddress.Parse("192.0.2.1"), 50000), holdsOpen: true);
        await factory.ConnectionsFor(FirstListenUrl).WriteAsync(silent, TestContext.CancellationToken);
        await silent.ReadStarted.Task.WaitAsync(TestContext.CancellationToken);

        time.Advance(TimeSpan.FromSeconds(11) - Tick);

        Assert.IsFalse(silent.Disposed.Task.IsCompleted);

        time.Advance(Tick);
        await silent.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await StopAsync(time, serve);
    }

    private async Task<(ComposedServing Serving, FakeListenerFactory Factory)> StartAsync(
        ManualTimeProvider time, params string[] arguments)
    {
        var factory = new FakeListenerFactory();
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse(["--allow-anonymous", .. arguments]),
            new StartTestSeams(factory).Seams with { TimeProvider = time },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        return (start.Serving!, factory);
    }

    // The engine writes a refusal once its settle delay has passed on the injected clock, and arms that delay a
    // moment after it accepts, so advance in settle-delay steps until the refused connection is closed.
    private async Task AdvanceUntilDisposedAsync(ManualTimeProvider time, FakeConnection refused)
    {
        while (!refused.Disposed.Task.IsCompleted)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            time.Advance(ConnectionLimits.DefaultRefusalSettleDelay);
            await Task.Yield();
        }
    }

    // Shutdown waits out a grace period on the injected clock, so advance it until the serve has ended.
    private static async Task StopAsync(ManualTimeProvider time, Task serve)
    {
        while (!serve.IsCompleted)
        {
            time.Advance(ServingEngine.DefaultShutdownGracePeriod);
            await Task.Yield();
        }

        await serve;
    }
}
