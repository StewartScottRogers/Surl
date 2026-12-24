using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Mqtt5;

/// <summary>
/// What every connection answered by the <see cref="Mqtt5Broker"/>s built over one instance shares
/// (ADR-0093 decision 0): the client identifiers connected now, the sessions kept between
/// connections, the Wills waiting out their delay, and the stream of Application Messages they
/// publish. Brokers that judge logins differently may share one instance; never a static.
/// </summary>
/// <remarks>
/// <para>
/// <b>Client identifiers.</b> Each accepted connection registers its identifier, and an
/// identifier the broker assigns (section 3.1.3.1) is <c>surl-</c> followed by 32 lower-case hex
/// digits of 16 bytes from the exchange's <see cref="ExchangeContext.Identifiers"/> (ADR-0124
/// decision 6, so a seeded instance assigns the same identifiers every run), drawn again until it
/// names no connected client (<c>[MQTT-3.2.2-16]</c>).
/// </para>
/// <para>
/// <b>Wills.</b> A Will whose publication is delayed (section 3.1.2.5) waits on a timer of the
/// connection's <see cref="TimeProvider"/>. A later <c>CONNECT</c> for the same identifier settles
/// it: when the old session ended the Will is published at once; when the new connection resumed
/// the session it is discarded (<c>[MQTT-3.1.3-9]</c>). A server that stops ends every session, so
/// <see cref="PublishPendingWillsAtStopAsync"/> publishes the Wills still waiting and waits for the
/// writes of those a timer is publishing.
/// </para>
/// <para>
/// <b>Sessions.</b> A session (<see cref="Mqtt5Session"/>) whose Session Expiry Interval is above
/// 0 is kept that long after its connection closes, on a timer of the connection's
/// <see cref="TimeProvider"/>, and resumed by a <c>CONNECT</c> with Clean Start 0 for the same
/// identifier and account. At most <see cref="MaxKeptSessions"/> are kept with no connection.
/// </para>
/// <para>
/// <b>Publishing.</b> Every message the broker publishes goes to the one
/// <see cref="Surl.MessageBus.MessageBus"/> composed per <c>surl</c> run (ADR-0100 decision 3.9),
/// for the account of the client that sent it, so its routing, retained messages and topic
/// access are the bus's and every other messaging server sees it: a Will through
/// <see cref="Publish"/>, and a client's <c>PUBLISH</c> through its connection's own
/// <see cref="Surl.MessageBus.BusConnection.Publish"/>, which No Local needs.
/// </para>
/// </remarks>
public sealed class Mqtt5BrokerState
{
    private const string AssignedClientIdentifierPrefix = "surl-";
    private const int AssignedClientIdentifierRandomBytes = 16;
    private const int DefaultMaxKeptSessions = 1000;

    private readonly Dictionary<string, Mqtt5ClientRegistration> connectedClients = new(StringComparer.Ordinal);
    private readonly Lock connectedClientsGate = new();
    private readonly HashSet<Task> dueWillSaves = [];
    private readonly Dictionary<string, PendingWill> pendingWills = new(StringComparer.Ordinal);
    private readonly Lock pendingWillsGate = new();
    private readonly Dictionary<string, Mqtt5Session> sessions = new(StringComparer.Ordinal);
    private readonly Lock sessionsGate = new();

    /// <summary>
    /// Creates the state of a broker with no client connected and no Will pending, which publishes
    /// on <paramref name="bus"/>.
    /// </summary>
    /// <param name="bus">The message bus the messaging servers of the run share.</param>
    public Mqtt5BrokerState(Surl.MessageBus.MessageBus bus)
    {
        ArgumentNullException.ThrowIfNull(bus);
        Bus = bus;
    }

    /// <summary>
    /// The message bus every message the broker publishes goes to.
    /// </summary>
    internal Surl.MessageBus.MessageBus Bus { get; }

    /// <summary>
    /// Where the state publishes a session's creation and end as a <see cref="StoreChangedEvent"/> on the
    /// <c>sessions</c> store (ADR-0200 Amendment 2026-12-10, BL-2536): <see cref="StoreChange.Created"/> when a new
    /// session starts and <see cref="StoreChange.Deleted"/> when one ends, each named by the client identifier.
    /// Defaults to publishing nothing.
    /// </summary>
    public ISurlEventPublisher Events { get; init; } = DiscardingSurlEventPublisher.Instance;

