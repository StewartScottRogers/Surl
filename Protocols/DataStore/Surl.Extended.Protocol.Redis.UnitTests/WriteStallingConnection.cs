using System.Net;
using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Redis;

/// <summary>
/// A client that stays connected, sends what the test gives it, and stops reading after a number
/// of writes: every later write waits until it is cancelled, as a write to a full socket buffer
/// does, or until <see cref="ResumeReading"/>. Its half-close can be made never to complete
/// whatever its token says, as a TLS <c>close_notify</c> that takes no token can.
/// </summary>
/// <param name="writesBeforeStalling">How many writes complete before the client stops reading.</param>
/// <param name="halfCloseStalls">Whether the half-close never completes.</param>
internal sealed class WriteStallingConnection(int writesBeforeStalling, bool halfCloseStalls = false) : IConnection
{
    private readonly Channel<byte[]> requests = Channel.CreateUnbounded<byte[]>();
    private readonly TaskCompletionSource firstWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<string> writeStalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource halfClose = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource readingResumed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StringBuilder written = new();
    private int writeCount;

    /// <summary>Completes when the first write has completed.</summary>
    public Task FirstWrite => firstWrite.Task;

    /// <summary>Completes, with the bytes being written as Latin-1, when the first write starts to wait.</summary>
    public Task<string> WriteStalled => writeStalled.Task;

    /// <summary>The bytes of the writes that completed, as Latin-1.</summary>
    public string Written => written.ToString();

    /// <summary>Whether the server half-closed the connection, and it completed.</summary>
    public bool WritesCompleted { get; private set; }

    /// <summary>Whether the server aborted the connection.</summary>
    public bool Aborted { get; private set; }

    /// <inheritdoc/>
    public TlsSession? TlsSession => null;

    /// <inheritdoc/>
    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 6379);

    /// <inheritdoc/>
    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 50000);

    /// <summary>Sends <paramref name="inbound"/> to the server, as one read's bytes.</summary>
    public void Send(string inbound) => Assert.IsTrue(requests.Writer.TryWrite(Encoding.Latin1.GetBytes(inbound)));

    /// <summary>The client reads again: the writes waiting for it complete, and later ones do not wait.</summary>
    public void ResumeReading() => readingResumed.TrySetResult();

    /// <inheritdoc/>
    /// <remarks>Each thing sent is shorter than the server's read buffer, so one read takes all of it.</remarks>
    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var request = await requests.Reader.ReadAsync(cancellationToken);
        request.CopyTo(buffer);
        return request.Length;
    }

    /// <inheritdoc/>
    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        if (++writeCount > writesBeforeStalling)
        {
            writeStalled.TrySetResult(Encoding.Latin1.GetString(bytes.Span));
            await readingResumed.Task.WaitAsync(cancellationToken);
        }

        written.Append(Encoding.Latin1.GetString(bytes.Span));
        firstWrite.TrySetResult();
    }

    /// <inheritdoc/>
    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        if (halfCloseStalls)
        {
            return new ValueTask(halfClose.Task);
        }

        WritesCompleted = true;
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public void Abort() => Aborted = true;

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
