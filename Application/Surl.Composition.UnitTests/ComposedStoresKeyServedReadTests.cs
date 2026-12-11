using System.Text;
using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A value a Redis client wrote through a started server is over the read bound when it is read back through
/// <see cref="ComposedStores"/> (ADR-0164 decision 9, BL-1218), over a fake listener.
/// </summary>
[TestClass]
public sealed class ComposedStoresKeyServedReadTests
{
    private const string ListenUrl = "redis://127.0.0.1:6379";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadKey_AValueOverTheReadBound_IsTooLarge()
    {
        var (running, factory) = await ComposeAsync();
        await using var _1 = running;
        var size = (int)ComposedStores.MaxReadBytes + 1;
        var request = $"*3\r\n$3\r\nSET\r\n$3\r\nbig\r\n${size}\r\n" + new string('x', size) + "\r\n*1\r\n$4\r\nQUIT\r\n";

        await ExchangeAsync(running, factory, request);
        var read = running.Stores.ReadKey(0, "big"u8.ToArray());

        Assert.AreEqual(ComposedReadOutcome.TooLarge, read.Outcome);
    }

    private async Task<(ComposedServing Serving, FakeListenerFactory Factory)> ComposeAsync()
    {
        var factory = new FakeListenerFactory();
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", ListenUrl], ["redis", "rediss"]).CommandLine!,
            new StartTestSeams(factory).Seams with { AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        return (start.Serving!, factory);
    }

    private async Task ExchangeAsync(ComposedServing serving, FakeListenerFactory factory, string request)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
        await factory.ConnectionsFor(ListenUrl).WriteAsync(connection, TestContext.CancellationToken);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;
    }
}