    /// <summary>
    /// The most sessions kept with no connection holding them (ADR-0093 decision 3); a new
    /// session past it is refused <c>CONNACK</c> <c>0x97</c>.
    /// </summary>
    internal int MaxKeptSessions { get; init; } = DefaultMaxKeptSessions;

    /// <summary>The most messages that wait for one session at once.</summary>
    internal int MaxQueuedMessages { get; init; } = Mqtt5Session.MaxQueuedMessages;

    /// <summary>The most payload bytes that wait for one session at once.</summary>
    internal long MaxQueuedPayloadBytes { get; init; } = Mqtt5Session.MaxQueuedPayloadBytes;

    /// <summary>
    /// Opens the session for an accepted <c>CONNECT</c> (section 3.1.2.4). A kept session with no
    /// connection is resumed when Clean Start is 0 and the login is for the session's account;
    /// otherwise it ends and a new one starts. A session another connection still holds is never
    /// resumed: the new one replaces it, and it ends with its connection. A takeover
    /// (<see cref="RegisterClient"/>) waits for the older connection to end first, so its session
    /// is no longer held by then.
    /// </summary>
    /// <param name="clientIdentifier">The client identifier.</param>
    /// <param name="account">The account the login matched; <see langword="null"/> for an anonymous one.</param>
    /// <param name="cleanStart">The <c>CONNECT</c>'s Clean Start flag.</param>
    /// <param name="expiry">The Session Expiry Interval in force.</param>
    /// <param name="scheme">The connection's scheme.</param>
    /// <param name="resumed">Set when a kept session was resumed: <c>CONNACK</c>'s Session Present.</param>
    /// <param name="exchangeId">The exchange that opens the session, carried by the events it publishes.</param>
    /// <returns>The session, or <see langword="null"/> when a new one would pass <see cref="MaxKeptSessions"/>.</returns>
    internal Mqtt5Session? OpenSession(string clientIdentifier, string? account, bool cleanStart, TimeSpan expiry, string scheme, out bool resumed, long? exchangeId = null)
    {
        Mqtt5Session? ended;
        Mqtt5Session? opened = null;
        lock (sessionsGate)
        {
            ended = TakeKeptSession(clientIdentifier, account, cleanStart, out resumed);
            if (resumed)
            {
                ended!.Expiry = expiry;
                return ended;
            }

            if (expiry == TimeSpan.Zero || sessions.Values.Count(session => !session.IsConnected) < MaxKeptSessions)
            {
                opened = new Mqtt5Session(clientIdentifier, Bus.Connect(account), Bus.Names, scheme, MaxQueuedMessages, MaxQueuedPayloadBytes) { Expiry = expiry };
                sessions[clientIdentifier] = opened;
            }
        }

        ended?.Dispose();
        if (ended is not null)
        {
            PublishSession(StoreChange.Deleted, ended.ClientIdentifier, exchangeId);
        }

        if (opened is not null)
        {
            PublishSession(StoreChange.Created, opened.ClientIdentifier, exchangeId);
        }

        return opened;
    }

    private void PublishSession(StoreChange change, string clientIdentifier, long? exchangeId) =>
        Events.Publish(new StoreChangedEvent(StoreKind.Sessions, change, clientIdentifier, null, exchangeId));

    // Under sessionsGate: the kept session for the identifier, stopped from expiring, and either
    // resumed (held again) or taken out of the sessions to be ended; null when none is kept.
    private Mqtt5Session? TakeKeptSession(string clientIdentifier, string? account, bool cleanStart, out bool resumed)
    {
        resumed = false;
        if (!sessions.TryGetValue(clientIdentifier, out var kept) || kept.IsConnected)
        {
            return null;
        }

        kept.ExpiryTimer!.Dispose();
        kept.ExpiryTimer = null;
        resumed = !cleanStart && kept.Account == account;
        kept.IsConnected = resumed;
        if (!resumed)
        {
            sessions.Remove(clientIdentifier);
        }

        return kept;
    }

