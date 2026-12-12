using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--named-pipe</c> composed (ADR-0217, decisions 3 and 7), over <see cref="FakeListenerFactory"/> so no pipe is bound
/// and the tests pass on every platform: the listener is asked for the pipe, and the status line and the bound listen
/// URLs say what ADR-0217 says.
/// </summary>
[TestClass]
public sealed class ComposedServingNamedPipeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_NamedPipe_BindsTheListenUrlOnThePipeAndNamesItOnTheStatusLine()
    {
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--named-pipe", "surl-test", "http://localhost/"), new StartTestSeams().Seams, TestContext.CancellationToken);
        await using var serving = start.Serving ?? throw new AssertFailedException($"The start was refused: {string.Join(" ", start.Failure!.Lines)}");

        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, bound.SetResult), stop.Token);
        var boundListenUrls = await bound.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        var outcome = await serve;

        Assert.AreEqual(SurlExitCode.Ok, outcome.ExitCode);
        var boundListenUrl = boundListenUrls.Single();
        Assert.AreEqual(new NamedPipeAddress("surl-test"), boundListenUrl.NamedPipe);
        Assert.AreEqual("http://localhost:80/", ListenerStatusLine.FormatBoundListenUrl(boundListenUrl));
        StringAssert.Contains(log.ToString(), "Listening on http://localhost:80/ over npipe:////./pipe/surl-test");
    }

    [TestMethod]
    public async Task ServeAsync_NamedPipeThePlatformRefuses_ReportsTheBindFailureAndNeverCallsAllListenersBound()
    {
        var listenUrl = new ListenUrl("http", "localhost", 80) { NamedPipe = new NamedPipeAddress("surl-test") };
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            BindFailure = new ListenerBindException(listenUrl, null, ListenerBindFailure.NamedPipeUnsupported, null),
        });
        using var log = new StringWriter();
        var boundCalls = 0;
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--named-pipe", "surl-test", "http://localhost/"), seams.Seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;

        var outcome = await serving.ServeAsync(StartTestSeams.Outputs(log, _ => boundCalls++), TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.BindFailed, outcome.ExitCode);
        CollectionAssert.AreEqual(new[] { "(45) Windows named pipes exist only on Windows" }, outcome.Failure!.Lines.ToArray());
        Assert.AreEqual(0, boundCalls);
    }
}

