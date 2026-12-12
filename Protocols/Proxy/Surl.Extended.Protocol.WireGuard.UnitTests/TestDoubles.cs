using System.Net;
using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>A clock that always says the same time.</summary>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;

    /// <summary>A timer that never fires, so a test on a fixed clock leaves no real timer running.</summary>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new InertTimer();

    private sealed class InertTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Ephemeral keys that differ from call to call but are the same every run.</summary>
internal sealed class CountingNoiseRandom(byte start) : INoiseRandom
{
    private byte next = start;

    public void Fill(Span<byte> destination) => destination.Fill(next++);
}

/// <summary>
/// The peer's random source with the session indexes a test chooses (the last repeats) and ephemeral keys that differ
/// from call to call.
/// </summary>
internal sealed class FixedWireGuardRandom(params uint[] indexes) : IWireGuardRandom
{
    private readonly Queue<uint> pending = new(indexes);
    private uint last = 1;
    private byte ephemeral = 1;

    public void Fill(WireGuardRandomLabel label, Span<byte> destination)
    {
        if (label == WireGuardRandomLabel.Index)
        {
            last = pending.Count > 0 ? pending.Dequeue() : last;
            BitConverter.TryWriteBytes(destination, last);

            return;
        }

        destination.Fill(ephemeral++);
    }
}

/// <summary>A fault plan with one rule that answers every point.</summary>
internal sealed class SingleRuleFaultPlan(FaultRule rule) : IFaultPlan
{
    public List<FaultPoint> Asked { get; } = [];

    public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken)
    {
        Asked.Add(point);

        return ValueTask.FromResult<FaultRule?>(rule);
    }
}

/// <summary>
/// A flow that plays the datagrams a test gives it, then cancels the exchange the way the engine does at its limit.
/// </summary>
internal sealed class ScriptedDatagramFlow(byte[] firstDatagram, params byte[][] later) : IDatagramFlow
{
    private readonly Queue<byte[]> remaining = new(later);
    private readonly Lock sentGate = new();
    private readonly List<byte[]> sent = [];

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 51820);

    public EndPoint RemoteEndPoint { get; init; } = new IPEndPoint(IPAddress.Loopback, 40000);

    public ReadOnlyMemory<byte> FirstDatagram { get; } = firstDatagram;

    /// <summary>The datagrams sent so far, as a copy taken under the lock the senders add under: the tunnel sends from its own threads while a test reads, and a list read as it grows loses or repeats a datagram or throws (BL-2886).</summary>
    public List<byte[]> Sent
    {
        get
        {
            lock (sentGate)
            {
                return [.. sent];
            }
        }
    }

    public ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken)
    {
        if (remaining.Count == 0)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        return ValueTask.FromResult<ReadOnlyMemory<byte>>(remaining.Dequeue());
    }

    public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken)
    {
        lock (sentGate)
        {
            sent.Add(datagram.ToArray());
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>A packet sink that keeps what it is given.</summary>
internal sealed class RecordingWireGuardPacketSink : IWireGuardPacketSink
{
    public List<(byte[] PeerPublicKey, byte[] Packet)> Received { get; } = [];

    public ValueTask ReceivePacketAsync(byte[] peerPublicKey, ReadOnlyMemory<byte> packet, CancellationToken cancellationToken)
    {
        Received.Add((peerPublicKey, packet.ToArray()));

        return ValueTask.CompletedTask;
    }
}
