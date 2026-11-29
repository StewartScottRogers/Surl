using System.Net;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// An <see cref="IConnection"/> a test feeds while the server runs - unlike
/// <see cref="InMemoryConnection"/>, whose script is fixed up front - so a hub connection can be
/// driven message by message. It records every byte written and lets a test wait for them.
/// </summary>
internal sealed class UnitTestDuplexConnection : IConnection
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private readonly Channel<object> inbound = Channel.CreateUnbounded<object>();
    private readonly Lock gate = new();
    private readonly MemoryStream written = new();
    private TaskCompletionSource writtenChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ReadOnlyMemory<byte> current;
    private TaskCompletionSource writesReleased = Released();
    private bool heldWritesIgnoreCancellation;
    private bool isCompletionHeld;
    private byte[]? heldPiece;
    private bool heldPieceIgnoresCancellation;
    private readonly TaskCompletionSource heldPieceWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int heldWriteCount;
    private readonly TaskCompletionSource completionOfWrites = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource firstHeldWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TlsSession? TlsSession => null;

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 5000);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 50000);

    public bool WritesCompleted { get; private set; }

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

    /// <summary>Delivers <paramref name="bytes"/> and waits until a read of the server's has taken them.</summary>
    public async Task SendAndWaitUntilTakenAsync(byte[] bytes)
    {
        Send(bytes);
        using var giveUp = new CancellationTokenSource(WaitLimit);
        while (inbound.Reader.Count > 0)
        {
            await Task.Delay(1, giveUp.Token);
        }
    }

    /// <summary>Completes once the server has completed its writes.</summary>
    public Task WaitForCompletionOfWritesAsync() => completionOfWrites.Task.WaitAsync(WaitLimit);

    /// <summary>Makes the server's next read, after what was sent, throw <paramref name="failure"/>.</summary>
    public void FailNextRead(Exception failure) => inbound.Writer.TryWrite(failure);

    /// <summary>Ends the client's side: once what was sent is read, reads return 0.</summary>
    public void HalfClose() => inbound.Writer.TryComplete();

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

    /// <summary>How many writes have had to wait because writes were held.</summary>
    public int HeldWriteCount => Volatile.Read(ref heldWriteCount);

    /// <summary>Completes once a write has had to wait because writes were held.</summary>
    public Task WaitForAHeldWriteAsync() => firstHeldWrite.Task.WaitAsync(WaitLimit);

    /// <summary>Whether the server aborted the connection.</summary>
    public bool Aborted { get; private set; }

    /// <summary>
    /// Makes every write wait, until <see cref="ReleaseWrites"/> or its token, as a client that reads nothing.
    /// With <paramref name="ignoresCancellation"/>, a write that has started waiting outlasts its token too.
    /// </summary>
    public void HoldWrites(bool ignoresCancellation = false)
    {
        heldWritesIgnoreCancellation = ignoresCancellation;
        writesReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Lets held writes, and every later one but a <see cref="HoldWritesOf"/> piece's, complete.</summary>
    public void ReleaseWrites() => writesReleased.TrySetResult();

    /// <summary>Completes once a write of a <see cref="HoldWritesOf"/> piece has started.</summary>
    public Task WaitForAWriteOfTheHeldPieceAsync() => heldPieceWrite.Task.WaitAsync(WaitLimit);

    /// <summary>
    /// Makes every later write of exactly <paramref name="piece"/> never complete, though the other writes do.
    /// With <paramref name="ignoresCancellation"/>, it outlasts its token too.
    /// </summary>
    public void HoldWritesOf(byte[] piece, bool ignoresCancellation = false)
    {
        heldPieceIgnoresCancellation = ignoresCancellation;
        heldPiece = piece;
    }

    /// <summary>Makes the completion of writes never complete, whatever its token, as a TLS close_notify the client never takes.</summary>
    public void HoldCompletion() => isCompletionHeld = true;

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (heldPiece is { } piece && bytes.Span.SequenceEqual(piece))
        {
            heldPieceWrite.TrySetResult();
            await new TaskCompletionSource().Task.WaitAsync(heldPieceIgnoresCancellation ? CancellationToken.None : cancellationToken);
        }

        var released = writesReleased.Task;
        if (!released.IsCompleted)
        {
            Interlocked.Increment(ref heldWriteCount);
            firstHeldWrite.TrySetResult();
        }

        await released.WaitAsync(heldWritesIgnoreCancellation ? CancellationToken.None : cancellationToken);
        Record(bytes);
    }

    private void Record(ReadOnlyMemory<byte> bytes)
    {
        lock (gate)
        {
            written.Write(bytes.Span);
            writtenChanged.TrySetResult();
            writtenChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        if (isCompletionHeld)
        {
            return new ValueTask(new TaskCompletionSource().Task);
        }

        WritesCompleted = true;
        completionOfWrites.TrySetResult();

        return ValueTask.CompletedTask;
    }

    private static TaskCompletionSource Released()
    {
        var released = new TaskCompletionSource();
        released.SetResult();

        return released;
    }

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
