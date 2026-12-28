using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// Recipe: in-process test code watches and steers a running <see cref="SurlServer"/> with hooks (BL-3067, FR-063):
/// an event callback and a response override, the pinned upstream curl playing the code under test. Inconclusive where
/// no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class StandInHookRecipeTests
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task OnEvent_ForACurlTransfer_RunsTheCallbackWithTheExchange()
    {
        // Arrange: a callback for the exchanges that start.
        await using var server = await StartAsync();
        var started = new TaskCompletionSource<SurlEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = server.OnEvent(
            new SurlEventQuery { Kind = SurlEventKind.ExchangeStarted },
            (surlEvent, _) =>
            {
                started.TrySetResult(surlEvent);
                return ValueTask.CompletedTask;
            });

        // Act: the code under test fetches.
        var result = await FetchAsync(server);
        var seen = await started.Task.WaitAsync(WaitLimit, TestContext.CancellationToken);

        // Assert: the callback was told of the exchange curl made.
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("http", ((ExchangeStartedEvent)seen).Scheme);
    }

    [TestMethod]
    public async Task AddOverride_ChoosingAProtocolError_MakesCurlFailUntilItIsRemoved()
    {
        // Arrange: an override that answers 503.
        await using var server = await StartAsync();
        var overrideId = server.Faults.AddOverride(
            new SurlFaultScope { Scheme = "http" }, (_, _) => ValueTask.FromResult<SurlFault?>(SurlFault.ProtocolError("503")));

        // Act: the code under test fetches with the override in place and after it is gone.
        var overridden = await FetchAsync(server);
        server.Faults.Remove(overrideId);
        var after = await FetchAsync(server);

        // Assert: curl exits 22 (HTTP error with --fail) on the chosen status, then 0.
        Assert.AreEqual(22, overridden.ExitCode, overridden.StandardError);
        StringAssert.Contains(overridden.StandardError, "503");
        Assert.AreEqual(0, after.ExitCode, after.StandardError);
    }

    [TestMethod]
    public async Task AddOverride_ThatThrows_IsPublishedAndIgnored()
    {
        // Arrange: an override that throws.
        await using var server = await StartAsync();
        server.Faults.AddOverride(
            new SurlFaultScope { Scheme = "http" }, (_, _) => throw new InvalidOperationException("broken override"));

        // Act and assert: curl is served as if there were none, and the failure is on the stream.
        await AssertServedAndHookFailureAsync(server, HookFailure.Threw);
    }

    [TestMethod]
    public async Task AddOverride_PastTheTimeLimit_IsPublishedAndIgnored()
    {
        // Arrange: an override that never decides, under a short time limit.
        await using var server = await StartAsync(TimeSpan.FromMilliseconds(200));
        server.Faults.AddOverride(
            new SurlFaultScope { Scheme = "http" },
            async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return SurlFault.ProtocolError("503");
            });

        // Act and assert.
        await AssertServedAndHookFailureAsync(server, HookFailure.TimedOut);
    }

    [TestMethod]
    public async Task OnEvent_ACallbackThatThrows_IsPublishedAndCurlIsServed()
    {
        // Arrange: a callback that throws.
        await using var server = await StartAsync();
        using var registration = server.OnEvent(
            new SurlEventQuery { Kind = SurlEventKind.ExchangeStarted },
            (_, _) => throw new InvalidOperationException("broken callback"));

        // Act and assert.
        await AssertServedAndHookFailureAsync(server, HookFailure.Threw);
    }

    private async Task AssertServedAndHookFailureAsync(SurlServer server, HookFailure failure)
    {
        var result = await FetchAsync(server);
        var failed = await server.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.HookFailed }, WaitLimit, TestContext.CancellationToken);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual(failure, ((HookFailedEvent)failed).Failure);
    }

    private Task<UpstreamCurlRunResult> FetchAsync(SurlServer server)
    {
        var url = server.BoundUrls.Single();
        return PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "--fail", "-m", "30", $"http://{url.Host}:{url.Port}/hello.txt");
    }

    private Task<SurlServer> StartAsync(TimeSpan? hookTimeLimit = null)
    {
        var options = new SurlServerOptions { RecordExchanges = true };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.Files["hello.txt"] = "hello\n"u8.ToArray();
        options.HookTimeLimit = hookTimeLimit ?? options.HookTimeLimit;
        return SurlServer.StartAsync(options, TestContext.CancellationToken);
    }
}
