using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>
/// One TCP connection that a peer opened toward a listened port (RFC 9293 section 3.10). Every method runs under the stack's lock,
/// segments are handled in order only, and nothing is retransmitted yet (ADR-0219 decision 4; BL-2710 adds it).
/// </summary>
internal sealed class TcpConnection : IConnection
{
    private const int DefaultSendSegmentSize = 536;
    private const int MinimumSendSegmentSize = 64;

    private readonly TcpStack stack;
    private readonly TunnelTcpListener listener;
    private readonly IPEndPoint remoteEndPoint;
    private readonly IPEndPoint localEndPoint;
    private readonly ByteQueue receiveBuffer;
    private readonly ByteQueue sendBuffer;
    private readonly ChangeSignal changed = new();
    private readonly uint initialSendSequence;
    private readonly uint initialReceiveSequence;
    private readonly int sendSegmentSize;
    private readonly int ourSegmentSize;

    private TcpConnectionState state = TcpConnectionState.SynReceived;
    private uint sendUnacknowledged;
    private uint sendNext;
    private uint sendWindow;
    private uint receiveNext;
    private int lastAdvertisedWindow;
    private bool finQueued;
    private bool finSent;
    private bool finReceived;
    private bool failed;
    private long timeWaitStarted;

    internal TcpConnection(TcpStack stack, TunnelTcpListener listener, IPEndPoint localEndPoint, IPEndPoint remoteEndPoint, TcpSegment syn, uint initialSendSequence, int ourSegmentSize)

    {
        this.stack = stack;
        this.listener = listener;
        this.localEndPoint = localEndPoint;
        this.remoteEndPoint = remoteEndPoint;
        this.initialSendSequence = initialSendSequence;
        this.ourSegmentSize = ourSegmentSize;
        initialReceiveSequence = syn.Sequence;
        receiveNext = syn.Sequence + 1;
        sendUnacknowledged = initialSendSequence;
        sendNext = initialSendSequence + 1;
        sendWindow = syn.Window;
        sendSegmentSize = Math.Clamp(syn.MaxSegmentSize ?? DefaultSendSegmentSize, MinimumSendSegmentSize, ourSegmentSize);
        receiveBuffer = new ByteQueue(stack.Limits.BufferBytes);
        sendBuffer = new ByteQueue(stack.Limits.BufferBytes);
        SendSynAck();
    }

    /// <inheritdoc />
    public EndPoint LocalEndPoint => localEndPoint;

    /// <inheritdoc />
    public EndPoint RemoteEndPoint => remoteEndPoint;

    /// <inheritdoc />
    public TlsSession? TlsSession => null;

    /// <summary>Whether the connection waits out TIME-WAIT and that wait is over.</summary>
    internal bool IsExpiredTimeWait => state == TcpConnectionState.TimeWait && stack.TimeProvider.GetElapsedTime(timeWaitStarted) >= stack.Limits.EffectiveTimeWait;

    /// <summary>Whether <paramref name="segment"/> is a new SYN that may take the place of this connection in TIME-WAIT (RFC 6191: its sequence is past what was received).</summary>
    internal bool IsReplacedBy(TcpSegment segment) =>
        state == TcpConnectionState.TimeWait
        && segment.Flags.HasFlag(TcpFlags.Syn)
        && !segment.Flags.HasFlag(TcpFlags.Ack)
        && (int)(segment.Sequence - receiveNext) > 0;

    /// <inheritdoc />
    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (buffer.IsEmpty)
        {
            throw new ArgumentException("The buffer must not be empty.", nameof(buffer));
        }

