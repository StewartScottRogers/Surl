using System.Threading.Channels;
using Surl.Http3;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// An <see cref="IMasqueTunnelStream"/> a test drives by hand: it queues the capsules and HTTP Datagrams the client "sent",
/// ends either on request, records what the tunnel sent back, and can be told to drop what is sent.
/// </summary>
internal sealed class UnitTestMasqueTunnelStream : IMasqueTunnelStream
{
    private readonly Channel<Http3Capsule?> capsules = Channel.CreateUnbounded<Http3Capsule?>();
    private readonly Channel<byte[]?> datagrams = Channel.CreateUnbounded<byte[]?>();
    private readonly List<byte[]> sent = [];
    private readonly Channel<byte[]> sentQueue = Channel.CreateUnbounded<byte[]>();
    private readonly List<Http3Capsule> written = [];

    private int attempts;

    /// <summary>Whether <see cref="SendHttpDatagramAsync"/> reports a datagram as sent.</summary>
    public volatile bool Accepts = true;

    /// <summary>Whether <see cref="SendHttpDatagramAsync"/> finishes after a yield, as a send that waits for the connection does.</summary>
    public volatile bool YieldsBeforeSending;

    /// <summary>How many times the tunnel tried to send a datagram, accepted or not.</summary>
    public int Attempts => Volatile.Read(ref attempts);

    /// <summary>The HTTP Datagram payloads the tunnel sent, in order.</summary>
    public IReadOnlyList<byte[]> Sent
    {
        get
        {
            lock (sent)
            {
                return [.. sent];
            }
        }
    }

    /// <summary>Waits for the next HTTP Datagram payload the tunnel sends that no earlier call has returned.</summary>
    public ValueTask<byte[]> NextSentAsync(CancellationToken cancellationToken) => sentQueue.Reader.ReadAsync(cancellationToken);

    /// <summary>The client sends the capsule <paramref name="type"/> with <paramref name="value"/>.</summary>
    public void QueueCapsule(ulong type, byte[] value) => capsules.Writer.TryWrite(new Http3Capsule(type, value));

    /// <summary>The client sends an HTTP Datagram.</summary>
    public void QueueDatagram(byte[] payload) => datagrams.Writer.TryWrite(payload);

    /// <summary>The request stream ends: the next capsule read returns <see langword="null"/>.</summary>
    public void EndCapsules() => capsules.Writer.TryWrite(null);

    /// <summary>The session ends: the next datagram wait returns <see langword="null"/>.</summary>
    public void EndDatagrams() => datagrams.Writer.TryWrite(null);

    /// <summary>The capsules the tunnel wrote, in order.</summary>
    public IReadOnlyList<Http3Capsule> WrittenCapsules
    {
        get
        {
            lock (written)
            {
                return [.. written];
            }
        }
    }

    public Task WriteCapsuleAsync(Http3Capsule capsule, CancellationToken cancellationToken)
    {
        lock (written)
        {
            written.Add(capsule);
        }

        return Task.CompletedTask;
    }

    public async Task<Http3Capsule?> ReadCapsuleAsync(CancellationToken cancellationToken) => await capsules.Reader.ReadAsync(cancellationToken);

    public async ValueTask<byte[]?> ReceiveDatagramAsync(CancellationToken cancellationToken) => await datagrams.Reader.ReadAsync(cancellationToken);

    public async ValueTask<bool> SendHttpDatagramAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (YieldsBeforeSending)
        {
            await Task.Yield();
        }

        Interlocked.Increment(ref attempts);
        if (Accepts)
        {
            lock (sent)
            {
                sent.Add(payload.ToArray());
                sentQueue.Writer.TryWrite(payload.ToArray());
            }
        }

        return Accepts;
    }
}