    /// <summary>
    /// Lets go of <paramref name="session"/> as its connection closes: kept for its expiry when it
    /// has one and no later connection has replaced it, ended otherwise (<c>[MQTT-3.1.2-23]</c>).
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="timeProvider">The clock its expiry is measured on.</param>
    /// <param name="exchangeId">The exchange whose connection closed, carried by the event published when the session ends.</param>
    internal void CloseSession(Mqtt5Session session, TimeProvider timeProvider, long? exchangeId = null)
    {
        var ended = false;
        lock (sessionsGate)
        {
            session.IsConnected = false;
            if (sessions.TryGetValue(session.ClientIdentifier, out var current) && current == session)
            {
                if (session.Expiry > TimeSpan.Zero)
                {
                    session.Clock = timeProvider;
                    session.ExpiryTimer = timeProvider.CreateTimer(_ => ExpireSession(session), null, session.Expiry, Timeout.InfiniteTimeSpan);
                    session.BusConnection.Exchange = null;
                    return;
                }

                sessions.Remove(session.ClientIdentifier);
                ended = true;
            }
        }

        session.Dispose();
        if (ended)
        {
            PublishSession(StoreChange.Deleted, session.ClientIdentifier, exchangeId);
        }
    }

    /// <summary>
    /// Ends a kept session whose expiry has passed (<c>[MQTT-4.1.0-2]</c>), unless a connection
    /// resumed it first.
    /// </summary>
    /// <param name="session">The session.</param>
    internal void ExpireSession(Mqtt5Session session)
    {
        lock (sessionsGate)
        {
            if (session.IsConnected || !((ICollection<KeyValuePair<string, Mqtt5Session>>)sessions).Remove(new(session.ClientIdentifier, session)))
            {
                return;
            }
        }

        session.Dispose();
        PublishSession(StoreChange.Deleted, session.ClientIdentifier, null);
    }

    /// <summary>
    /// Returns the sessions and Wills to what start-up builds (ADR-0159 decision 2): every session with no connection ends
    /// with its queued deliveries, unacknowledged publishes and subscriptions; a connected client's session keeps its
    /// subscriptions but drops its queued deliveries and unacknowledged publishes; every pending Will is discarded
    /// without being published. Connected clients are untouched.
    /// </summary>
    internal void Reset()
    {
        List<Mqtt5Session> ended = [];
        lock (sessionsGate)
        {
            foreach (var session in sessions.Values.ToList())
            {
                if (session.IsConnected)
                {
                    session.DropDeliveries();
                    continue;
                }

                sessions.Remove(session.ClientIdentifier);
                ended.Add(session);
            }
        }

        DropPendingWills();
        ended.ForEach(session => session.Dispose());
    }

    /// <summary>
    /// Copies the sessions kept with no connection, with their subscriptions and no queued delivery.
    /// </summary>
    /// <returns>A snapshot only this state restores.</returns>
    internal Mqtt5SessionSnapshot TakeSnapshot()
    {
        lock (sessionsGate)
        {
            return new(this, [.. sessions.Values
                .Where(session => !session.IsConnected)
                .Select(session => new Mqtt5SessionCopy(session.ClientIdentifier, session.Account, session.Scheme, session.Expiry, session.Clock!, session.Subscriptions.Copy()))]);
        }
    }

    /// <summary>
    /// Ends every session with no connection and every pending Will as <see cref="Reset"/> does, then keeps the
    /// snapshot's sessions, each with its subscriptions and its full expiry running again. A client connected now
    /// under a snapshot session's identifier keeps its own session.
    /// </summary>
    /// <param name="snapshot">A snapshot this state took.</param>
    /// <exception cref="InvalidOperationException">The snapshot is another broker's.</exception>
    internal void Restore(Mqtt5SessionSnapshot snapshot)
    {
        if (!ReferenceEquals(snapshot.Owner, this))
        {
            throw new InvalidOperationException("The snapshot was taken by another MQTT 5 broker.");
        }

        Reset();
        lock (sessionsGate)
        {
            foreach (var copy in snapshot.Sessions.Where(copy => !sessions.ContainsKey(copy.ClientIdentifier)))
            {
                sessions[copy.ClientIdentifier] = Reinstate(copy);
            }
        }
    }

