using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// The one refusal that closes a connection with bytes, a login past 16384 bytes, is given one second to be written
/// (ADR-0006 section 5; NFR-017).
/// </summary>
[TestClass]
public sealed class MemcachedLimitRefusalDeadlineTests
{
    private const string TooLongLogin = "set auth 0 0 16385\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task LoginRefusalNeverTaken_EndsAfterOneSecondWithoutAborting()
    {
        var server = new MemcachedTestServer(anonymous: false);
        var connection = new NeverReadingConnection(TooLongLogin);

        var serving = server.Server.ServeAsync(connection, server.Context(TestContext.CancellationToken));
        await connection.WriteStarted.WaitAsync(TestContext.CancellationToken);
        server.Clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.IsFalse(serving.IsCompleted);
        server.Clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.IsFalse(connection.Aborted);
        StringAssert.Contains(server.Log.Notes.Single(), "not written within the one-second write deadline");
    }

    [TestMethod]
    public async Task LoginRefusalNeverTaken_ShutdownCancelsTheExchange()
    {
        var server = new MemcachedTestServer(anonymous: false);
        var connection = new NeverReadingConnection(TooLongLogin);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var serving = server.Server.ServeAsync(
            connection, server.Context(shutdown.Token) with { ShutdownToken = shutdown.Token });
        await connection.WriteStarted.WaitAsync(TestContext.CancellationToken);
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
    }

    // Sends one line, then takes no byte of what is written back.
    private sealed class NeverReadingConnection(string inbound) : IConnection
    {
        private readonly TaskCompletionSource writeStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool sent;

        public Task WriteStarted => writeStarted.Task;

        public bool Aborted { get; private set; }

        public TlsSession? TlsSession => null;

        public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 11211);

        public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 50000);

        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            var length = sent ? 0 : Encoding.ASCII.GetBytes(inbound, buffer.Span);
            sent = true;
            return ValueTask.FromResult(length);
        }

        public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
        {
            writeStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Abort() => Aborted = true;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
