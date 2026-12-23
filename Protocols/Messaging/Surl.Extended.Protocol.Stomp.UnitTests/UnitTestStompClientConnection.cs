using System.Net;
using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Stomp.UnitTests;

/// <summary>
/// A connection the test writes the client's side of while the server runs: <see cref="Send"/>
/// queues bytes, <see cref="Close"/> half-closes the client's side, and a write fails with
/// <see cref="IOException"/> once <see cref="FailWritesAfter"/> writes have succeeded.
/// </summary>
internal sealed class UnitTestStompClientConnection : IConnection
{
    private readonly Channel<byte[]> inbound = Channel.CreateUnbounded<byte[]>();
    private readonly Lock gate = new();
    private readonly TaskCompletionSource heldWritesReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StringBuilder written = new();
    private readonly TaskCompletionSource readAfterCompletedWrites = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource inputFullyRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long bytesSent;
    private long bytesRead;
    private ReadOnlyMemory<byte> current;
    private int writes;

    public int FailWritesAfter { get; init; } = int.MaxValue;

    /// <summary>
    /// How many writes succeed before every later one waits until it is cancelled, as a transport
    /// that takes nothing more, until <see cref="ReleaseHeldWrites"/>.
    /// </summary>
    public int HoldsWritesAfter { get; init; } = int.MaxValue;

    /// <summary>
    /// Whether completing the writes never ends, not even when cancelled, as a TLS close_notify
    /// that takes no token.
    /// </summary>
    public bool HoldsCompleteWrites { get; init; }

    public bool AreWritesCompleted { get; private set; }

    public bool IsAborted { get; private set; }

    /// <summary>
    /// Completes when a read starts after the writes were completed: the server's linger read,
    /// whose timer exists by then.
    /// </summary>
    public Task ReadAfterCompletedWrites => readAfterCompletedWrites.Task;

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 61613);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 50000);

    public TlsSession? TlsSession => null;

    public string Written
    {
        get
        {
            lock (gate)
            {
                return written.ToString();
            }
        }
    }

    /// <summary>
    /// Completes when the server has taken every byte sent so far from a read, though it may not yet
    /// have handled them: what the bus's guarantee to a later connection covers (ADR-0100 decision 3.11).
    /// </summary>
    public Task InputFullyRead
    {
        get
        {
            lock (gate)
            {
                return inputFullyRead.Task;
            }
        }
    }

    public void Send(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        lock (gate)
        {
            bytesSent += bytes.Length;
            if (inputFullyRead.Task.IsCompleted)
            {
                inputFullyRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        inbound.Writer.TryWrite(bytes);
    }

    public void Close() => inbound.Writer.TryComplete();

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (AreWritesCompleted)
        {
            readAfterCompletedWrites.TrySetResult();
        }

        while (current.IsEmpty)
        {
            if (!await inbound.Reader.WaitToReadAsync(cancellationToken))
            {
                return 0;
            }

            current = await inbound.Reader.ReadAsync(cancellationToken);
        }

        var count = Math.Min(buffer.Length, current.Length);
        current[..count].CopyTo(buffer);
        current = current[count..];
        lock (gate)
        {
            bytesRead += count;
            if (bytesRead == bytesSent)
            {
                inputFullyRead.TrySetResult();
            }
        }

        return count;
    }

    /// <summary>Lets every held write, and every later one, succeed.</summary>
    public void ReleaseHeldWrites() => heldWritesReleased.TrySetResult();

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (writes >= HoldsWritesAfter && !heldWritesReleased.Task.IsCompleted)
            {
                // A transport that does not take the bytes: the write ends when cancelled or released.
                return new ValueTask(WriteWhenReleasedAsync(bytes, cancellationToken));
            }

            if (writes++ >= FailWritesAfter)
            {
                throw new IOException("The connection was reset.");
            }

            written.Append(Encoding.UTF8.GetString(bytes.Span));
        }

        return ValueTask.CompletedTask;
    }

    private async Task WriteWhenReleasedAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        await heldWritesReleased.Task.WaitAsync(cancellationToken);
        lock (gate)
        {
            written.Append(Encoding.UTF8.GetString(bytes.Span));
        }
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (HoldsCompleteWrites)
        {
            return new ValueTask(new TaskCompletionSource().Task);
        }

        AreWritesCompleted = true;
        return ValueTask.CompletedTask;
    }

    public void Abort()
    {
        IsAborted = true;
        Close();
    }

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
