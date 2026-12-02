using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A connection that delivers <paramref name="request"/>, as much as each read's buffer holds, and
/// then the end of the stream, keeps what the server writes in <see cref="WrittenBytes"/>, records
/// whether it was aborted, can instead hold open after the request (<c>holdsOpen</c>), and completes <see cref="Disposed"/> once the engine is done with it.
/// </summary>
/// <param name="request">The bytes the client sends before closing its side.</param>
internal sealed class FakeConnection(byte[] request, IPEndPoint? remoteEndPoint = null, bool holdsOpen = false) : IConnection
{
    private readonly MemoryStream written = new();
    private int delivered;

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, FakeListenerFactory.BoundPort);

    public EndPoint RemoteEndPoint { get; } = remoteEndPoint ?? new IPEndPoint(IPAddress.Loopback, 50000);

    /// <summary>Null until a TLS handshake completed: the connection is plaintext.</summary>
    public TlsSession? TlsSession { get; private set; }

    /// <summary>Every byte the server wrote, in order.</summary>
    public byte[] WrittenBytes
    {
        get
        {
            lock (written)
            {
                return written.ToArray();
            }
        }
    }

    /// <summary>Whether the engine aborted the connection.</summary>
    public bool Aborted { get; private set; }

    /// <summary>Completes when the engine disposes the connection: its exchange has ended.</summary>
    public TaskCompletionSource Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes at the first read: a server admitted the connection and is reading from it.</summary>
    public TaskCompletionSource ReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        ReadStarted.TrySetResult();

        // A connection held open sends nothing and never closes, so a read waits until the exchange is cancelled.
        if (holdsOpen && delivered == request.Length)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        var count = Math.Min(buffer.Length, request.Length - delivered);
        request.AsSpan(delivered, count).CopyTo(buffer.Span);
        delivered += count;
        return count;
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        lock (written)
        {
            written.Write(bytes.Span);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken)
    {
        TlsSession = InMemoryConnection.DefaultUpgradeTlsSession;
        return ValueTask.FromResult(TlsSession);
    }

    public ValueTask DisposeAsync()
    {
        Disposed.TrySetResult();
        return ValueTask.CompletedTask;
    }
}
