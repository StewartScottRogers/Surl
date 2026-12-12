using System.IO.Pipes;
using System.Text;
using Surl.Composition;
using Surl.Composition.Stores;
using Surl.Protocol.Abstractions;

namespace Surl.Console;

/// <summary>
/// <c>--named-pipe</c> served end to end (ADR-0217, decisions 4, 5 and 7): <c>surl</c>'s own listener factory binds the
/// pipe on Windows and refuses it with exit 45 everywhere else.
/// </summary>
[TestClass]
public sealed class CommandLineRunnerNamedPipeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task RunAsync_NamedPipeOffWindows_ExitsWithBindFailedAndSaysWhy()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await NewRunner().RunAsync(["--named-pipe", "*", "http://localhost/"], output, error, TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.BindFailed, exitCode);
        Assert.Contains("surl: (45) Windows named pipes exist only on Windows", error.ToString());
        Assert.DoesNotContain("Listening on", output.ToString());
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task RunAsync_NamedPipeOnWindows_ServesHttpOverThePipeNamedOnTheStatusLine()
    {
        var name = "surl-test-" + Guid.NewGuid().ToString("N");
        var factory = new ListenerStartSignallingFactory(Program.CreateListenerFactory(null, TimeProvider.System));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var running = new CommandLineRunner(
                _ => factory, _ => true, _ => DataDirectoryLockOutcome.NoLock, TimeProvider.System,
                environmentVariables: FakeEnvironmentVariableReader.Empty)
            .RunAsync(["--named-pipe", name, "http://localhost/"], output, error, stop.Token);
        await factory.ConnectionListenerStarted.Task.WaitAsync(TestContext.CancellationToken);

        await using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await client.ConnectAsync(10_000, TestContext.CancellationToken);
            await client.WriteAsync("GET / HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n"u8.ToArray(), TestContext.CancellationToken);
            var head = new byte[9];
            await client.ReadExactlyAsync(head, TestContext.CancellationToken);
            Assert.AreEqual("HTTP/1.1 ", Encoding.ASCII.GetString(head));
        }

        await stop.CancelAsync();
        var exitCode = await running;

        Assert.AreEqual(SurlExitCode.Ok, exitCode, error.ToString());
        Assert.Contains($"Listening on http://localhost:80/ over npipe:////./pipe/{name}", output.ToString());
    }

    // surl's own listener factory, which also says when the connection listener has started.
    private sealed class ListenerStartSignallingFactory(IListenerFactory inner) : IListenerFactory
    {
        public TaskCompletionSource ConnectionListenerStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<IConnectionListener> StartConnectionListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken)
        {
            var listener = await inner.StartConnectionListenerAsync(listenUrl, cancellationToken);
            ConnectionListenerStarted.TrySetResult();
            return listener;
        }

        public ValueTask<IDatagramListener> StartDatagramListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken) =>
            inner.StartDatagramListenerAsync(listenUrl, cancellationToken);

        public ValueTask<SharedPortListeners> StartSharedPortListenersAsync(ListenUrl listenUrl, CancellationToken cancellationToken) =>
            inner.StartSharedPortListenersAsync(listenUrl, cancellationToken);
    }

    private static CommandLineRunner NewRunner() =>
        new(
            _ => Program.CreateListenerFactory(null, TimeProvider.System), _ => true, _ => DataDirectoryLockOutcome.NoLock,
            TimeProvider.System, environmentVariables: FakeEnvironmentVariableReader.Empty);
}