    private Mqtt5Session Reinstate(Mqtt5SessionCopy copy)
    {
        var session = new Mqtt5Session(copy.ClientIdentifier, Bus.Connect(copy.Account), Bus.Names, copy.Scheme, MaxQueuedMessages, MaxQueuedPayloadBytes)
        {
            Expiry = copy.Expiry,
            Clock = copy.Clock,
            IsConnected = false,
        };
        foreach (var subscription in copy.Subscriptions)
        {
            session.Subscriptions.Subscribe(subscription.Options, subscription.Identifier, []);
        }

        session.ExpiryTimer = copy.Clock.CreateTimer(_ => ExpireSession(session), null, copy.Expiry, Timeout.InfiniteTimeSpan);
        return session;
    }

    private void DropPendingWills()
    {
        List<PendingWill> dropped;
        lock (pendingWillsGate)
        {
            dropped = [.. pendingWills.Values];
            pendingWills.Clear();
        }

        dropped.ForEach(pending => pending.Timer!.Dispose());
    }

    /// <summary>
    /// Whether a session is kept or held for <paramref name="clientIdentifier"/>.
    /// </summary>
    /// <param name="clientIdentifier">The identifier.</param>
    /// <returns><see langword="true"/> when one is.</returns>
    internal bool HasSession(string clientIdentifier)
    {
        lock (sessionsGate)
        {
            return sessions.ContainsKey(clientIdentifier);
        }
    }
    /// <summary>
    /// A fresh <c>surl-</c> identifier: 32 lower-case hex digits of 16 random bytes.
    /// </summary>
    /// <returns>The identifier.</returns>
    /// <param name="identifiers">The exchange's identifier source (ADR-0124 decision 6), seedable.</param>
    internal static string NewAssignedClientIdentifier(IIdentifierRandom identifiers)
    {
        Span<byte> drawn = stackalloc byte[AssignedClientIdentifierRandomBytes];
        identifiers.NextBytes(drawn);
        return AssignedClientIdentifierPrefix + Convert.ToHexStringLower(drawn);
    }

    /// <summary>
    /// Registers a connection for the identifier its client sent. A connection already registered
    /// for it is taken over (<c>[MQTT-3.1.4-3]</c>): told through its registration's
    /// <see cref="Mqtt5ClientRegistration.TakenOverToken"/>, and the new registration's
    /// <see cref="Mqtt5ClientRegistration.PreviousEnded"/> completes once it has ended.
    /// </summary>
    /// <param name="clientIdentifier">The client's identifier.</param>
    /// <returns>The registration, which <see cref="UnregisterClient"/> takes back.</returns>
    internal Mqtt5ClientRegistration RegisterClient(string clientIdentifier)
    {
        Mqtt5ClientRegistration registration;
        Mqtt5ClientRegistration? previous;
        lock (connectedClientsGate)
        {
            connectedClients.TryGetValue(clientIdentifier, out previous);
            registration = new Mqtt5ClientRegistration(previous?.Ended ?? Task.CompletedTask);
            connectedClients[clientIdentifier] = registration;
        }

        previous?.TakeOver();
        return registration;
    }

    /// <summary>
    /// Assigns an identifier no connected client has and registers a connection for it.
    /// </summary>
    /// <param name="identifiers">The exchange's identifier source each candidate is drawn from.</param>
    /// <param name="registration">The registration, which <see cref="UnregisterClient"/> takes back.</param>
    /// <returns>The assigned identifier.</returns>
    internal string RegisterAssignedClient(IIdentifierRandom identifiers, out Mqtt5ClientRegistration registration)
    {
        registration = new Mqtt5ClientRegistration(Task.CompletedTask);
        string clientIdentifier;
        do
        {
            clientIdentifier = NewAssignedClientIdentifier(identifiers);
        }
        while (!TryAddClient(clientIdentifier, registration));

        return clientIdentifier;
    }

    private bool TryAddClient(string clientIdentifier, Mqtt5ClientRegistration registration)
    {
        lock (connectedClientsGate)
        {
            return connectedClients.TryAdd(clientIdentifier, registration);
        }
    }

