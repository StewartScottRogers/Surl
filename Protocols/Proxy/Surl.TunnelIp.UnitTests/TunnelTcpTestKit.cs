using System.Buffers.Binary;
using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>A clock a test moves by hand; its timers fire, in the order they fall due, as <see cref="Advance"/> passes them.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> timers = [];
    private long now;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>The timers created and not yet disposed.</summary>
    internal IReadOnlyList<ManualTimer> LiveTimers => timers;

    public override long GetTimestamp() => now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        timers.Add(timer);
        return timer;
    }

    internal void Advance(TimeSpan span)
    {
        var target = now + span.Ticks;
        while (timers.Where(timer => timer.Due <= target).OrderBy(timer => timer.Due).FirstOrDefault() is { } next)
        {
            now = Math.Max(now, next.Due!.Value);
            next.Fire();
        }

        now = target;
    }

    private void Remove(ManualTimer timer) => timers.Remove(timer);

    /// <summary>A one-shot timer on the manual clock.</summary>
    internal sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        /// <summary>The timestamp it falls due at, or null when it is stopped.</summary>
        internal long? Due { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Due = dueTime == Timeout.InfiniteTimeSpan ? null : owner.now + dueTime.Ticks;
            return true;
        }

        /// <summary>Runs the callback now whether or not it is due, and stops the timer.</summary>
        internal void Fire()
        {
            Due = null;
            callback(state);
        }

        public void Dispose()
        {
            Due = null;
            owner.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>A source of initial sequence numbers that gives 0x1000, 0x2000, 0x3000 and so on, one per call.</summary>
internal sealed class CountingIdentifierRandom : IIdentifierRandom
{
    private uint next = 0x1000;

    public void NextBytes(Span<byte> destination)
    {
        BinaryPrimitives.WriteUInt32BigEndian(destination, next);
        next += 0x1000;
    }
}

/// <summary>A TCP segment as the test decodes it from the wire, with its own checksum check.</summary>
internal sealed record WireSegment(
    IPAddress Destination,
    ushort SourcePort,
    ushort DestinationPort,
    uint Sequence,
    uint Acknowledgement,
    TcpFlags Flags,
    ushort Window,
    ushort? MaxSegmentSize,
    byte[] Payload,
    bool ChecksumsValid);

/// <summary>Writes and reads TCP in IPv4 packets with code of its own, so the library's reader and writer are checked against something else.</summary>
internal static class TcpWire
{
    internal static byte[] Encode(IPAddress source, IPAddress destination, ushort sourcePort, ushort destinationPort, uint sequence, uint acknowledgement, TcpFlags flags, ushort window, ushort? maxSegmentSize, byte[] payload)
    {
        var optionLength = maxSegmentSize is null ? 0 : 4;
        var bytes = new byte[20 + optionLength + payload.Length];
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(0), sourcePort);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), destinationPort);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), sequence);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), acknowledgement);
        bytes[12] = (byte)(((20 + optionLength) / 4) << 4);
        bytes[13] = (byte)flags;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(14), window);
        if (maxSegmentSize is { } mss)
        {
            bytes[20] = 2;
            bytes[21] = 4;
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(22), mss);
        }

        payload.CopyTo(bytes, 20 + optionLength);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(16), TcpChecksum(source, destination, bytes));
        return bytes;
    }

    internal static ushort TcpChecksum(IPAddress source, IPAddress destination, byte[] tcp)
    {
        byte[] pseudo = [.. source.GetAddressBytes(), .. destination.GetAddressBytes(), 0, 6, (byte)(tcp.Length >> 8), (byte)tcp.Length];
        return Checksum([.. pseudo, .. tcp]);
    }

    internal static ushort Checksum(byte[] bytes)
    {
        long sum = 0;
        for (var index = 0; index < bytes.Length; index += 2)
        {
            sum += (bytes[index] << 8) | (index + 1 < bytes.Length ? bytes[index + 1] : 0);
        }

        while (sum >> 16 != 0)
        {
            sum = (sum & 0xFFFF) + (sum >> 16);
        }

        return (ushort)~sum;
    }

    internal static byte[] WrapInIp(IPAddress source, IPAddress destination, byte[] tcp)
    {
        var packet = new byte[20 + tcp.Length];
        packet[0] = 0x45;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2), (ushort)packet.Length);
        packet[6] = 0x40;
        packet[8] = 64;
        packet[9] = 6;
        source.TryWriteBytes(packet.AsSpan(12), out _);
        destination.TryWriteBytes(packet.AsSpan(16), out _);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(10), Checksum(packet[..20]));
        tcp.CopyTo(packet, 20);
        return packet;
    }

    internal static WireSegment Decode(IPAddress destination, byte[] packet)
    {
        var tcp = packet[20..];
        var headerLength = (tcp[12] >> 4) * 4;
        ushort? mss = headerLength == 24 && tcp[20] == 2 ? BinaryPrimitives.ReadUInt16BigEndian(tcp.AsSpan(22)) : null;
        var checksumsValid = Checksum(packet[..20]) == 0 && TcpChecksum(new IPAddress(packet[12..16]), destination, tcp) == 0;
        return new WireSegment(
            destination,
            BinaryPrimitives.ReadUInt16BigEndian(tcp.AsSpan(0)),
            BinaryPrimitives.ReadUInt16BigEndian(tcp.AsSpan(2)),
            BinaryPrimitives.ReadUInt32BigEndian(tcp.AsSpan(4)),
            BinaryPrimitives.ReadUInt32BigEndian(tcp.AsSpan(8)),
            (TcpFlags)tcp[13],
            BinaryPrimitives.ReadUInt16BigEndian(tcp.AsSpan(14)),
            mss,
            tcp[headerLength..],
            checksumsValid);
    }
}

