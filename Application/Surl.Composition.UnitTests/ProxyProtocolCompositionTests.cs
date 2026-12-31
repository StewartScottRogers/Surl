using System.Net;
using System.Text;
using Surl.Core;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

// BL-3098: --haproxy-protocol composed (ADR-0239 decision 1). The header itself is read by Surl.Core's ServingEngine,
// tested in ServingEngineTests.ProxyProtocol.
[TestClass]
public sealed class ProxyProtocolCompositionTests
{
    private const string Warning =
        "surl: warning: --haproxy-protocol: the client address each connection claims in its PROXY protocol header is believed; let only your proxy reach these listeners";

    private static readonly byte[] HeaderThenGet = Encoding.ASCII.GetBytes(
        "PROXY TCP4 192.0.2.1 192.0.2.1 64601 18219\r\nGET /missing HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Serve_WithTheOption_ReadsTheHeaderAndTheExchangeIsTheClaimedClients()
    {
        var (started, written, log) = await ServeOneConnectionAsync("--haproxy-protocol", "http://127.0.0.1:0");

        Assert.AreEqual(IPEndPoint.Parse("192.0.2.1:64601"), started.Client);
        Assert.AreEqual(IPEndPoint.Parse("127.0.0.1:50000"), started.TransportClient);
        StringAssert.StartsWith(written, "HTTP/1.1 404 ");
        StringAssert.Contains(log, Warning);
    }

    [TestMethod]
    public async Task Serve_WithoutTheOption_ReadsNoHeaderAndWritesNoWarning()
    {
        var (started, written, log) = await ServeOneConnectionAsync("http://127.0.0.1:0");

        Assert.AreEqual(IPEndPoint.Parse("127.0.0.1:50000"), started.Client);
        Assert.IsNull(started.TransportClient);
        StringAssert.StartsWith(written, "HTTP/1.1 400 ");
        Assert.DoesNotContain("haproxy", log);
    }

    [TestMethod]
    public void WriteLooseningWarning_TheOptionFromInfoUp_WritesAdr0239sLine()
    {
        using var log = new StringWriter();

        ProxyProtocolComposition.WriteLooseningWarning(StartTestSeams.Parse("--haproxy-protocol", "http://127.0.0.1:0"), log);

        Assert.AreEqual(Warning + Environment.NewLine, log.ToString());
    }

    [TestMethod]
    public void WriteLooseningWarning_AQuietLevelOrNoOption_WritesNothing()
    {
        using var log = new StringWriter();

        ProxyProtocolComposition.WriteLooseningWarning(
            StartTestSeams.Parse("--haproxy-protocol", "--log-level", "error", "http://127.0.0.1:0"), log);
        ProxyProtocolComposition.WriteLooseningWarning(StartTestSeams.Parse("http://127.0.0.1:0"), log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    private async Task<(ExchangeStartedEvent Started, string Written, string Log)> ServeOneConnectionAsync(params string[] arguments)
    {
        var connection = new InMemoryConnection([HeaderThenGet]);
        var seams = new StartTestSeams().Seams with { CreateListenerFactory = _ => new OneConnectionListenerFactory(connection) };
        var start = await SurlServerComposition.ComposeAsync(StartTestSeams.Parse(arguments), seams, TestContext.CancellationToken);
        await using var serving = start.Serving ?? throw new AssertFailedException(string.Join(' ', start.Failure!.Lines));
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        stop.CancelAfter(TimeSpan.FromSeconds(30));

        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Synchronized(log)), stop.Token);
        ExchangeStartedEvent? started = null;
        await foreach (var surlEvent in subscription.ReadAllAsync(stop.Token))
        {
            started ??= surlEvent as ExchangeStartedEvent;
            if (surlEvent is ExchangeEndedEvent)
            {
                break;
            }
        }

        stop.Cancel();
        await serve;

        return (started!, Encoding.ASCII.GetString(connection.WrittenBytes), log.ToString());
    }

    // Binds nothing: its one listener hands out the connection once, then waits until cancelled.
    private sealed class OneConnectionListenerFactory(IConnection connection) : IListenerFactory
    {
        public ValueTask<IConnectionListener> StartConnectionListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IConnectionListener>(new OneConnectionListener(listenUrl.WithBoundPort(80), connection));

        public ValueTask<IDatagramListener> StartDatagramListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken) =>
            throw new NotSupportedException("These tests serve no datagrams.");
    }

    private sealed class OneConnectionListener(ListenUrl listenUrl, IConnection connection) : IConnectionListener
    {
        private IConnection? waiting = connection;

        public ListenUrl ListenUrl { get; } = listenUrl;

        public IReadOnlyList<EndPoint> BoundEndPoints { get; } = [new IPEndPoint(IPAddress.Loopback, 80)];

        public async ValueTask<IConnection> AcceptAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref waiting, null) is { } first)
            {
                return first;
            }

            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new OperationCanceledException(cancellationToken);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