    /// <summary>
    /// Whether a connection is registered for <paramref name="clientIdentifier"/>.
    /// </summary>
    /// <param name="clientIdentifier">The identifier.</param>
    /// <returns><see langword="true"/> when one is.</returns>
    internal bool IsConnected(string clientIdentifier)
    {
        lock (connectedClientsGate)
        {
            return connectedClients.ContainsKey(clientIdentifier);
        }
    }

    /// <summary>
    /// Ends a connection's registration, unless a later connection has registered the same
    /// identifier since, and lets a connection that took it over go on.
    /// </summary>
    /// <param name="clientIdentifier">The identifier it registered.</param>
    /// <param name="registration">What registering it returned.</param>
    internal void UnregisterClient(string clientIdentifier, Mqtt5ClientRegistration registration)
    {
        lock (connectedClientsGate)
        {
            ((ICollection<KeyValuePair<string, Mqtt5ClientRegistration>>)connectedClients).Remove(new(clientIdentifier, registration));
        }

        registration.End();
    }

    /// <summary>
    /// Publishes <paramref name="message"/> on <see cref="Bus"/> for <paramref name="account"/>.
    /// </summary>
    /// <param name="message">The message, its topic canonical.</param>
    /// <param name="account">The publishing client's account; <see langword="null"/> for an anonymous one.</param>
    /// <param name="now">When it is published; its Message Expiry Interval counts from here.</param>
    /// <param name="exchange">The exchange that made the message, which its changes name; <see langword="null"/> when none did.</param>
    /// <returns>What the bus did with it.</returns>
    internal BusPublishResult Publish(Mqtt5ApplicationMessage message, string? account, DateTimeOffset now, BusExchange? exchange = null) =>
        Bus.Publish(Mqtt5BusMessages.ToBusMessage(message, now), account, exchange);

    /// <summary>
    /// Publishes a Will on <see cref="Bus"/> now and writes what it changed to the bus's files.
    /// </summary>
    /// <param name="will">The message the Will stands for, its topic canonical.</param>
    /// <param name="account">The account of the client whose Will it is; <see langword="null"/> for an anonymous one.</param>
    /// <param name="now">When it is published.</param>
    /// <param name="log">The log of the client's exchange, which a failed write is noted in.</param>
    /// <param name="exchange">The exchange of the client whose Will it is, which its changes name.</param>
    /// <returns>A task that completes once the files are written; the Will is published before it is returned.</returns>
    internal Task PublishWillAsync(Mqtt5ApplicationMessage will, string? account, DateTimeOffset now, IExchangeLog log, BusExchange? exchange = null)
    {
        Publish(will, account, now, exchange);
        return SaveBusChangesAsync(log);
    }

    /// <summary>
    /// Writes <see cref="Bus"/>'s changes to its files. The write is never cancelled, so what is
    /// published as the server stops is written. A failed one is noted; the change stays in memory
    /// and serving goes on (ADR-0100 decision 3.7).
    /// </summary>
    /// <param name="log">The log a failed write is noted in.</param>
    /// <returns>A task that completes once the files are written.</returns>
    internal async Task SaveBusChangesAsync(IExchangeLog log)
    {
        var saved = await Bus.SaveChangesAsync(CancellationToken.None);
        if (saved.Outcome != MessageBusOutcome.Succeeded)
        {
            log.Note($"The message bus could not save a change ({saved.FailureMessage}); it stays in memory.");
        }
    }

