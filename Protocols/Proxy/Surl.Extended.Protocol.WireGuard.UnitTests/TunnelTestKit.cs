using System.Buffers.Binary;
using System.Net;
using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>A clock a test moves by hand; its timers fire, in the order they fall due, as <see cref="Advance"/> passes them.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> timers = [];
    private long now;

    /// <summary>The timers created and not yet disposed.</summary>
    public int TimerCount => timers.Count;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => now;

    public override DateTimeOffset GetUtcNow() => WireGuardTestKit.Epoch.AddTicks(now);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        timers.Add(timer);

        return timer;
    }

    public void Advance(TimeSpan span)
    {
        long target = now + span.Ticks;
        while (timers.Where(timer => timer.Due <= target).OrderBy(timer => timer.Due).FirstOrDefault() is { } next)
        {
            now = Math.Max(now, next.Due!.Value);
            next.Fire();
        }

        now = target;
    }

    private void Remove(ManualTimer timer) => timers.Remove(timer);

    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public long? Due { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Due = dueTime == Timeout.InfiniteTimeSpan ? null : owner.now + dueTime.Ticks;

            return true;
        }

        public void Fire()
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

/// <summary>A source of TCP initial sequence numbers that gives 0x1000, 0x2000 and so on, one per call.</summary>
internal sealed class CountingIdentifierRandom : IIdentifierRandom
{
    private uint next = 0x1000;

    public void NextBytes(Span<byte> destination)
    {
        BinaryPrimitives.WriteUInt32BigEndian(destination, next);
        next += 0x1000;
    }
}

/// <summary>A flow whose sends fail, as a socket that was closed does.</summary>
internal sealed class ThrowingSendFlow : IDatagramFlow
{
    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 51820);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 40000);

    public ReadOnlyMemory<byte> FirstDatagram => default;

    public ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken) => throw new IOException("The socket was closed.");

    public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// A WireGuard client for the tunnel's tests: it handshakes by the library's initiator (BL-2705), seals IPv4 packets into type 4 messages and
/// opens what the peer sent back, and it writes and reads TCP in IPv4 with the library's own writers.
/// </summary>
internal sealed class TunnelClient(
    WireGuardTunnel tunnel,
    byte privateFill,
    IPAddress innerAddress,
    ManualTimeProvider clock,
    RecordingExchangeLog log,
    RecordingSurlEventPublisher events,
    IFaultPlan? faults = null)
{
    public const uint ClientIndex = 0x01020304;
    public static readonly IPAddress TunnelAddress = IPAddress.Parse("10.77.0.1");

    private NoiseTransportKeys? keys;
    private uint peerIndex;
    private ulong counter;
    private int consumed;
    private ushort identification;

    public ScriptedDatagramFlow Flow { get; init; } = new([]);

    public byte[] PublicKey => WireGuardTestKit.Initiator(privateFill, tunnel.Server.PublicKey).StaticPublicKey;

    public uint PeerIndex => peerIndex;

    /// <summary>A 20-byte IPv4 header and nothing else, as a stand-in for a packet the tunnel sends.</summary>
    public static byte[] SamplePacket()
    {
        byte[] packet = new byte[20];
        packet[0] = 0x45;
        packet[3] = 20;

        return packet;
    }

    public async Task HandshakeAsync()
    {
        var initiator = WireGuardTestKit.Initiator(privateFill, tunnel.Server.PublicKey, ephemeralStart: (byte)(100 + privateFill));
        byte[] initiation = WireGuardTestKit.Initiation(initiator, clock.GetUtcNow(), ClientIndex, tunnel.Server.PublicKey);
        await tunnel.Server.AnswerAsync(initiation, Flow, Context());
        byte[] response = Flow.Sent[^1];
        keys = initiator.ReadResponse(response.AsSpan(12, 48)).TransportKeys!;
        peerIndex = BinaryPrimitives.ReadUInt32LittleEndian(response.AsSpan(4));
        consumed = Flow.Sent.Count;
    }

    public ExchangeContext Context() => WireGuardTestKit.Context(log, events, faults, timeProvider: clock);

    public async Task<WireGuardTransportOutcome> SendIpAsync(byte[] packet) =>
        await tunnel.Server.ReceiveTransportAsync(Transport(packet), Flow, Context());

    public async Task<WireGuardTransportOutcome> SendTcpAsync(IPAddress source, TcpSegment segment) =>
        await SendIpAsync(Ipv4PacketWriter.Write(
            new Ipv4Packet(source, TunnelAddress, Ipv4Protocols.Tcp, identification++, 64, TcpSegmentWriter.Write(segment, source, TunnelAddress))));

    public Task<WireGuardTransportOutcome> SendTcpAsync(TcpSegment segment) => SendTcpAsync(innerAddress, segment);

    /// <summary>The IPv4 packets the peer sent since the last call, opened under the client's receive key and cut to their length.</summary>
    public List<byte[]> TakePackets()
    {
        List<byte[]> packets = [];
        List<byte[]> sentSoFar = Flow.Sent;
        foreach (byte[] message in sentSoFar.Skip(consumed))
        {
            ulong messageCounter = BinaryPrimitives.ReadUInt64LittleEndian(message.AsSpan(8));
            byte[] padded = TestAead.OpenCounter(keys!.ReceiveKey, messageCounter, message[16..])!;
            packets.Add(padded[..BinaryPrimitives.ReadUInt16BigEndian(padded.AsSpan(2))]);
        }

        consumed = sentSoFar.Count;

        return packets;
    }

    /// <summary>The IPv6 packets the peer sent since the last call, opened under the client's receive key and cut to the length their payload length field gives.</summary>
    public List<byte[]> TakeIpv6Packets()
    {
        List<byte[]> packets = [];
        List<byte[]> sentSoFar = Flow.Sent;
        foreach (byte[] message in sentSoFar.Skip(consumed))
        {
            ulong messageCounter = BinaryPrimitives.ReadUInt64LittleEndian(message.AsSpan(8));
            byte[] padded = TestAead.OpenCounter(keys!.ReceiveKey, messageCounter, message[16..])!;
            packets.Add(padded[..(Ipv6PacketReader.HeaderLength + BinaryPrimitives.ReadUInt16BigEndian(padded.AsSpan(4)))]);
        }

        consumed = sentSoFar.Count;

        return packets;
    }

    /// <summary>The TCP segments among <see cref="TakePackets"/>.</summary>
    public List<TcpSegment> TakeSegments() =>
        [.. TakePackets().Select(packet => ParseSegment(packet))];

    public static TcpSegment ParseSegment(byte[] packet)
    {
        Ipv4Packet ip = Ipv4PacketReader.Read(packet).Packet!;

        return TcpSegmentReader.Read(ip.Payload.Span, ip.Source, ip.Destination).Segment!;
    }

    public byte[] Transport(byte[] packet)
    {
        byte[] padded = [.. packet, .. new byte[(16 - packet.Length % 16) % 16]];
        byte[] sealedPacket = TestAead.SealCounter(keys!.SendKey, counter, padded);
        byte[] header = new byte[16];
        header[0] = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), peerIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), counter++);

        return [.. header, .. sealedPacket];
    }
}
