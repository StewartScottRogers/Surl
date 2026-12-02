using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// An <c>Accept</c>-stage delay on a listen URL that is TLS from the first byte, end to end: the
/// serving engine holds a <see cref="StreamConnection"/> while watching it for the client leaving,
/// then runs its handshake over the read that watch left waiting (ADR-0141, amendment 4). A real
/// <see cref="SslStream"/> client over an in-memory pipe, a manual clock, no socket.
/// </summary>
[TestClass]
public sealed class ServingEngineAcceptDelayTlsTests
{
    private const int DelayMilliseconds = 60000;

    private static readonly ListenUrl Https = new("https", "127.0.0.1", 443);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly byte[] Request = "GET / HTTP/1.1\r\n\r\n"u8.ToArray();
    private static readonly byte[] Response = "HTTP/1.1 200 OK\r\n\r\n"u8.ToArray();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(true, DisplayName = "The ClientHello arrives during the delay")]
    [DataRow(false, DisplayName = "The ClientHello arrives after the delay")]
    public async Task ServeAsync_AcceptDelayOnAnImplicitTlsListenUrl_CompletesTheHandshakeAndOneExchange(
        bool clientHelloArrivesDuringTheDelay)
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], new FixedTimeProvider(TestCertificates.Now));
        var (serverStream, clientStream) = InMemoryDuplexStream.CreatePair();
        var connection = new StreamConnection(
            serverStream, new IPEndPoint(IPAddress.Loopback, 443), new IPEndPoint(IPAddress.Loopback, 50000),
            new PipeTransportControl(serverStream), ServerTlsHandshake.ForListener(settings, Https));
        var listener = new OneListener(Https);
        var server = new OneExchangeServer(Request.Length, Response);
        var time = new ManualTimeProvider();
        var plan = new FaultPlan();
        plan.Add(new FaultRule("x", FaultKind.Delay) { DelayMilliseconds = DelayMilliseconds });
        var engine = new ServingEngine(
            listener, [server], new SilentLogFactory(), time, TimeSpan.Zero, ConnectionLimits.None,
            RefusingDataConnectionOpener.Instance, ExchangeLimits.Default, DiscardingSurlEventPublisher.Instance, plan);
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([Https], stop.Token);
        await using var client = new SslStream(clientStream, leaveInnerStreamOpen: true);

        listener.Connect(connection);
        // The hold's watch has started its read and found nothing sent.
        await Bounded(serverStream.ReadWaitingAsync(TestContext.CancellationToken));
        Task clientHandshake;
        if (clientHelloArrivesDuringTheDelay)
        {
            clientHandshake = client.AuthenticateAsClientAsync(ClientOptions(), TestContext.CancellationToken);
            // The watch has read the ClientHello ahead and waits on a second read.
            await Bounded(serverStream.ReadWaitingAsync(TestContext.CancellationToken));
            time.Advance(TimeSpan.FromMilliseconds(DelayMilliseconds));
        }
        else
        {
            time.Advance(TimeSpan.FromMilliseconds(DelayMilliseconds));
            clientHandshake = client.AuthenticateAsClientAsync(ClientOptions(), TestContext.CancellationToken);
        }

        await Bounded(clientHandshake);
        await client.WriteAsync(Request, TestContext.CancellationToken);
        var response = new byte[Response.Length];
        await Bounded(client.ReadExactlyAsync(response, TestContext.CancellationToken).AsTask());
        var request = await server.Received.WaitAsync(Patience, TestContext.CancellationToken);
        clientStream.CompleteWrites();
        await stop.CancelAsync();

        Assert.AreEqual(SurlExitCode.Ok, await serving.WaitAsync(Patience, TestContext.CancellationToken));
        CollectionAssert.AreEqual(Request, request);
        CollectionAssert.AreEqual(Response, response);
    }

    private static SslClientAuthenticationOptions ClientOptions() =>
        new()
        {
            TargetHost = "localhost",
            RemoteCertificateValidationCallback = (_, _, _, _) => true,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
        };

    private Task Bounded(Task task) => task.WaitAsync(Patience, TestContext.CancellationToken);

    /// <summary>A listener factory whose one connection listener hands out what the test connects.</summary>
    private sealed class OneListener(ListenUrl listenUrl) : IListenerFactory, IConnectionListener
    {
        private readonly Channel<IConnection> connections = Channel.CreateUnbounded<IConnection>();

        public ListenUrl ListenUrl => listenUrl;

        public IReadOnlyList<EndPoint> BoundEndPoints { get; } = [new IPEndPoint(IPAddress.Loopback, 443)];

        public void Connect(IConnection connection) => connections.Writer.TryWrite(connection);

        public ValueTask<IConnection> AcceptAsync(CancellationToken cancellationToken) =>
            connections.Reader.ReadAsync(cancellationToken);

        public ValueTask<IConnectionListener> StartConnectionListenerAsync(ListenUrl url, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IConnectionListener>(this);

        public ValueTask<IDatagramListener> StartDatagramListenerAsync(ListenUrl url, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>Reads one request of a known length and answers it with the given bytes.</summary>
    private sealed class OneExchangeServer(int requestLength, byte[] response) : IConnectionProtocolServer
    {
        private readonly TaskCompletionSource<byte[]> received = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<string> Schemes { get; } = ["https"];

        public Task<byte[]> Received => received.Task;

        public async Task ServeAsync(IConnection connection, ExchangeContext context)
        {
            var request = new byte[requestLength];
            var count = 0;
            int read;
            do
            {
                read = await connection.ReadAsync(request.AsMemory(count), context.CancellationToken);
                count += read;
            }
            while (read > 0 && count < requestLength);

            received.SetResult(request[..count]);
            await connection.WriteAsync(response, context.CancellationToken);
        }
    }

    private sealed class PipeTransportControl(InMemoryDuplexStream stream) : IConnectionTransportControl
    {
        public void ShutdownSend() => stream.CompleteWrites();

        public void ResetAndClose() => stream.Dispose();
    }

    private sealed class SilentLogFactory : IExchangeLogFactory, IExchangeLog
    {
        public IExchangeLog Create(long exchangeId, EndPoint remoteEndPoint) => this;

        public void NoteOutsideExchange(string text)
        {
        }

        public void BytesReceived(ReadOnlySpan<byte> bytes)
        {
        }

        public void BytesSent(ReadOnlySpan<byte> bytes)
        {
        }

        public void Note(string text)
        {
        }
    }
}
