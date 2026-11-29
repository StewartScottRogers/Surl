using System.Net;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SocketIo;

/// <summary>
/// An <see cref="IConnection"/> a test feeds while the server runs - unlike
/// <see cref="InMemoryConnection"/>, whose script is fixed up front - so a session can be driven
/// message by message. It records every byte written, lets a test wait for them, and can hold the
/// server's writes back to stand in for a client that reads slowly.
/// </summary>
internal sealed class UnitTestDuplexConnection(TlsSession? tlsSession = null) : IConnection
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private readonly Channel<object> inbound = Channel.CreateUnbounded<object>();
    private readonly Lock gate = new();
    private readonly MemoryStream written = new();
    private TaskCompletionSource writtenChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource writesReleased = CompletedSource();
    private readonly TaskCompletionSource writeHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task writeCompletion = Task.CompletedTask;
    private Task cancelledWritesUnwound = Task.CompletedTask;
    private int pendingWrites;
    private ReadOnlyMemory<byte> current;
    private volatile bool writesFail;

    public TlsSession? TlsSession { get; } = tlsSession;

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 5000);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 50000);

    public bool WritesCompleted { get; private set; }

    /// <summary>Whether the server aborted the connection.</summary>
    public bool IsAborted { get; private set; }

    /// <summary>Whether the server ever began a write while an earlier one was still pending.</summary>
    public bool HasOverlappedWrites { get; private set; }

    /// <summary>
    /// Makes a held write that is cancelled from now on stay pending until the returned source
    /// completes, as a socket write whose cancellation completes later.
    /// </summary>
    public TaskCompletionSource DelayCancelledWrites()
    {
        var unwound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cancelledWritesUnwound = unwound.Task;

        return unwound;
    }

    public byte[] WrittenBytes
    {
        get
        {
            lock (gate)
            {
                return written.ToArray();
            }
        }
    }

    /// <summary>Delivers <paramref name="bytes"/> to the server's next read.</summary>
    public void Send(byte[] bytes) => inbound.Writer.TryWrite(bytes);

    /// <summary>Makes the server's next read, after what was sent, throw <paramref name="failure"/>.</summary>
    public void FailNextRead(Exception failure) => inbound.Writer.TryWrite(failure);

    /// <summary>Ends the client's side: once what was sent is read, reads return 0.</summary>
    public void HalfClose() => inbound.Writer.TryComplete();

    /// <summary>Holds every write from now on until <see cref="ReleaseWrites"/>.</summary>
    public void HoldWrites() => writesReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lets held writes, and later ones, through.</summary>
    public void ReleaseWrites() => writesReleased.TrySetResult();

    /// <summary>Waits until the server has begun a write that <see cref="HoldWrites"/> holds.</summary>
    public Task WaitForHeldWriteAsync() => writeHeld.Task.WaitAsync(WaitLimit);

    /// <summary>
    /// Makes every <see cref="CompleteWritesAsync"/> from now on never finish, whatever its token, as a
    /// TLS close_notify to a client that stopped reading.
    /// </summary>
    public void HoldWriteCompletion() => writeCompletion = new TaskCompletionSource().Task;

    /// <summary>Waits until what the server wrote satisfies <paramref name="condition"/>.</summary>
    public async Task<byte[]> WaitForWrittenAsync(Func<byte[], bool> condition)
    {
        while (true)
        {
            Task changed;
            lock (gate)
            {
                var bytes = written.ToArray();
                if (condition(bytes))
                {
                    return bytes;
                }

                changed = writtenChanged.Task;
            }

            await changed.WaitAsync(WaitLimit);
        }
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (current.IsEmpty)
        {
            if (!await inbound.Reader.WaitToReadAsync(cancellationToken))
            {
                return 0;
            }

            var item = await inbound.Reader.ReadAsync(cancellationToken);
            if (item is Exception failure)
            {
                throw failure;
            }

            current = (byte[])item;
        }

        var count = Math.Min(buffer.Length, current.Length);
        current[..count].CopyTo(buffer);
        current = current[count..];

        return count;
    }

    /// <summary>Makes every write from now on throw <see cref="IOException"/>, as a reset connection does.</summary>
    public void FailWrites() => writesFail = true;

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref pendingWrites) > 1)
        {
            HasOverlappedWrites = true;
        }

        try
        {
            await WriteOnceReleasedAsync(bytes, cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref pendingWrites);
        }
    }

    private async Task WriteOnceReleasedAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        var released = writesReleased.Task;
        if (!released.IsCompleted)
        {
            writeHeld.TrySetResult();
        }

        try
        {
            await released.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await cancelledWritesUnwound;

            throw;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (writesFail)
        {
            throw new IOException("The connection was reset.");
        }

        lock (gate)
        {
            written.Write(bytes.Span);
            writtenChanged.TrySetResult();
            writtenChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        await writeCompletion;
        WritesCompleted = true;
    }

    public void Abort() => IsAborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static TaskCompletionSource CompletedSource()
    {
        var source = new TaskCompletionSource();
        source.SetResult();

        return source;
    }
}
