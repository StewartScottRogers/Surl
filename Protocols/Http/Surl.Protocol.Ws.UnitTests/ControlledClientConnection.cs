using System.Net;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ws;

/// <summary>
/// A hand-written <see cref="IConnection"/> whose client sends only what the test tells it to,
/// stays open meanwhile, and stops reading after <paramref name="writesBeforeStalling"/> writes:
/// every later write waits until the test calls <see cref="ResumeReading"/> or its token cancels it,
/// as on a peer whose receive window is full.
/// </summary>
internal sealed class ControlledClientConnection(int writesBeforeStalling) : IConnection
{
    // What the client sends, in order; null is a reset. A waiting read goes on inside Send and
    // Reset, so the server has acted on what was sent, as far as it can, once they return.
    private readonly Channel<byte[]?> sent = Channel.CreateUnbounded<byte[]?>(new UnboundedChannelOptions { AllowSynchronousContinuations = true });
    private readonly TaskCompletionSource reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<byte> written = [];
    private ReadOnlyMemory<byte> unread;
    private int writesLeft = writesBeforeStalling;
    private int writesStarted;

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 80);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 50000);

    public TlsSession? TlsSession => null;

    /// <summary>Whether completing writes never ends and takes no notice of its token, as a TLS close_notify.</summary>
    public bool CompletingWritesHangs { get; init; }

    /// <summary>What happens as the server completes its writes, before they are complete.</summary>
    public Action? CompletingWrites { get; set; }

    public bool WritesCompleted { get; private set; }

    public bool Aborted { get; private set; }

    /// <summary>How many writes have been started, a stalled one included.</summary>
    public int WritesStarted => Volatile.Read(ref writesStarted);

    /// <summary>The bytes of every write that ended, in order.</summary>
    public byte[] WrittenBytes
    {
        get
        {
            lock (written)
            {
                return [.. written];
            }
        }
    }

    /// <summary>The client sends <paramref name="bytes"/>.</summary>
    public void Send(byte[] bytes) => Assert.IsTrue(sent.Writer.TryWrite(bytes));

    /// <summary>The client resets the connection.</summary>
    public void Reset() => Assert.IsTrue(sent.Writer.TryWrite(null));

    /// <summary>The client reads again: the stalled write and every later one end.</summary>
    public void ResumeReading() => reading.TrySetResult();

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (unread.IsEmpty)
        {
            unread = await sent.Reader.ReadAsync(cancellationToken) ?? throw new IOException("reset by the client");
        }

        var count = Math.Min(unread.Length, buffer.Length);
        unread[..count].CopyTo(buffer);
        unread = unread[count..];

        return count;
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref writesStarted);
        if (writesLeft-- <= 0)
        {
            await reading.Task.WaitAsync(cancellationToken);
        }

        lock (written)
        {
            written.AddRange(bytes.Span);
        }
    }

    public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        if (CompletingWritesHangs)
        {
            await new TaskCompletionSource().Task;
        }

        CompletingWrites?.Invoke();
        WritesCompleted = true;
    }

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("This connection never upgrades.");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