/// <summary>An endpoint at 10.77.0.1 with a recording sink and a hand-moved clock, and a client at 10.77.0.2 that sends segments into it.</summary>
internal sealed class TcpHarness
{
    /// <summary>The client's initial sequence number in every handshake.</summary>
    internal const uint ClientIsn = 1000;

    /// <summary>The server's first initial sequence number, from <see cref="CountingIdentifierRandom"/>.</summary>
    internal const uint ServerIsn = 0x1000;

    private readonly List<byte[]> sentPackets = [];

    internal TcpHarness(TcpLimits? limits = null, int mtu = 1420)
    {
        Time = new ManualTimeProvider();
        Endpoint = new TunnelEndpoint(TunnelTestPackets.Tunnel, new Sink(sentPackets), Time, new CountingIdentifierRandom(), mtu, limits);
    }

    internal TunnelEndpoint Endpoint { get; }

    internal ManualTimeProvider Time { get; }

    /// <summary>Sends one client segment in and returns what the endpoint made of it.</summary>
    internal TunnelReceiveOutcome Send(TcpFlags flags, uint sequence, uint acknowledgement, byte[]? payload = null, ushort window = 65535, ushort? maxSegmentSize = null, ushort sourcePort = 40000, ushort destinationPort = 80) =>
        Endpoint.Receive(TcpWire.WrapInIp(
            TunnelTestPackets.Client,
            TunnelTestPackets.Tunnel,
            TcpWire.Encode(TunnelTestPackets.Client, TunnelTestPackets.Tunnel, sourcePort, destinationPort, sequence, acknowledgement, flags, window, maxSegmentSize, payload ?? []))).Outcome;

    /// <summary>The segments the endpoint wrote since the last call, in order.</summary>
    internal List<WireSegment> TakeSent()
    {
        lock (sentPackets)
        {
            var segments = sentPackets.Select(packet => TcpWire.Decode(TunnelTestPackets.Client, packet)).ToList();
            sentPackets.Clear();
            return segments;
        }
    }

    /// <summary>Waits until at least <paramref name="count"/> segments were written (by a task that woke on another thread), then takes them all.</summary>
    internal async Task<List<WireSegment>> TakeSentAsync(int count)
    {
        while (true)
        {
            lock (sentPackets)
            {
                if (sentPackets.Count >= count)
                {
                    return TakeSent();
                }
            }

            await Task.Yield();
        }
    }

    /// <summary>Does a whole handshake from source port 40000 to <paramref name="port"/> and returns the accepted connection; nothing it sent is left in <see cref="TakeSent"/>.</summary>
    internal async Task<IConnection> ConnectAsync(TunnelTcpListener listener, ushort sourcePort = 40000, ushort? clientMss = 1460, ushort clientWindow = 65535)
    {
        Send(TcpFlags.Syn, ClientIsn, 0, null, clientWindow, clientMss, sourcePort, listener.Port);
        var synAck = TakeSent().Single();
        Send(TcpFlags.Ack, ClientIsn + 1, synAck.Sequence + 1, null, clientWindow, null, sourcePort, listener.Port);
        TakeSent();
        return await listener.AcceptAsync(CancellationToken.None);
    }

    private sealed class Sink(List<byte[]> packets) : ITunnelPacketSink
    {
        public void Send(IPAddress destination, ReadOnlyMemory<byte> packet)
        {
            lock (packets)
            {
                packets.Add(packet.ToArray());
            }
        }
    }
}
