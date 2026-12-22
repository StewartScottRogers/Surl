using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// What the peer keeps of an answered handshake: the index it gave (<see cref="LocalIndex"/>, which the client writes as the
/// receiver index of its data messages), the index the client gave, the client's public key, the transport keys, the replay window
/// of what arrived, the counter of what is sent and the counters the <see cref="TunnelSessionEvent"/> reports. It lives in memory
/// only and is never published but as those counters.
/// </summary>
internal sealed class WireGuardSession(
    uint localIndex,
    uint remoteIndex,
    byte[] peerPublicKey,
    NoiseTransportKeys transportKeys,
    DateTimeOffset createdAt,
    WireGuardReplyPath replyPath)
{
    private readonly WireGuardReplayWindow window = new();
    private readonly Lock gate = new();
    private ulong nextSendCounter;
    private long packetsReceived;
    private long packetsSent;
    private long bytesReceived;
    private long bytesSent;
    private ITimer? keepaliveTimer;
    private bool isEnded;

    /// <summary>The sender index of the peer's response.</summary>
    public uint LocalIndex { get; } = localIndex;

    /// <summary>The sender index of the client's initiation.</summary>
    public uint RemoteIndex { get; } = remoteIndex;

    /// <summary>The client's static public key.</summary>
    public byte[] PeerPublicKey { get; } = peerPublicKey;

    /// <summary>The client's static public key in base64, which names it in events and in the table.</summary>
    public string PeerKey { get; } = Convert.ToBase64String(peerPublicKey);

    /// <summary>The keys derived by the handshake, named for this side.</summary>
    public NoiseTransportKeys TransportKeys { get; } = transportKeys;

    /// <summary>The injected clock's time when the response was made.</summary>
    public DateTimeOffset CreatedAt { get; } = createdAt;

    /// <summary>The order the table took the session in; the newer the session, the larger.</summary>
    public long Sequence { get; internal set; }

    /// <summary>Whether a data message has proved the client holds the key (whitepaper section 5.4.4).</summary>
    public bool IsConfirmed { get; internal set; }

    /// <summary>Where the session sends; the flow of the last authenticated datagram.</summary>
    public WireGuardReplyPath ReplyPath { get; set; } = replyPath;

    /// <summary>The counter the next message sent will carry. Settable so a test can reach the message limit without sending 2^64 messages.</summary>
    internal ulong NextSendCounter
    {
        get
        {
            lock (gate)
            {
                return nextSendCounter;
            }
        }

        set
        {
            lock (gate)
            {
                nextSendCounter = value;
            }
        }
    }

    /// <summary>Takes a received message's counter and counts it; false when the replay window refuses it.</summary>
    public bool TryTakeReceived(ulong counter, int packetLength)
    {
        lock (gate)
        {
            if (!window.TryTake(counter))
            {
                return false;
            }

            packetsReceived++;
            bytesReceived += packetLength;

            return true;
        }
    }

    /// <summary>Takes the counter for the next message to send; false once <see cref="WireGuardLimits.RejectAfterMessages"/> is reached.</summary>
    public bool TryTakeSendCounter(int packetLength, out ulong counter)
    {
        lock (gate)
        {
            counter = nextSendCounter;
            if (counter >= WireGuardLimits.RejectAfterMessages)
            {
                return false;
            }

            nextSendCounter++;
            packetsSent++;
            bytesSent += packetLength;

            return true;
        }
    }

    /// <summary>
    /// Starts the passive keepalive timer (whitepaper section 6.5) unless it already runs or the session has ended; it fires <paramref name="whenDue"/> once,
    /// <paramref name="due"/> after now on <paramref name="clock"/>, unless <see cref="CancelKeepalive"/> or <see cref="End"/> comes first.
    /// </summary>
    public void ArmKeepalive(TimeProvider clock, TimeSpan due, Action whenDue)
    {
        lock (gate)
        {
            if (keepaliveTimer is not null || isEnded)
            {
                return;
            }

            keepaliveTimer = clock.CreateTimer(_ => whenDue(), null, due, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Stops the keepalive timer and says whether it was running (so a timer that fires after a send finds nothing to do).</summary>
    public bool CancelKeepalive()
    {
        lock (gate)
        {
            ITimer? running = keepaliveTimer;
            keepaliveTimer = null;
            running?.Dispose();

            return running is not null;
        }
    }

    /// <summary>Ends the session for good: its keepalive timer stops and none is armed again.</summary>
    public void End()
    {
        lock (gate)
        {
            isEnded = true;
        }

        CancelKeepalive();
    }

    /// <summary>The event that says the session is in <paramref name="state"/>, with its counters now.</summary>
    public TunnelSessionEvent ToEvent(string state, long? exchangeId, string scheme)
    {
        lock (gate)
        {
            return new TunnelSessionEvent(exchangeId, scheme, PeerKey, state, packetsReceived, packetsSent, bytesReceived, bytesSent);
        }
    }
}
