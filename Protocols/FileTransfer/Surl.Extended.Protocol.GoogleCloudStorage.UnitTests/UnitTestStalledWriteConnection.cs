using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>
/// An <see cref="IConnection"/> whose client sends one request and then reads nothing: every write
/// waits until it is cancelled, as on a peer whose receive window is full.
/// </summary>
/// <param name="request">The request the client sends.</param>
internal sealed class UnitTestStalledWriteConnection(string request) : IConnection
{
    private readonly byte[] requestBytes = Encoding.Latin1.GetBytes(request);
    private readonly TaskCompletionSource firstWriteStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int requestBytesRead;

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 4443);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 50000);

    public TlsSession? TlsSession => null;

    /// <summary>
    /// Completes when the server starts its first write.
    /// </summary>
    public Task FirstWriteStarted => firstWriteStarted.Task;

    public bool WritesCompleted { get; private set; }

    public bool Aborted { get; private set; }

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var count = Math.Min(requestBytes.Length - requestBytesRead, buffer.Length);
        requestBytes.AsMemory(requestBytesRead, count).CopyTo(buffer);
        requestBytesRead += count;

        return ValueTask.FromResult(count);
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        firstWriteStarted.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        WritesCompleted = true;

        return ValueTask.CompletedTask;
    }

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("This connection never upgrades.");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
