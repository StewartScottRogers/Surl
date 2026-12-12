using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--vm-socket</c> composed (ADR-0218, decisions 2 and 8), over <see cref="FakeListenerFactory"/> so no VM socket is bound
/// and the tests pass on every platform: the bound listen URL carries the endpoint, and the status line says what ADR-0218 says.
/// </summary>
[TestClass]
public sealed class ComposedServingVmSocketTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_VmSocket_BindsTheListenUrlOnTheEndpointAndNamesItOnTheStatusLine()
    {
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--vm-socket", "vsock:local:5000", "http://localhost/"), new StartTestSeams().Seams, TestContext.CancellationToken);
        await using var serving = start.Serving ?? throw new AssertFailedException($"The start was refused: {string.Join(" ", start.Failure!.Lines)}");

        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, bound.SetResult), stop.Token);
        var boundListenUrls = await bound.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        var outcome = await serve;

        Assert.AreEqual(SurlExitCode.Ok, outcome.ExitCode);
        Assert.AreEqual(VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 5000), boundListenUrls.Single().VmSocket);
        StringAssert.Contains(log.ToString(), "Listening on http://localhost:80/ over vsock://local:5000");
    }
}
