using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The WireGuard peer's handshake (ADR-0219 decision 2; whitepaper section 5.4): it answers a type 1 initiation from an
/// allowed client with a type 2 response and keeps the session's keys and indexes. Anything else - a datagram of the wrong
/// length or type, a bad <c>mac1</c>, an unknown client, a replayed timestamp, a refusing fault - gets silence, as the
/// whitepaper says, and a note in the exchange log. A handshake that reaches the client's decrypted static key is published as
/// a <see cref="LoginJudgedEvent"/>. Under load (more than 16 initiations a second on the injected clock) an initiation without
/// a right <c>mac2</c> gets a type 3 cookie reply instead. Type 4 transport data opens under the session's key, passes the
/// replay window, confirms the key on its first message and hands its packet to the <see cref="IWireGuardPacketSink"/>; a session
/// is forgotten at <c>REJECT_AFTER_TIME</c> on the injected clock, and data with nothing sent back for <c>KEEPALIVE_TIMEOUT</c> (10 s, section 6.5) is answered by an empty keepalive. It is the datagram server of the <c>wireguard</c> scheme.
/// </summary>
public sealed class WireGuardProtocolServer : IDatagramProtocolServer
{
    /// <summary>The scheme this server answers.</summary>
    public const string Scheme = "wireguard";

    /// <summary>The <see cref="LoginJudgedEvent.Mechanism"/> of a handshake.</summary>
    public const string Mechanism = "noise-ikpsk2";

    /// <summary>The most clients one peer allows.</summary>
    public const int MaxPeers = 1024;

    /// <summary>The most sessions the peer keeps; the oldest is forgotten past it.</summary>
    public const int MaxSessions = 4096;

    /// <summary>The <see cref="FaultPoint.Command"/> of a transport data datagram that arrived.</summary>
    public const string ReceiveCommand = "receive";

    /// <summary>The <see cref="FaultPoint.Command"/> of a transport data datagram about to be sent.</summary>
    public const string SendCommand = "send";

    private readonly NoiseIkPsk2Responder responder;
    private readonly IWireGuardRandom random;
    private readonly byte[] ownMac1Key;
    private readonly Dictionary<string, WireGuardPeer> peers = [];
    private readonly WireGuardReplayGuard replayGuard = new();
    private readonly WireGuardSessionTable sessions;
    private readonly WireGuardCookies cookies;
    private readonly WireGuardLoadMeter loadMeter = new();
    private readonly IWireGuardPacketSink sink;

    /// <summary>Prepares a peer with its own static key and the clients it allows.</summary>
    /// <param name="privateKey">The peer's static private key, 32 bytes.</param>
    /// <param name="allowedPeers">The clients that may handshake; an unknown key is refused.</param>
    /// <param name="random">Where ephemeral keys and session indexes come from.</param>
    /// <exception cref="ArgumentException">The key is not 32 bytes, a client is listed twice, or there are more than <see cref="MaxPeers"/>.</exception>
    public WireGuardProtocolServer(byte[] privateKey, IEnumerable<WireGuardPeer> allowedPeers, IWireGuardRandom random)
        : this(privateKey, allowedPeers, random, DiscardingWireGuardPacketSink.Instance, MaxSessions)
    {
    }

    /// <summary>Prepares a peer that hands the packets it opens to <paramref name="packetSink"/>.</summary>
    /// <param name="privateKey">The peer's static private key, 32 bytes.</param>
    /// <param name="allowedPeers">The clients that may handshake; an unknown key is refused.</param>
    /// <param name="random">Where ephemeral keys, session indexes and cookie secrets come from.</param>
    /// <param name="packetSink">Where an opened IP packet goes.</param>
    /// <exception cref="ArgumentException">The key is not 32 bytes, a client is listed twice, or there are more than <see cref="MaxPeers"/>.</exception>
    public WireGuardProtocolServer(byte[] privateKey, IEnumerable<WireGuardPeer> allowedPeers, IWireGuardRandom random, IWireGuardPacketSink packetSink)
        : this(privateKey, allowedPeers, random, packetSink, MaxSessions)
    {
    }

