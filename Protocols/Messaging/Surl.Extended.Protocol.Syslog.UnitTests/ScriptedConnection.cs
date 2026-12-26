using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>A connection whose peer sends scripted chunks, then ends the stream or resets it.</summary>
internal sealed class ScriptedConnection : IConnection
{
    private readonly Queue<byte[]> chunks;
    private readonly bool resetsAtTheEnd;
    private readonly bool answersLater;

    public ScriptedConnection(IEnumerable<byte[]> chunks, bool resetsAtTheEnd = false, bool answersLater = false)
    {
        this.chunks = new Queue<byte[]>(chunks);
        this.resetsAtTheEnd = resetsAtTheEnd;
        this.answersLater = answersLater;
    }

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 514);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 40000);

    public TlsSession? TlsSession { get; init; }

    /// <summary>What a read does once the chunks are used up, in place of ending or resetting.</summary>
    public Func<CancellationToken, ValueTask<int>>? AtTheEnd { get; init; }

    public bool Aborted { get; private set; }

    /// <summary>Run as each read starts, after its cancellation check.</summary>
    public Action? OnRead { get; init; }

    public int ReadCount { get; private set; }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (answersLater)
        {
            await Task.Yield();
        }

        ReadCount++;
        OnRead?.Invoke();
        if (!chunks.TryDequeue(out var chunk))
        {
            if (AtTheEnd is not null)
            {
                return await AtTheEnd(cancellationToken);
            }

            return resetsAtTheEnd ? throw new IOException("reset") : 0;
        }

        var taken = Math.Min(chunk.Length, buffer.Length);
        chunk.AsMemory(0, taken).CopyTo(buffer);
        if (taken < chunk.Length)
        {
            var rest = chunks.ToArray();
            chunks.Clear();
            chunks.Enqueue(chunk[taken..]);
            foreach (var later in rest)
            {
                chunks.Enqueue(later);
            }
        }

        return taken;
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Nothing is ever sent to a syslog sender.");

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