    /// <summary>
    /// Publishes a Will after <paramref name="delay"/>, unless a <c>CONNECT</c> for
    /// <paramref name="clientIdentifier"/> settles it first. A Will already pending for the
    /// identifier belonged to a session that has ended, so it is published at once.
    /// </summary>
    /// <param name="clientIdentifier">The identifier of the client whose Will it is.</param>
    /// <param name="will">The message the Will stands for, its topic canonical.</param>
    /// <param name="account">The account of the client whose Will it is; <see langword="null"/> for an anonymous one.</param>
    /// <param name="delay">How long to wait; more than zero.</param>
    /// <param name="timeProvider">The clock the delay is measured on.</param>
    /// <param name="log">The log of the client's exchange, which a failed write of the published Will is noted in.</param>
    /// <param name="exchange">The exchange of the client whose Will it is, which its changes name when it is published.</param>
    /// <returns>The writing of a replaced Will, published now, to the bus's files.</returns>
    internal Task ScheduleWill(string clientIdentifier, Mqtt5ApplicationMessage will, string? account, TimeSpan delay, TimeProvider timeProvider, IExchangeLog log, BusExchange? exchange = null)
    {
        var pending = new PendingWill(will, account, timeProvider, log, exchange);
        PendingWill? replaced;
        lock (pendingWillsGate)
        {
            pendingWills.Remove(clientIdentifier, out replaced);
            pendingWills[clientIdentifier] = pending;
            pending.Timer = timeProvider.CreateTimer(_ => _ = PublishWhenDueAsync(clientIdentifier, pending), null, delay, Timeout.InfiniteTimeSpan);
        }

        if (replaced is null)
        {
            return Task.CompletedTask;
        }

        replaced.Timer!.Dispose();
        return PublishWillAsync(replaced);
    }

    /// <summary>
    /// Settles the Will pending for <paramref name="clientIdentifier"/>, if any, as a new
    /// <c>CONNECT</c> for it requires: published at once when the old session ended,
    /// discarded when the new connection resumed it (<c>[MQTT-3.1.3-9]</c>).
    /// </summary>
    /// <param name="clientIdentifier">The identifier of the connecting client.</param>
    /// <param name="sessionResumed">Whether the new connection resumed the session.</param>
    /// <returns>The writing of a Will published now to the bus's files.</returns>
    internal Task SettlePendingWill(string clientIdentifier, bool sessionResumed)
    {
        PendingWill? pending;
        lock (pendingWillsGate)
        {
            pendingWills.Remove(clientIdentifier, out pending);
        }

        if (pending is null)
        {
            return Task.CompletedTask;
        }

        pending.Timer!.Dispose();
        return sessionResumed ? Task.CompletedTask : PublishWillAsync(pending);
    }

    /// <summary>
    /// Publishes every Will still waiting out its delay, as the server stopping ends its session
    /// (section 3.1.2.5), and waits for that write and for those of the Wills timers are publishing
    /// (ADR-0093 Amendment 2026-12-22).
    /// </summary>
    /// <returns>A task that completes once those Wills are written to the bus's files.</returns>
    internal Task PublishPendingWillsAtStopAsync()
    {
        List<PendingWill> waiting;
        List<Task> saves;
        lock (pendingWillsGate)
        {
            waiting = [.. pendingWills.Values];
            pendingWills.Clear();
            saves = [.. dueWillSaves];
        }

        foreach (var pending in waiting)
        {
            pending.Timer!.Dispose();
            saves.Add(PublishWillAsync(pending));
        }

        return Task.WhenAll(saves);
    }

    // A timer can fire while a CONNECT is settling its Will; whichever removes it first owns it.
    // Nothing awaits a timer, so its write is listed, under the same lock that takes the Will, for
    // a stopping server to wait for.
    private async Task PublishWhenDueAsync(string clientIdentifier, PendingWill pending)
    {
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (pendingWillsGate)
        {
            if (!((ICollection<KeyValuePair<string, PendingWill>>)pendingWills).Remove(new(clientIdentifier, pending)))
            {
                return;
            }

            dueWillSaves.Add(saved.Task);
        }

        try
        {
            pending.Timer!.Dispose();
            await PublishWillAsync(pending);
        }
        finally
        {
            lock (pendingWillsGate)
            {
                dueWillSaves.Remove(saved.Task);
            }

            saved.SetResult();
        }
    }

    private Task PublishWillAsync(PendingWill pending) => PublishWillAsync(pending.Will, pending.Account, pending.TimeProvider.GetUtcNow(), pending.Log, pending.Exchange);

    private sealed class PendingWill(Mqtt5ApplicationMessage will, string? account, TimeProvider timeProvider, IExchangeLog log, BusExchange? exchange)
    {
        public Mqtt5ApplicationMessage Will { get; } = will;

        public string? Account { get; } = account;

        public TimeProvider TimeProvider { get; } = timeProvider;

        public IExchangeLog Log { get; } = log;

        public BusExchange? Exchange { get; } = exchange;

        public ITimer? Timer { get; set; }
    }
}