    internal WireGuardProtocolServer(byte[] privateKey, IEnumerable<WireGuardPeer> allowedPeers, IWireGuardRandom random, int sessionCapacity)
        : this(privateKey, allowedPeers, random, DiscardingWireGuardPacketSink.Instance, sessionCapacity)
    {
    }

    internal WireGuardProtocolServer(
        byte[] privateKey, IEnumerable<WireGuardPeer> allowedPeers, IWireGuardRandom random, IWireGuardPacketSink packetSink, int sessionCapacity)
    {
        ArgumentNullException.ThrowIfNull(allowedPeers);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(packetSink);
        this.random = random;
        sink = packetSink;
        responder = new NoiseIkPsk2Responder(new WireGuardNoiseRandom(random), privateKey);
        ownMac1Key = WireGuardMessages.Mac1Key(responder.StaticPublicKey);
        cookies = new WireGuardCookies(random, responder.StaticPublicKey);
        sessions = new WireGuardSessionTable(sessionCapacity);
        foreach (WireGuardPeer peer in allowedPeers)
        {
            AllowPeer(peer);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Schemes { get; } = [Scheme];

    /// <summary>
    /// Whether a client whose key is not listed may handshake too (<c>--wireguard-accept-any-peer</c>, ADR-0219 decision 3): it has no preshared
    /// key, so only a client that uses none connects. <see langword="false"/> by default: an unlisted key is refused.
    /// </summary>
    public bool AcceptsAnyPeer { get; init; }

    /// <summary>This peer's static public key, which a client must be configured with.</summary>
    public byte[] PublicKey => responder.StaticPublicKey;

    /// <summary>The number of sessions held.</summary>
    internal int SessionCount => sessions.Count;

    /// <summary>Finds a session by the index this peer gave it.</summary>
    internal WireGuardSession? FindSession(uint localIndex) => sessions.Find(localIndex);

    /// <inheritdoc />
    public async Task ServeAsync(IDatagramFlow flow, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlyMemory<byte> datagram = flow.FirstDatagram;
        while (true)
        {
            if (await DropReasonAsync(datagram, flow, context).ConfigureAwait(false) is { } reason)
            {
                context.Log.Note($"WireGuard datagram dropped: {reason}.");
            }

            datagram = await flow.ReceiveAsync(context.CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Handles one datagram by its type and says why it was dropped, or <see langword="null"/> when it was answered or delivered.</summary>
    private async ValueTask<string?> DropReasonAsync(ReadOnlyMemory<byte> datagram, IDatagramFlow flow, ExchangeContext context)
    {
        if (datagram.Length > 0 && datagram.Span[0] == WireGuardMessages.TransportType)
        {
            WireGuardTransportOutcome received = await ReceiveTransportAsync(datagram, flow, context).ConfigureAwait(false);

            return received is WireGuardTransportOutcome.Delivered or WireGuardTransportOutcome.KeepaliveReceived ? null : received.ToString();
        }

        WireGuardInitiationOutcome outcome = await AnswerAsync(datagram, flow, context).ConfigureAwait(false);

        return outcome is WireGuardInitiationOutcome.Answered or WireGuardInitiationOutcome.CookieReplied ? null : outcome.ToString();
    }

    /// <summary>Judges one datagram and, when it is a valid initiation from an allowed client, sends the response on <paramref name="flow"/>.</summary>
    internal async ValueTask<WireGuardInitiationOutcome> AnswerAsync(ReadOnlyMemory<byte> datagram, IDatagramFlow flow, ExchangeContext context)
    {
        if (WireGuardMessages.RejectInitiationFrame(datagram.Span, ownMac1Key) is { } rejected)
        {
            return rejected;
        }

        DateTimeOffset now = context.TimeProvider.GetUtcNow();
        ExpireSessions(now, context);
        if (await AnswerUnderLoadAsync(datagram, flow, now, context).ConfigureAwait(false))
        {
            return WireGuardInitiationOutcome.CookieReplied;
        }

        NoiseInitiationResult initiation = responder.ReadInitiation(WireGuardMessages.InitiationPayloadOf(datagram.Span));
        if (initiation.Status != NoiseHandshakeStatus.Succeeded)
        {
            return WireGuardInitiationOutcome.NotAuthentic;
        }

        string account = Convert.ToBase64String(initiation.InitiatorStaticPublicKey);
        WireGuardPeer? client = FindClient(account, initiation.InitiatorStaticPublicKey);
        WireGuardInitiationOutcome? refusal = await RefuseAsync(client, account, initiation.Timestamp, context).ConfigureAwait(false);
        if (refusal is { } refused)
        {
            context.Events.Publish(new LoginJudgedEvent(context.ExchangeId, Scheme, account, Mechanism, false, refused == WireGuardInitiationOutcome.RefusedByFault));

            return refused;
        }

        (WireGuardSession session, byte[] noisePayload) = Respond(initiation, WireGuardMessages.SenderIndexOf(datagram.Span), client!, flow, context);
        context.Events.Publish(new LoginJudgedEvent(context.ExchangeId, Scheme, account, Mechanism, true, false));
        byte[] response = WireGuardMessages.BuildResponse(
            session.LocalIndex, session.RemoteIndex, noisePayload, session.PeerPublicKey);
        await flow.SendAsync(response, context.CancellationToken).ConfigureAwait(false);

        return WireGuardInitiationOutcome.Answered;
    }

    /// <summary>The listed client with this key; with <see cref="AcceptsAnyPeer"/>, an unlisted key's client has no preshared key and no address limit; otherwise <see langword="null"/>.</summary>
    private WireGuardPeer? FindClient(string account, byte[] publicKey) =>
        peers.GetValueOrDefault(account) ?? (AcceptsAnyPeer ? new WireGuardPeer(publicKey) : null);

    private async ValueTask<WireGuardInitiationOutcome?> RefuseAsync(WireGuardPeer? client, string account, byte[] timestamp, ExchangeContext context)
    {
        if (client is null)
        {
            return WireGuardInitiationOutcome.UnknownPeer;
        }

        var point = new FaultPoint(FaultStage.Login)
        {
            ExchangeId = context.ExchangeId,
            ListenUrl = ReportedListenUrl.Format(context.ListenUrl),
            Scheme = Scheme,
            Account = account,
        };
        if (await context.Faults.FindAsync(point, context.CancellationToken).ConfigureAwait(false) is { Kind: FaultKind.RefuseLogin } rule)
        {
            context.Events.Publish(new FaultAppliedEvent(rule.Id, rule.Kind, FaultStage.Login, context.ExchangeId, account));

            return WireGuardInitiationOutcome.RefusedByFault;
        }

        return replayGuard.TryTake(account, timestamp) ? null : WireGuardInitiationOutcome.ReplayedTimestamp;
    }

    private void AllowPeer(WireGuardPeer peer)
    {
        ArgumentNullException.ThrowIfNull(peer);
        if (peers.Count >= MaxPeers)
        {
            throw new ArgumentException($"A peer allows at most {MaxPeers} clients.", "allowedPeers");
        }

        if (!peers.TryAdd(Convert.ToBase64String(peer.PublicKey), peer))
        {
            throw new ArgumentException("A client is listed twice.", "allowedPeers");
        }
    }

    private (WireGuardSession Session, byte[] NoisePayload) Respond(
        NoiseInitiationResult initiation, uint remoteIndex, WireGuardPeer peer, IDatagramFlow flow, ExchangeContext context)
    {
        NoiseHandshakeResult answer = initiation.Respond(peer.PresharedKey);
        (WireGuardSession session, WireGuardSession? evicted) = sessions.Add(
            random,
            localIndex => new WireGuardSession(
                localIndex,
                remoteIndex,
                initiation.InitiatorStaticPublicKey,
                answer.TransportKeys!,
                context.TimeProvider.GetUtcNow(),
                new WireGuardReplyPath(flow, context)));
        PublishEnded(evicted, context);

        return (session, answer.Message);
    }

    /// <summary>
    /// Under load, answers an initiation whose <c>mac2</c> is not right with a cookie reply and says so; otherwise notes the
    /// initiation as taken (whitepaper section 5.3).
    /// </summary>
    private async ValueTask<bool> AnswerUnderLoadAsync(ReadOnlyMemory<byte> initiation, IDatagramFlow flow, DateTimeOffset now, ExchangeContext context)
    {
        if (!loadMeter.IsUnderLoad(now))
        {
            loadMeter.Take(now);

            return false;
        }

        if (cookies.IsMac2Right(initiation.Span, flow.RemoteEndPoint, now))
        {
            return false;
        }

        await flow.SendAsync(cookies.BuildReply(initiation.Span, flow.RemoteEndPoint, now), context.CancellationToken).ConfigureAwait(false);

        return true;
    }

    /// <summary>
    /// Opens one type 4 transport data message (whitepaper section 5.4.6): finds the session by its receiver index, opens the
    /// packet under the receive key, takes the counter through the replay window, confirms the session's key and hands a
    /// packet that is not empty to the sink. An empty packet is a keepalive.
    /// </summary>
    internal async ValueTask<WireGuardTransportOutcome> ReceiveTransportAsync(ReadOnlyMemory<byte> datagram, IDatagramFlow flow, ExchangeContext context)
    {
        if (!WireGuardMessages.IsTransportFrame(datagram.Span))
        {
            return WireGuardTransportOutcome.NotTransportData;
        }

        if (await IsDroppedByFaultAsync(ReceiveCommand, context).ConfigureAwait(false))
        {
            return WireGuardTransportOutcome.DroppedByFault;
        }

        ExpireSessions(context.TimeProvider.GetUtcNow(), context);
        if (sessions.Find(WireGuardMessages.ReceiverIndexOf(datagram.Span)) is not { } session)
        {
            return WireGuardTransportOutcome.UnknownSession;
        }

        ulong counter = WireGuardMessages.CounterOf(datagram.Span);
        byte[]? payload = WireGuardAead.Open(session.TransportKeys.ReceiveKey, counter, WireGuardMessages.TransportPayloadOf(datagram.Span), []);
        if (payload is null)
        {
            return WireGuardTransportOutcome.BadTag;
        }

        byte[] packet = WireGuardPacketPadding.Trim(payload);
        if (!session.TryTakeReceived(counter, packet.Length))
        {
            return WireGuardTransportOutcome.CounterRefused;
        }

        session.ReplyPath = new WireGuardReplyPath(flow, context);
        ConfirmKey(session, context);
        if (packet.Length == 0)
        {
            return WireGuardTransportOutcome.KeepaliveReceived;
        }

        session.ArmKeepalive(context.TimeProvider, WireGuardLimits.KeepaliveTimeout, () => _ = SendKeepaliveAsync(session));
        await sink.ReceivePacketAsync(session.PeerPublicKey, packet, context.CancellationToken).ConfigureAwait(false);

        return WireGuardTransportOutcome.Delivered;
    }

    /// <summary>
    /// Seals one IP packet, padded to a multiple of 16 bytes, for the client whose newest confirmed session is still within
    /// <c>REJECT_AFTER_TIME</c>, and sends it on the flow of that session's last authenticated datagram. An empty packet is a keepalive.
    /// </summary>
    internal async ValueTask<WireGuardSendOutcome> SendPacketAsync(byte[] peerPublicKey, ReadOnlyMemory<byte> packet, CancellationToken cancellationToken)
    {
        if (sessions.FindCurrent(Convert.ToBase64String(peerPublicKey)) is not { } session)
        {
            return WireGuardSendOutcome.NoSession;
        }

        WireGuardReplyPath path = session.ReplyPath;
        DateTimeOffset now = path.Context.TimeProvider.GetUtcNow();
        ExpireSessions(now, path.Context);
        if (now - session.CreatedAt >= WireGuardLimits.RejectAfterTime)
        {
            return WireGuardSendOutcome.NoSession;
        }

        if (!session.TryTakeSendCounter(packet.Length, out ulong counter))
        {
            return WireGuardSendOutcome.CounterExhausted;
        }

        if (await IsDroppedByFaultAsync(SendCommand, path.Context).ConfigureAwait(false))
        {
            return WireGuardSendOutcome.DroppedByFault;
        }

        session.CancelKeepalive();
        byte[] sealedPacket = WireGuardAead.Seal(session.TransportKeys.SendKey, counter, WireGuardPacketPadding.Pad(packet.Span), []);
        await path.Flow.SendAsync(WireGuardMessages.BuildTransport(session.RemoteIndex, counter, sealedPacket), cancellationToken).ConfigureAwait(false);

        return WireGuardSendOutcome.Sent;
    }

    /// <summary>
    /// Sends the passive keepalive (whitepaper section 6.5) when the timer ran out with nothing sent since the data arrived. A send that fails is a
    /// lost keepalive, which the next data message makes up for, so it is not raised.
    /// </summary>
    internal async Task SendKeepaliveAsync(WireGuardSession session)
    {
        if (!session.CancelKeepalive())
        {
            return;
        }

        try
        {
            await SendPacketAsync(session.PeerPublicKey, ReadOnlyMemory<byte>.Empty, session.ReplyPath.Context.CancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// Forgets every session, as the instance stopping or a reset does, and publishes each confirmed one as ended (ADR-0219 decision 6).
    /// A client's next datagram is ignored until it handshakes again.
    /// </summary>
    public void EndSessions()
    {
        foreach (WireGuardSession ended in sessions.RemoveAll())
        {
            PublishEnded(ended, ended.ReplyPath.Context);
        }
    }

    /// <summary>
    /// Asks the exchange's fault plan at a transport data datagram (ADR-0219 decision 6): a <c>delay</c> rule holds it on the injected clock,
    /// a <c>drop</c> rule discards it, and both publish a <see cref="FaultAppliedEvent"/>. Rules are scoped with <c>stage=command</c> and the
    /// command <c>receive</c> or <c>send</c>.
    /// </summary>
    private static async ValueTask<bool> IsDroppedByFaultAsync(string command, ExchangeContext context)
    {
        var point = new FaultPoint(FaultStage.Command)
        {
            ExchangeId = context.ExchangeId,
            ListenUrl = ReportedListenUrl.Format(context.ListenUrl),
            Scheme = Scheme,
            Command = command,
        };
        FaultRule? rule = await CommandStageFaults.FindAndApplyAsync(context, point, command).ConfigureAwait(false);

        return rule is { Kind: FaultKind.Drop };
    }

    /// <summary>Confirms the session's key on its first authenticated data message and publishes it as established or rekeyed.</summary>
    private void ConfirmKey(WireGuardSession session, ExchangeContext context)
    {
        if (sessions.Confirm(session) is not { } confirmation)
        {
            return;
        }

        string state = confirmation.Replaced is null ? TunnelSessionEvent.Established : TunnelSessionEvent.Rekeyed;
        context.Events.Publish(session.ToEvent(state, context.ExchangeId, Scheme));
        foreach (WireGuardSession dropped in confirmation.Dropped)
        {
            PublishEnded(dropped, context);
        }
    }

    /// <summary>Forgets the sessions past <c>REJECT_AFTER_TIME</c> and publishes each confirmed one as ended.</summary>
    private void ExpireSessions(DateTimeOffset now, ExchangeContext context)
    {
        foreach (WireGuardSession expired in sessions.RemoveExpired(now, WireGuardLimits.RejectAfterTime))
        {
            PublishEnded(expired, context);
        }
    }

    private static void PublishEnded(WireGuardSession? session, ExchangeContext context)
    {
        if (session is { IsConfirmed: true })
        {
            context.Events.Publish(session.ToEvent(TunnelSessionEvent.Ended, context.ExchangeId, Scheme));
        }
    }
}