        while (true)
        {
            Task wait;
            lock (stack.Gate)
            {
                ThrowIfFailed();
                if (receiveBuffer.Count > 0)
                {
                    return TakeReceived(buffer.Span);
                }

                if (finReceived)
                {
                    return 0;
                }

                wait = changed.Next;
            }

            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        while (true)
        {
            Task wait;
            lock (stack.Gate)
            {
                ThrowIfFailed();
                if (finQueued)
                {
                    throw new InvalidOperationException("Writes were already completed.");
                }

                bytes = bytes[sendBuffer.Enqueue(bytes.Span)..];
                Transmit();
                if (bytes.IsEmpty)
                {
                    return;
                }

                wait = changed.Next;
            }

            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    /// <remarks>Returns once the FIN is queued behind the data; it leaves as soon as the peer's window lets the data out.</remarks>
    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        lock (stack.Gate)
        {
            ThrowIfFailed();
            QueueFin();
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public void Abort()
    {
        lock (stack.Gate)
        {
            if (!failed)
            {
                Send(Build(TcpFlags.Rst | TcpFlags.Ack, sendNext));
                Fail();
            }
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        lock (stack.Gate)
        {
            if (!failed)
            {
                QueueFin();
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always: a tunnel connection cannot upgrade to TLS yet (ADR-0219 decision 5).</exception>
    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("A tunnel connection cannot upgrade to TLS yet (ADR-0219 decision 5).");

    /// <summary>Handles one segment for this connection's four-tuple.</summary>
    internal TunnelReceiveOutcome Process(TcpSegment segment) => state switch
    {
        TcpConnectionState.SynReceived => ProcessSynReceived(segment),
        TcpConnectionState.TimeWait => ProcessTimeWait(segment),
        _ => ProcessSynchronized(segment),
    };

    private TunnelReceiveOutcome ProcessSynReceived(TcpSegment segment)
    {
        if (segment.Flags.HasFlag(TcpFlags.Rst))
        {
            return segment.Sequence == receiveNext ? Fail(TunnelReceiveOutcome.TcpConnectionReset) : TunnelReceiveOutcome.TcpOutsideWindowDropped;
        }

        if (segment.Flags.HasFlag(TcpFlags.Syn))
        {
            return RepeatSynAck(segment);
        }

        if (!segment.Flags.HasFlag(TcpFlags.Ack))
        {
            return TunnelReceiveOutcome.TcpDropped;
        }

        if (segment.Acknowledgement != initialSendSequence + 1)
        {
            Send(new TcpSegment((ushort)localEndPoint.Port, (ushort)remoteEndPoint.Port, segment.Acknowledgement, 0, TcpFlags.Rst, 0, null, default));
            return TunnelReceiveOutcome.TcpResetSent;
        }

        return Establish(segment);
    }

    private TunnelReceiveOutcome RepeatSynAck(TcpSegment syn)
    {
        var isOurSyn = syn.Sequence == initialReceiveSequence && !syn.Flags.HasFlag(TcpFlags.Ack);
        if (isOurSyn)
        {
            SendSynAck();
        }

        return isOurSyn ? TunnelReceiveOutcome.TcpSynAckSent : TunnelReceiveOutcome.TcpDropped;
    }

    private TunnelReceiveOutcome Establish(TcpSegment finalAck)
    {
        state = TcpConnectionState.Established;
        sendUnacknowledged = finalAck.Acknowledgement;
        sendWindow = finalAck.Window;
        if (!listener.TryEnqueue(this))
        {
            Send(Build(TcpFlags.Rst | TcpFlags.Ack, sendNext));
            return Fail(TunnelReceiveOutcome.TcpResetSent);
        }

        ProcessSynchronized(finalAck);
        return TunnelReceiveOutcome.TcpConnectionEstablished;
    }

    private TunnelReceiveOutcome ProcessTimeWait(TcpSegment segment)
    {
        var isRepeatedFin = segment.Flags.HasFlag(TcpFlags.Fin) && !segment.Flags.HasFlag(TcpFlags.Rst) && !segment.Flags.HasFlag(TcpFlags.Syn);
        if (!isRepeatedFin)
        {
            return TunnelReceiveOutcome.TcpDropped;
        }

        SendAck();
        timeWaitStarted = stack.TimeProvider.GetTimestamp();
        return TunnelReceiveOutcome.TcpSegmentAccepted;
    }

    private TunnelReceiveOutcome ProcessSynchronized(TcpSegment segment)
    {
        if (segment.Flags.HasFlag(TcpFlags.Rst))
        {
            return ProcessReset(segment);
        }

        if (segment.Flags.HasFlag(TcpFlags.Syn))
        {
            return AcknowledgeAndReport(TunnelReceiveOutcome.TcpChallengeAckSent);
        }

        if (!IsAcceptable(segment))
        {
            return AcknowledgeAndReport(TunnelReceiveOutcome.TcpOutsideWindowDropped);
        }

        if (!segment.Flags.HasFlag(TcpFlags.Ack))
        {
            return TunnelReceiveOutcome.TcpDropped;
        }

        if (!AcceptAcknowledgement(segment))
        {
            return AcknowledgeAndReport(TunnelReceiveOutcome.TcpOutsideWindowDropped);
        }

        if (segment.SequenceLength > 0 && (int)(segment.Sequence - receiveNext) > 0)
        {
            Transmit();
            return AcknowledgeAndReport(TunnelReceiveOutcome.TcpOutOfOrderDropped);
        }

        AcceptText(segment);
        Transmit();
        return TunnelReceiveOutcome.TcpSegmentAccepted;
    }

    private TunnelReceiveOutcome ProcessReset(TcpSegment segment)
    {
        var ahead = (long)(int)(segment.Sequence - receiveNext);
        if (ahead == 0)
        {
            return Fail(TunnelReceiveOutcome.TcpConnectionReset);
        }

        var inWindow = ahead > 0 && ahead < receiveBuffer.Free;
        return inWindow ? AcknowledgeAndReport(TunnelReceiveOutcome.TcpChallengeAckSent) : TunnelReceiveOutcome.TcpOutsideWindowDropped;
    }

    /// <summary>The acceptability test of RFC 9293 section 3.4: does any part of the segment fall in the receive window?</summary>
    private bool IsAcceptable(TcpSegment segment)
    {
        var ahead = (long)(int)(segment.Sequence - receiveNext);
        long window = receiveBuffer.Free;
        if (segment.SequenceLength == 0)
        {
            return window == 0 ? ahead == 0 : ahead >= 0 && ahead < window;
        }

        var last = ahead + segment.SequenceLength - 1;
        return window > 0 && ((ahead >= 0 && ahead < window) || (last >= 0 && last < window));
    }

    /// <summary>Takes in the acknowledgement and window of a segment; false when it acknowledges what was never sent.</summary>
    private bool AcceptAcknowledgement(TcpSegment segment)
    {
        if ((int)(segment.Acknowledgement - sendNext) > 0)
        {
            return false;
        }

        var advance = (int)(segment.Acknowledgement - sendUnacknowledged);
        if (advance >= 0)
        {
            sendWindow = segment.Window;
        }

        if (advance > 0)
        {
            Acknowledge(segment.Acknowledgement, advance);
        }

        return true;
    }

    private void Acknowledge(uint acknowledgement, int advance)
    {
        var finAcknowledged = finSent && acknowledgement == sendNext;
        sendBuffer.Discard(advance - (finAcknowledged ? 1 : 0));
        sendUnacknowledged = acknowledgement;
        if (finAcknowledged)
        {
            AdvanceAfterOurFinAcknowledged();
        }

        changed.Pulse();
    }

    private void AdvanceAfterOurFinAcknowledged()
    {
        if (state == TcpConnectionState.FinWait1)
        {
            state = TcpConnectionState.FinWait2;
        }
        else if (state == TcpConnectionState.Closing)
        {
            EnterTimeWait();
        }
        else
        {
            state = TcpConnectionState.Closed;
            stack.Remove(this);
        }
    }

    private void AcceptText(TcpSegment segment)
    {
        if (finReceived)
        {
            return;
        }

        var accepted = AcceptPayload(segment);
        var finAccepted = segment.Flags.HasFlag(TcpFlags.Fin) && receiveNext == segment.Sequence + (uint)segment.Payload.Length;
        if (finAccepted)
        {
            AcceptFin();
        }

        if (accepted > 0 || finAccepted)
        {
            SendAck();
            changed.Pulse();
        }
    }

    /// <summary>Queues the part of the payload that is next in order (the front of a retransmission already received is cut off).</summary>
    private int AcceptPayload(TcpSegment segment)
    {
        var skip = (int)(receiveNext - segment.Sequence);
        if (skip < 0 || skip >= segment.Payload.Length)
        {
            return 0;
        }

        var take = Math.Min(segment.Payload.Length - skip, receiveBuffer.Free);
        receiveBuffer.Enqueue(segment.Payload.Span.Slice(skip, take));
        receiveNext += (uint)take;
        return take;
    }

    private void AcceptFin()
    {
        receiveNext++;
        finReceived = true;
        if (state == TcpConnectionState.FinWait1)
        {
            state = TcpConnectionState.Closing;
        }
        else if (state == TcpConnectionState.FinWait2)
        {
            EnterTimeWait();
        }
        else
        {
            state = TcpConnectionState.CloseWait;
        }
    }

    private void EnterTimeWait()
    {
        state = TcpConnectionState.TimeWait;
        timeWaitStarted = stack.TimeProvider.GetTimestamp();
    }

    private void QueueFin()
    {
        if (!finQueued)
        {
            finQueued = true;
            Transmit();
        }
    }

    /// <summary>Sends the data the peer's window and the segment size allow, then the FIN once all data has left.</summary>
    private void Transmit()
    {
        int size;
        while ((size = NextSegmentSize()) > 0)
        {
            var inFlight = (int)(sendNext - sendUnacknowledged);
            var data = new byte[size];
            sendBuffer.Peek(inFlight, data);
            Send(Build(TcpFlags.Psh | TcpFlags.Ack, sendNext, data));
            sendNext += (uint)size;
        }

        if (finQueued && !finSent && sendBuffer.Count == (int)(sendNext - sendUnacknowledged))
        {
            SendFin();
        }
    }

    private int NextSegmentSize()
    {
        if (finSent)
        {
            return 0;
        }

        var inFlight = (int)(sendNext - sendUnacknowledged);
        var unsent = sendBuffer.Count - inFlight;
        var room = (long)sendWindow - inFlight;
        return (int)Math.Min(Math.Min(unsent, room), sendSegmentSize);
    }

    private void SendFin()
    {
        Send(Build(TcpFlags.Fin | TcpFlags.Ack, sendNext));
        sendNext++;
        finSent = true;
        state = state == TcpConnectionState.CloseWait ? TcpConnectionState.LastAck : TcpConnectionState.FinWait1;
    }

    private int TakeReceived(Span<byte> destination)
    {
        var taken = receiveBuffer.Dequeue(destination);
        if (lastAdvertisedWindow == 0)
        {
            SendAck();
        }

        return taken;
    }

    private void SendSynAck() =>
        Send(Build(TcpFlags.Syn | TcpFlags.Ack, initialSendSequence, default, (ushort)ourSegmentSize));

    private void SendAck() => Send(Build(TcpFlags.Ack, sendNext));

    private TunnelReceiveOutcome AcknowledgeAndReport(TunnelReceiveOutcome outcome)
    {
        SendAck();
        return outcome;
    }

    private TcpSegment Build(TcpFlags flags, uint sequence, ReadOnlyMemory<byte> payload = default, ushort? maxSegmentSize = null)
    {
        lastAdvertisedWindow = receiveBuffer.Free;
        return new TcpSegment((ushort)localEndPoint.Port, (ushort)remoteEndPoint.Port, sequence, receiveNext, flags, (ushort)lastAdvertisedWindow, maxSegmentSize, payload);
    }

    private void Send(TcpSegment segment) => stack.Send(remoteEndPoint.Address, segment);

    private TunnelReceiveOutcome Fail(TunnelReceiveOutcome outcome)
    {
        Fail();
        return outcome;
    }

    private void Fail()
    {
        failed = true;
        state = TcpConnectionState.Closed;
        stack.Remove(this);
        changed.Pulse();
    }

    private void ThrowIfFailed()
    {
        if (failed)
        {
            throw new IOException("The tunnel connection was reset or aborted.");
        }
    }
}
