using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>
/// One TCP connection that a peer opened toward a listened port (RFC 9293 section 3.10). Every method runs under the stack's lock.
/// Unacknowledged bytes are retransmitted on RFC 6298's timer, out-of-order data is held within the receive window, a zero peer window
/// is probed, and a connection is reset after the retry limit or a FIN-WAIT-2 that never ends (ADR-0219 decision 4). One timer from the
/// injected <see cref="TimeProvider"/> serves all of it: it is armed for whichever deadline is next (<see cref="Rearm"/>).
/// </summary>
internal sealed class TcpConnection : IConnection
{
    private const int DefaultSendSegmentSize = 536;
    private const int MinimumSendSegmentSize = 64;

    private enum TimerKind
    {
        Retransmit,
        Persist,
        FinWait2,
    }

    private readonly record struct TimerPlan(TimerKind Kind, long Started, TimeSpan Length);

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
    private readonly ReassemblyQueue reassembly = new();
    private readonly RetransmissionTimeout retransmissionTimeout = new();
    private ITimer? timer;
    private long retransmitStarted;
    private long? persistStarted;
    private long finWait2Started;
    private uint? pendingFinSequence;
    private uint? timedSequenceEnd;
    private long timedStarted;
    private int retransmissions;
    private bool peerAnswered;
    private bool handshakeRetransmitted;
    private int upgradeStarted;
    private int closeNotifySent;
    private Stream? secured;
    private Func<CancellationToken, Task>? sendCloseNotify;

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
        retransmitStarted = stack.TimeProvider.GetTimestamp();
        StartTiming(sendNext);
        Rearm();
    }

    /// <inheritdoc />
    public EndPoint LocalEndPoint => localEndPoint;

    /// <inheritdoc />
    public EndPoint RemoteEndPoint => remoteEndPoint;

    /// <inheritdoc />
    public TlsSession? TlsSession { get; private set; }

    /// <summary>Whether the connection waits out TIME-WAIT and that wait is over.</summary>
    internal bool IsExpiredTimeWait => state == TcpConnectionState.TimeWait && stack.TimeProvider.GetElapsedTime(timeWaitStarted) >= stack.Limits.EffectiveTimeWait;

    /// <summary>Whether <paramref name="segment"/> is a new SYN that may take the place of this connection in TIME-WAIT (RFC 6191: its sequence is past what was received).</summary>
    internal bool IsReplacedBy(TcpSegment segment) =>
        state == TcpConnectionState.TimeWait
        && segment.Flags.HasFlag(TcpFlags.Syn)
        && !segment.Flags.HasFlag(TcpFlags.Ack)
        && (int)(segment.Sequence - receiveNext) > 0;

    /// <summary>Waits until a read would not wait - bytes are queued or the peer's FIN is in - and takes nothing: the zero-length read a TLS stream starts with.</summary>
    internal async ValueTask WaitUntilReadableAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            Task wait;
            lock (stack.Gate)
            {
                ThrowIfFailed();
                if (receiveBuffer.Count > 0 || finReceived)
                {
                    return;
                }

                wait = changed.Next;
            }

            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Reads the in-order bytes of the connection itself: the TLS records once the connection is upgraded.</summary>
    internal async ValueTask<int> ReadRawAsync(Memory<byte> buffer, CancellationToken cancellationToken)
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

    /// <summary>Queues bytes on the connection itself: the TLS records once the connection is upgraded.</summary>
    internal async ValueTask WriteRawAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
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
                Rearm();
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
    /// <remarks>After an upgrade the bytes read are the plaintext of the TLS stream.</remarks>
    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        secured is null ? ReadRawAsync(buffer, cancellationToken) : secured.ReadAsync(buffer, cancellationToken);

    /// <inheritdoc />
    /// <remarks>After an upgrade the bytes written are the plaintext of the TLS stream.</remarks>
    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        secured is null ? WriteRawAsync(bytes, cancellationToken) : secured.WriteAsync(bytes, cancellationToken);

    /// <inheritdoc />
    /// <remarks>Returns once the FIN is queued behind the data (after the TLS close_notify on an upgraded connection); it leaves as soon as the peer's window lets the data out.</remarks>
    public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        lock (stack.Gate)
        {
            ThrowIfFailed();
        }

        if (secured is not null)
        {
            await SendCloseNotifyOnceAsync(cancellationToken).ConfigureAwait(false);
        }

        lock (stack.Gate)
        {
            ThrowIfFailed();
            QueueFin();
        }
    }

    /// <inheritdoc />
    public void Abort()
    {
        lock (stack.Gate)
        {
            if (!failed)
            {
                SendResetAndFail();
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (secured is not null && !IsFailed)
        {
            await TryAsync(() => SendCloseNotifyOnceAsync(CancellationToken.None)).ConfigureAwait(false);
        }

        lock (stack.Gate)
        {
            if (!failed)
            {
                QueueFin();
            }
        }

        if (secured is not null)
        {
            await TryAsync(() => secured.DisposeAsync().AsTask()).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Runs the server TLS handshake over this connection's own bytes through the listener's <see cref="ITlsStreamUpgrader"/>; from then on
    /// <see cref="ReadAsync"/> and <see cref="WriteAsync"/> carry plaintext and the TLS records go through the tunnel.
    /// </remarks>
    /// <exception cref="NotSupportedException">The listener was given no upgrader.</exception>
    /// <exception cref="InvalidOperationException">The connection was already upgraded, or an upgrade is under way.</exception>
    /// <exception cref="TlsHandshakeException">The handshake failed.</exception>
    public async ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken)
    {
        if (listener.TlsUpgrader is not { } upgrader)
        {
            throw new NotSupportedException("This tunnel listener was given no TLS upgrader (ADR-0219 decision 5).");
        }

        var listenUrl = listener.TlsListenUrl!;
        if (Interlocked.Exchange(ref upgradeStarted, 1) == 1)
        {
            throw new InvalidOperationException("The tunnel connection was already upgraded to TLS or is being upgraded.");
        }

        var result = await upgrader.UpgradeAsync(new TcpConnectionStream(this), listenUrl, cancellationToken).ConfigureAwait(false);
        sendCloseNotify = result.SendCloseNotifyAsync;
        TlsSession = result.Session;
        secured = result.SecuredStream;

        return result.Session;
    }

    private bool IsFailed
    {
        get
        {
            lock (stack.Gate)
            {
                return failed;
            }
        }
    }

    private async Task SendCloseNotifyOnceAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref closeNotifySent, 1) == 0)
        {
            await sendCloseNotify!(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Runs a step of closing the TLS stream; a stream already cut off by a reset or by the FIN is not a failure of the close.</summary>
    private static async Task TryAsync(Func<Task> step)
    {
        try
        {
            await step().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or ObjectDisposedException)
        {
            // The connection is being closed; there is nobody left to tell.
        }
    }

    /// <summary>Handles one segment for this connection's four-tuple.</summary>
    internal TunnelReceiveOutcome Process(TcpSegment segment)
    {
        var outcome = state switch
        {
            TcpConnectionState.SynReceived => ProcessSynReceived(segment),
            TcpConnectionState.TimeWait => ProcessTimeWait(segment),
            _ => ProcessSynchronized(segment),
        };
        Rearm();
        return outcome;
    }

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
        MeasureRoundTrip(finalAck.Acknowledgement);
        if (handshakeRetransmitted)
        {
            retransmissionTimeout.RaiseAfterHandshakeRetransmission();
        }

        retransmissions = 0;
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

        var outOfOrder = segment.SequenceLength > 0 && (int)(segment.Sequence - receiveNext) > 0;
        AcceptText(segment);
        Transmit();
        return outOfOrder ? TunnelReceiveOutcome.TcpOutOfOrderQueued : TunnelReceiveOutcome.TcpSegmentAccepted;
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
        var windowWasClosed = sendWindow == 0;
        if (advance >= 0)
        {
            sendWindow = segment.Window;
            peerAnswered = true;
        }

        if (advance > 0)
        {
            Acknowledge(segment.Acknowledgement, advance);
        }

        if (windowWasClosed && sendWindow > 0 && sendNext != sendUnacknowledged)
        {
            RetransmitOutstanding();
        }

        return true;
    }

    private void Acknowledge(uint acknowledgement, int advance)
    {
        MeasureRoundTrip(acknowledgement);
        retransmissions = 0;
        retransmitStarted = stack.TimeProvider.GetTimestamp();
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
            finWait2Started = stack.TimeProvider.GetTimestamp();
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

    /// <summary>Takes in the data and FIN of a segment: what is next in order is queued, what is ahead of it is held, and an acknowledgement says how far the data runs.</summary>
    private void AcceptText(TcpSegment segment)
    {
        if (finReceived || segment.SequenceLength == 0)
        {
            return;
        }

        var before = receiveNext;
        AcceptPayload(segment);
        if (segment.Flags.HasFlag(TcpFlags.Fin))
        {
            pendingFinSequence = segment.Sequence + (uint)segment.Payload.Length;
        }

        receiveNext = reassembly.TakeInOrder(receiveNext, receiveBuffer);
        var finAccepted = pendingFinSequence == receiveNext;
        if (finAccepted)
        {
            AcceptFin();
        }

        SendAck();
        if (receiveNext != before || finAccepted)
        {
            changed.Pulse();
        }
    }

    /// <summary>Queues the part of the payload that is next in order (the front of a retransmission already received is cut off) or holds a payload that starts ahead.</summary>
    private void AcceptPayload(TcpSegment segment)
    {
        var ahead = (int)(segment.Sequence - receiveNext);
        if (ahead > 0)
        {
            reassembly.Add(receiveNext, receiveBuffer.Free, segment.Sequence, segment.Payload.Span);
            return;
        }

        var skip = -ahead;
        if (skip < segment.Payload.Length)
        {
            var take = Math.Min(segment.Payload.Length - skip, receiveBuffer.Free);
            receiveBuffer.Enqueue(segment.Payload.Span.Slice(skip, take));
            receiveNext += (uint)take;
        }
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
            Rearm();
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
            NoteNewSegmentSent(size);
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
        NoteNewSegmentSent(1);
        sendNext++;
        finSent = true;
        state = state == TcpConnectionState.CloseWait ? TcpConnectionState.LastAck : TcpConnectionState.FinWait1;
    }

    /// <summary>Notes that a segment of <paramref name="sequenceLength"/> new sequence numbers left: the retransmission timer starts if nothing was outstanding, and a round trip is timed if none is (RFC 6298 section 3, Karn's rule).</summary>
    private void NoteNewSegmentSent(int sequenceLength)
    {
        if (sendNext == sendUnacknowledged)
        {
            retransmitStarted = stack.TimeProvider.GetTimestamp();
        }

        if (timedSequenceEnd is null)
        {
            StartTiming(sendNext + (uint)sequenceLength);
        }
    }

    private void StartTiming(uint sequenceEnd)
    {
        timedSequenceEnd = sequenceEnd;
        timedStarted = stack.TimeProvider.GetTimestamp();
    }

    /// <summary>Takes a round-trip measurement when <paramref name="acknowledgement"/> covers the one segment being timed.</summary>
    private void MeasureRoundTrip(uint acknowledgement)
    {
        if (timedSequenceEnd is { } end && (int)(acknowledgement - end) >= 0)
        {
            retransmissionTimeout.Measure(stack.TimeProvider.GetElapsedTime(timedStarted));
            timedSequenceEnd = null;
        }
    }

    /// <summary>Sends everything unacknowledged again from the oldest byte (the SYN-ACK in SYN-RECEIVED), restarts the timer, and forgets the round trip being timed (Karn's rule).</summary>
    private void RetransmitOutstanding()
    {
        timedSequenceEnd = null;
        retransmitStarted = stack.TimeProvider.GetTimestamp();
        if (state == TcpConnectionState.SynReceived)
        {
            SendSynAck();
            return;
        }

        var dataInFlight = (int)(sendNext - sendUnacknowledged) - (finSent ? 1 : 0);
        for (var offset = 0; offset < dataInFlight; offset += sendSegmentSize)
        {
            var data = new byte[Math.Min(sendSegmentSize, dataInFlight - offset)];
            sendBuffer.Peek(offset, data);
            Send(Build(TcpFlags.Psh | TcpFlags.Ack, sendUnacknowledged + (uint)offset, data));
        }

        if (finSent)
        {
            Send(Build(TcpFlags.Fin | TcpFlags.Ack, sendNext - 1));
        }
    }

    /// <summary>Arms the timer for the deadline that is next, or stops it when nothing waits; a closed connection drops it.</summary>
    private void Rearm()
    {
        if (state == TcpConnectionState.Closed)
        {
            timer?.Dispose();
            timer = null;
            return;
        }

        if (CurrentPlan() is not { } plan)
        {
            timer!.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan); // the constructor armed it and only a closed connection drops it
            return;
        }

        var remaining = TimeSpan.FromTicks(Math.Max(0, (plan.Length - stack.TimeProvider.GetElapsedTime(plan.Started)).Ticks));
        timer ??= stack.TimeProvider.CreateTimer(OnTimer, null, remaining, Timeout.InfiniteTimeSpan);
        timer.Change(remaining, Timeout.InfiniteTimeSpan);
    }

    /// <summary>The deadline that is next: retransmission while anything is unacknowledged, the zero-window persist timer while data waits behind a closed window, the FIN-WAIT-2 limit; null when nothing waits.</summary>
    private TimerPlan? CurrentPlan()
    {
        var outstanding = sendNext != sendUnacknowledged;
        var persisting = !outstanding && sendWindow == 0 && sendBuffer.Count > 0;
        persistStarted = persisting ? persistStarted ?? stack.TimeProvider.GetTimestamp() : null;
        if (outstanding)
        {
            return new TimerPlan(TimerKind.Retransmit, retransmitStarted, retransmissionTimeout.Current);
        }

        if (persisting)
        {
            return new TimerPlan(TimerKind.Persist, persistStarted!.Value, retransmissionTimeout.Current);
        }

        return state == TcpConnectionState.FinWait2 ? new TimerPlan(TimerKind.FinWait2, finWait2Started, stack.Limits.EffectiveFinWait2Timeout) : null;
    }

    private void OnTimer(object? timerState)
    {
        lock (stack.Gate)
        {
            if (state != TcpConnectionState.Closed && CurrentPlan() is { } plan && stack.TimeProvider.GetElapsedTime(plan.Started) >= plan.Length)
            {
                Expire(plan.Kind);
            }

            Rearm();
        }
    }

    private void Expire(TimerKind kind)
    {
        if (kind == TimerKind.Retransmit)
        {
            OnRetransmissionTimeout();
        }
        else if (kind == TimerKind.Persist)
        {
            SendZeroWindowProbe();
        }
        else
        {
            SendResetAndFail();
        }
    }

    /// <summary>RFC 6298 section 5: backs the timeout off and retransmits, or resets the connection once the limit is spent; a peer that keeps answering a zero window is never given up on.</summary>
    private void OnRetransmissionTimeout()
    {
        var zeroWindowAnswered = sendWindow == 0 && peerAnswered;
        peerAnswered = false;
        if (!zeroWindowAnswered)
        {
            if (retransmissions >= stack.Limits.MaxRetransmissions)
            {
                SendResetAndFail();
                return;
            }

            retransmissions++;
        }

        handshakeRetransmitted |= state == TcpConnectionState.SynReceived;
        retransmissionTimeout.BackOff();
        RetransmitOutstanding();
    }

    /// <summary>RFC 9293 section 3.8.6.1: sends one byte of queued data into a closed window; the retransmission timer repeats it while the peer answers.</summary>
    private void SendZeroWindowProbe()
    {
        var probe = new byte[1];
        sendBuffer.Peek(0, probe);
        retransmissionTimeout.BackOff();
        peerAnswered = false;
        Send(Build(TcpFlags.Psh | TcpFlags.Ack, sendNext, probe));
        NoteNewSegmentSent(1);
        sendNext++;
    }

    private void SendResetAndFail()
    {
        Send(Build(TcpFlags.Rst | TcpFlags.Ack, sendNext));
        Fail();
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
        Rearm();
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
