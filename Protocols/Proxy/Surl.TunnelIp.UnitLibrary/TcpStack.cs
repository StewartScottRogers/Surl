using System.Buffers.Binary;
using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>The passive-open TCP of a <see cref="TunnelEndpoint"/>: its listeners and its connection table (RFC 9293 sections 3.5, 3.6, 3.10).</summary>
internal sealed class TcpStack(IPAddress address, Action<IPAddress, TcpSegment> sendSegment, TimeProvider timeProvider, IIdentifierRandom random, int ourSegmentSize, TcpLimits limits)
{
    private readonly Dictionary<ushort, TunnelTcpListener> listeners = [];
    private readonly Dictionary<TcpConnectionKey, TcpConnection> connections = [];

    /// <summary>The one lock every connection and the table share; segment handling and the connection methods run under it.</summary>
    internal Lock Gate { get; } = new();

    internal TimeProvider TimeProvider => timeProvider;

    internal TcpLimits Limits => limits;

    internal TunnelTcpListener Listen(ushort port, ITlsStreamUpgrader? tlsUpgrader, ListenUrl? tlsListenUrl)
    {
        lock (Gate)
        {
            if (listeners.ContainsKey(port))
            {
                throw new InvalidOperationException($"TCP port {port} is already listened on.");
            }

            var listener = new TunnelTcpListener(this, port, limits.MaxPendingAccepts, tlsUpgrader, tlsListenUrl);
            listeners.Add(port, listener);
            return listener;
        }
    }

    internal void RemoveListener(ushort port)
    {
        lock (Gate)
        {
            listeners.Remove(port);
        }
    }

    internal void Remove(TcpConnection connection)
    {
        lock (Gate)
        {
            var stale = connections.Where(pair => ReferenceEquals(pair.Value, connection)).Select(pair => pair.Key).ToArray();
            foreach (var key in stale)
            {
                connections.Remove(key);
            }
        }
    }

    /// <summary>Resets every connection the table holds, accepted or still waiting to be accepted.</summary>
    internal void AbortAll()
    {
        lock (Gate)
        {
            foreach (var connection in connections.Values.ToArray())
            {
                connection.Abort();
            }
        }
    }

    internal void Send(IPAddress destination, TcpSegment segment) => sendSegment(destination, segment);

    /// <summary>Handles the TCP segment of one accepted IPv4 or IPv6 packet.</summary>
    internal TunnelReceiveOutcome Receive(IPAddress source, IPAddress destination, ReadOnlySpan<byte> segmentBytes)
    {
        var read = TcpSegmentReader.Read(segmentBytes, source, destination);
        if (read.Segment is not { } segment)
        {
            return read.Outcome == TcpReadOutcome.BadChecksum ? TunnelReceiveOutcome.TcpBadChecksum : TunnelReceiveOutcome.TcpSegmentMalformed;
        }

        lock (Gate)
        {
            var key = new TcpConnectionKey(source, segment.SourcePort, segment.DestinationPort);
            connections.TryGetValue(key, out var connection);
            if (connection is not null && (connection.IsExpiredTimeWait || connection.IsReplacedBy(segment)))
            {
                connections.Remove(key);
                connection = null;
            }

            return connection is null ? ProcessWithoutConnection(key, segment) : connection.Process(segment);
        }
    }

    /// <summary>RFC 9293 section 3.10.7.1 (CLOSED) and 3.10.7.2 (LISTEN): a SYN to a listened port opens a connection, anything else gets a reset.</summary>
    private TunnelReceiveOutcome ProcessWithoutConnection(TcpConnectionKey key, TcpSegment segment)
    {
        if (segment.Flags.HasFlag(TcpFlags.Rst))
        {
            return TunnelReceiveOutcome.TcpDropped;
        }

        if (segment.Flags.HasFlag(TcpFlags.Syn) && !segment.Flags.HasFlag(TcpFlags.Ack) && listeners.TryGetValue(key.LocalPort, out var listener))
        {
            return OpenConnection(key, segment, listener);
        }

        SendResetFor(key.RemoteAddress, segment);
        return TunnelReceiveOutcome.TcpResetSent;
    }

    private TunnelReceiveOutcome OpenConnection(TcpConnectionKey key, TcpSegment syn, TunnelTcpListener listener)
    {
        if (connections.Count >= limits.MaxConnections)
        {
            RemoveExpiredTimeWaits();
        }

        if (connections.Count >= limits.MaxConnections)
        {
            return TunnelReceiveOutcome.TcpConnectionLimitReached;
        }

        Span<byte> sequenceBytes = stackalloc byte[4];
        random.NextBytes(sequenceBytes);
        var connection = new TcpConnection(
            this,
            listener,
            new IPEndPoint(address, key.LocalPort),
            new IPEndPoint(key.RemoteAddress, key.RemotePort),
            syn,
            BinaryPrimitives.ReadUInt32BigEndian(sequenceBytes),
            ourSegmentSize);
        connections.Add(key, connection);
        return TunnelReceiveOutcome.TcpSynAckSent;
    }

    private void RemoveExpiredTimeWaits()
    {
        foreach (var pair in connections.Where(pair => pair.Value.IsExpiredTimeWait).ToArray())
        {
            connections.Remove(pair.Key);
        }
    }

    /// <summary>RFC 9293 section 3.10.7.1: a segment with ACK is answered by a reset at its acknowledgement number, one without by a reset-ACK that acknowledges it.</summary>
    private void SendResetFor(IPAddress remote, TcpSegment segment)
    {
        var reset = segment.Flags.HasFlag(TcpFlags.Ack)
            ? new TcpSegment(segment.DestinationPort, segment.SourcePort, segment.Acknowledgement, 0, TcpFlags.Rst, 0, null, default)
            : new TcpSegment(segment.DestinationPort, segment.SourcePort, 0, segment.Sequence + (uint)segment.SequenceLength, TcpFlags.Rst | TcpFlags.Ack, 0, null, default);
        sendSegment(remote, reset);
    }
}

/// <summary>Names a connection by what the peer's packets carry: its address and port and the port it dialled.</summary>
internal readonly record struct TcpConnectionKey(IPAddress RemoteAddress, ushort RemotePort, ushort LocalPort);
