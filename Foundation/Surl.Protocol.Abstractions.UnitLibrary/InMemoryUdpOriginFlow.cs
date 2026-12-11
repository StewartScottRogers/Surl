using System.Threading.Channels;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// An <see cref="IUdpOriginFlow"/> that records the datagrams sent and delivers those a test
/// queues with <see cref="DeliverFromOrigin"/> (ADR-0216, decision 4). It opens nothing.
/// </summary>
/// <remarks>
/// Both directions are bounded: a datagram over <see cref="MaximumDatagramLength"/> is refused, and
/// at most <see cref="MaximumQueuedDatagrams"/> wait for a receive, after which a delivery is
/// dropped, as a full UDP socket buffer drops one. Sends, deliveries and receives are safe from
/// different threads.
/// </remarks>
public sealed class InMemoryUdpOriginFlow : IUdpOriginFlow
{
    /// <summary>
    /// The longest datagram a flow carries, the largest UDP payload over IPv4.
    /// </summary>
    public const int MaximumDatagramLength = 65507;

    /// <summary>
    /// How many delivered datagrams may wait for a receive.
    /// </summary>
    public const int MaximumQueuedDatagrams = 1024;

    private readonly Channel<byte[]> delivered = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(MaximumQueuedDatagrams) { FullMode = BoundedChannelFullMode.Wait });
    private readonly List<byte[]> sentDatagrams = [];
    private volatile bool disposed;

    /// <summary>
    /// Creates a flow to <paramref name="host"/> and <paramref name="port"/>.
    /// </summary>
    /// <param name="host">The destination host the server named.</param>
    /// <param name="port">The destination port the server named.</param>
    public InMemoryUdpOriginFlow(string host, int port)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);

        Host = host;
        Port = port;
    }

    /// <summary>
    /// The destination host the server named.
    /// </summary>
    public string Host { get; }

    /// <summary>
    /// The destination port the server named.
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// Whether <see cref="DisposeAsync"/> was called.
    /// </summary>
    public bool Disposed => disposed;

    /// <summary>
    /// A copy of every datagram sent, in order.
    /// </summary>
    public IReadOnlyList<byte[]> SentDatagrams
    {
        get
        {
            lock (sentDatagrams)
            {
                return [.. sentDatagrams];
            }
        }
    }

    /// <summary>
    /// Queues one datagram from the origin; a pending receive gets it.
    /// </summary>
    /// <param name="datagram">The whole datagram.</param>
    /// <returns><see langword="false"/> when the flow is disposed or the queue is full, and the datagram was dropped.</returns>
    /// <exception cref="ArgumentException">The datagram is longer than <see cref="MaximumDatagramLength"/>.</exception>
    public bool DeliverFromOrigin(ReadOnlyMemory<byte> datagram)
    {
        ThrowIfTooLong(datagram);

        return delivered.Writer.TryWrite(datagram.ToArray());
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The datagram is longer than <see cref="MaximumDatagramLength"/>.</exception>
    public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(disposed, this);
        ThrowIfTooLong(datagram);

        lock (sentDatagrams)
        {
            sentDatagrams.Add(datagram.ToArray());
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public async ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        byte[]? datagram;

        while (!delivered.Reader.TryRead(out datagram))
        {
            if (!await delivered.Reader.WaitToReadAsync(cancellationToken))
            {
                return -1;
            }
        }

        var length = Math.Min(datagram.Length, buffer.Length);
        datagram.AsMemory(0, length).CopyTo(buffer);
        return length;
    }

    /// <summary>
    /// Closes the flow: a waiting or later receive returns -1 and datagrams still queued are
    /// discarded. Calling it twice is harmless.
    /// </summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        disposed = true;
        delivered.Writer.TryComplete();

        while (delivered.Reader.TryRead(out _))
        {
        }

        return ValueTask.CompletedTask;
    }

    private static void ThrowIfTooLong(ReadOnlyMemory<byte> datagram)
    {
        if (datagram.Length > MaximumDatagramLength)
        {
            throw new ArgumentException($"A datagram is at most {MaximumDatagramLength} bytes.", nameof(datagram));
        }
    }
}
