using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.LineProtocol;

/// <summary>
/// A connection whose inbound bytes a test feeds by hand, so the test can move the clock between
/// them. A read waits until <see cref="Feed"/> gives it bytes or it is cancelled. Only reading is
/// supported.
/// </summary>
internal sealed class HandFedConnection : IConnection
{
    private readonly Lock gate = new();
    private TaskCompletionSource<byte[]>? pendingRead;
    private TaskCompletionSource readStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TlsSession? TlsSession => null;

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 143);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 50000);

    /// <summary>
    /// Completes once a read is waiting for bytes, so everything the reader does before it asks
    /// for more has been done.
    /// </summary>
    public Task WaitForReadAsync(CancellationToken cancellationToken)
    {
        lock (gate)
        {
            return readStarted.Task.WaitAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Gives <paramref name="text"/>, as Latin-1, to the read that is waiting.
    /// </summary>
    public void Feed(string text)
    {
        TaskCompletionSource<byte[]> read;
        lock (gate)
        {
            read = pendingRead ?? throw new InvalidOperationException("No read is waiting for bytes.");
            pendingRead = null;
            readStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        read.SetResult(Wire.Bytes(text));
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var read = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            pendingRead = read;
            readStarted.TrySetResult();
        }

        using (cancellationToken.Register(() => read.TrySetCanceled(cancellationToken)))
        {
            var bytes = await read.Task;
            bytes.CopyTo(buffer);

            return bytes.Length;
        }
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public void Abort() => throw new NotSupportedException();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
