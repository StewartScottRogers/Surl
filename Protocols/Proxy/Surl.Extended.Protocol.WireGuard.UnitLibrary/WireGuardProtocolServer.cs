using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The WireGuard peer's handshake (ADR-0219 decision 2; whitepaper section 5.4): it answers a type 1 initiation from an
/// allowed client with a type 2 response and keeps the session's keys and indexes. Anything else - a datagram of the wrong
/// length or type, a bad <c>mac1</c>, an unknown client, a replayed timestamp, a refusing fault - gets silence, as the
/// whitepaper says, and a note in the exchange log. A handshake that reaches the client's decrypted static key is published as
/// a <see cref="LoginJudgedEvent"/>. It is the datagram server of the <c>wireguard</c> scheme; transport data, cookies and
/// timers are later tasks' (BL-2707).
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

    private readonly NoiseIkPsk2Responder responder;
    private readonly IWireGuardRandom random;
    private readonly byte[] ownMac1Key;
    private readonly Dictionary<string, WireGuardPeer> peers = [];
    private readonly WireGuardReplayGuard replayGuard = new();
    private readonly WireGuardSessionTable sessions;

    /// <summary>Prepares a peer with its own static key and the clients it allows.</summary>
    /// <param name="privateKey">The peer's static private key, 32 bytes.</param>
    /// <param name="allowedPeers">The clients that may handshake; an unknown key is refused.</param>
    /// <param name="random">Where ephemeral keys and session indexes come from.</param>
    /// <exception cref="ArgumentException">The key is not 32 bytes, a client is listed twice, or there are more than <see cref="MaxPeers"/>.</exception>
    public WireGuardProtocolServer(byte[] privateKey, IEnumerable<WireGuardPeer> allowedPeers, IWireGuardRandom random)
        : this(privateKey, allowedPeers, random, MaxSessions)
    {
    }

    internal WireGuardProtocolServer(byte[] privateKey, IEnumerable<WireGuardPeer> allowedPeers, IWireGuardRandom random, int sessionCapacity)
    {
        ArgumentNullException.ThrowIfNull(allowedPeers);
        ArgumentNullException.ThrowIfNull(random);
        this.random = random;
        responder = new NoiseIkPsk2Responder(new WireGuardNoiseRandom(random), privateKey);
        ownMac1Key = WireGuardMessages.Mac1Key(responder.StaticPublicKey);
        sessions = new WireGuardSessionTable(sessionCapacity);
        foreach (WireGuardPeer peer in allowedPeers)
        {
            AllowPeer(peer);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Schemes { get; } = [Scheme];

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
            WireGuardInitiationOutcome outcome = await AnswerAsync(datagram, flow, context).ConfigureAwait(false);
            if (outcome != WireGuardInitiationOutcome.Answered)
            {
                context.Log.Note($"WireGuard datagram dropped: {outcome}.");
            }

            datagram = await flow.ReceiveAsync(context.CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Judges one datagram and, when it is a valid initiation from an allowed client, sends the response on <paramref name="flow"/>.</summary>
    internal async ValueTask<WireGuardInitiationOutcome> AnswerAsync(ReadOnlyMemory<byte> datagram, IDatagramFlow flow, ExchangeContext context)
    {
        if (WireGuardMessages.RejectInitiationFrame(datagram.Span, ownMac1Key) is { } rejected)
        {
            return rejected;
        }

        NoiseInitiationResult initiation = responder.ReadInitiation(WireGuardMessages.InitiationPayloadOf(datagram.Span));
        if (initiation.Status != NoiseHandshakeStatus.Succeeded)
        {
            return WireGuardInitiationOutcome.NotAuthentic;
        }

        string account = Convert.ToBase64String(initiation.InitiatorStaticPublicKey);
        WireGuardInitiationOutcome? refusal = await RefuseAsync(account, initiation.Timestamp, context).ConfigureAwait(false);
        if (refusal is { } refused)
        {
            context.Events.Publish(new LoginJudgedEvent(context.ExchangeId, Scheme, account, Mechanism, false, refused == WireGuardInitiationOutcome.RefusedByFault));

            return refused;
        }

        (WireGuardSession session, byte[] noisePayload) = Respond(initiation, WireGuardMessages.SenderIndexOf(datagram.Span), peers[account], context);
        context.Events.Publish(new LoginJudgedEvent(context.ExchangeId, Scheme, account, Mechanism, true, false));
        byte[] response = WireGuardMessages.BuildResponse(
            session.LocalIndex, session.RemoteIndex, noisePayload, session.PeerPublicKey);
        await flow.SendAsync(response, context.CancellationToken).ConfigureAwait(false);

        return WireGuardInitiationOutcome.Answered;
    }

    private async ValueTask<WireGuardInitiationOutcome?> RefuseAsync(string account, byte[] timestamp, ExchangeContext context)
    {
        if (!peers.ContainsKey(account))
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

    private (WireGuardSession Session, byte[] NoisePayload) Respond(NoiseInitiationResult initiation, uint remoteIndex, WireGuardPeer peer, ExchangeContext context)
    {
        NoiseHandshakeResult answer = initiation.Respond(peer.PresharedKey);
        WireGuardSession session = sessions.Add(
            random,
            localIndex => new WireGuardSession(
                localIndex, remoteIndex, initiation.InitiatorStaticPublicKey, answer.TransportKeys!, context.TimeProvider.GetUtcNow()));

        return (session, answer.Message);
    }
}
