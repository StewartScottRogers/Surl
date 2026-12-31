using Surl.Cli;
using Surl.Composition;
using Surl.Composition.Stores;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// A Surl server running in this process (ADR-0099, decision 4): started from
/// <see cref="SurlServerOptions"/> through the same composition as <c>surl</c>, so it serves,
/// validates and refuses exactly as <c>surl</c> does with the same options, and stopped with
/// <see cref="StopAsync"/> or by disposing it.
/// </summary>
/// <example>
/// <code>
/// var options = new SurlServerOptions { ListenUrls = { "http://127.0.0.1:0" } };
/// await using var server = await SurlServer.StartAsync(options);
/// // server.BoundUrl is http://127.0.0.1:&lt;port&gt;/
/// </code>
/// </example>
public sealed partial class SurlServer : IAsyncDisposable
{
    private const string McpStdioRefusal =
        "mcp+stdio: serves the standard input and output of a surl process and cannot be started in-process; listen on mcp://127.0.0.1:0/ instead";

    private readonly ComposedServing composedServing;
    private readonly CancellationTokenSource stop;
    private readonly Task<SurlServingOutcome> serving;
    private readonly Lazy<Task<SurlExitCode>> stopping;
    private readonly ExchangeRecordSubscriber? record;
    private readonly List<EventCallbackHook> callbacks = [];
    private int lastCallbackNumber;
    private readonly CallbackFailureLog callbackFailures;

    private SurlServer(
        ComposedServing composedServing,
        CancellationTokenSource stop,
        Task<SurlServingOutcome> serving,
        IReadOnlyList<Uri> boundUrls,
        ServerInstruments instruments)
    {
        this.composedServing = composedServing;
        this.stop = stop;
        this.serving = serving;
        record = instruments.Record;
        callbackFailures = new CallbackFailureLog(instruments.Log);
        BoundUrls = boundUrls;
        Faults = new SurlServerFaults(
            composedServing.Faults, composedServing.Events, instruments.TimeProvider, instruments.HookTimeLimit, instruments.Custom, composedServing.ListenerSchemes);
        Mail = new SurlServerMail(composedServing.Stores, ThrowIfStopped);
        Files = new SurlServerFiles(composedServing.Stores, ThrowIfStopped);
        Messages = new SurlServerMessages(composedServing.Stores, ThrowIfStopped);
        Keys = new SurlServerKeys(composedServing.Stores, ThrowIfStopped);
        MemcachedItems = new SurlServerMemcachedItems(composedServing.Stores, ThrowIfStopped);
        Directory = new SurlServerDirectory(composedServing.Stores, ThrowIfStopped);
        Zones = new SurlServerZones(composedServing.Stores, ThrowIfStopped);
        Accounts = new SurlServerAccounts(composedServing.Stores, instruments.Log);
        ProxyAccounts = new SurlServerProxyAccounts(composedServing.Stores, instruments.Log);
        TlsSrpAccounts = new SurlServerTlsSrpAccounts(composedServing.Stores);
        stopping = new Lazy<Task<SurlExitCode>>(StopServingAsync);
    }

    /// <summary>The source of the non-secret identifiers exchange <paramref name="exchangeId"/> draws, seeded by <see cref="SurlServerOptions.RandomSeed"/>.</summary>
    /// <param name="exchangeId">The exchange.</param>
    /// <returns>The source.</returns>
    internal IIdentifierRandom IdentifiersForExchange(long exchangeId) => composedServing.IdentifiersForExchange(exchangeId);

    /// <summary>
    /// Every exchange recorded so far, oldest first, at most <see cref="SurlServerOptions.MaxRecordedExchanges"/>
    /// of them (ADR-0099, decision 7): a snapshot that later exchanges and bytes do not change. Safe to
    /// read while the server serves.
    /// </summary>
    /// <exception cref="InvalidOperationException"><see cref="SurlServerOptions.RecordExchanges"/> is off, so nothing was recorded.</exception>
    public IReadOnlyList<SurlExchangeRecord> Exchanges => RecordOrThrow().Snapshot();

    /// <summary>How many recorded exchanges were dropped, oldest first, past <see cref="SurlServerOptions.MaxRecordedExchanges"/>.</summary>
    /// <exception cref="InvalidOperationException"><see cref="SurlServerOptions.RecordExchanges"/> is off, so nothing was recorded.</exception>
    public long DroppedExchangeCount => RecordOrThrow().DroppedExchangeCount;

    /// <summary>How many kept events were dropped, oldest first, past <see cref="SurlServerOptions.MaxRecordedEvents"/>.</summary>
    /// <exception cref="InvalidOperationException"><see cref="SurlServerOptions.RecordExchanges"/> is off, so nothing was recorded.</exception>
    public long DroppedEventCount => RecordOrThrow().DroppedEventCount;

    /// <summary>
    /// The recorded exchanges <paramref name="query"/> asks for, oldest first (ADR-0124 decision 1, ADR-0143): a
    /// snapshot like <see cref="Exchanges"/>, of the exchanges <see cref="Exchanges"/> still holds.
    /// </summary>
    /// <param name="query">Which exchanges: by scheme, listen URL, account judged, event kind seen, store changed, start time and sequence.</param>
    /// <returns>The matching exchanges.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="SurlServerOptions.RecordExchanges"/> is off, so nothing was recorded.</exception>
    public IReadOnlyList<SurlExchangeRecord> FindExchanges(SurlEventQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RecordOrThrow().FindExchanges(query);
    }

    /// <summary>
    /// The kept events <paramref name="query"/> asks for, oldest first: the instance's event stream's own records,
    /// every kind but exchange bytes, at most <see cref="SurlServerOptions.MaxRecordedEvents"/> of them.
    /// </summary>
    /// <param name="query">Which events: by scheme, listen URL, account, kind, store, time and sequence.</param>
    /// <returns>The matching events.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="SurlServerOptions.RecordExchanges"/> is off, so nothing was recorded.</exception>
    public IReadOnlyList<SurlEvent> FindEvents(SurlEventQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RecordOrThrow().FindEvents(query);
    }

    /// <summary>
    /// The first recorded exchange <paramref name="query"/> asks for: one already recorded is returned at once,
    /// else the wait ends when one comes to match (a later login, store change or event of it included).
    /// </summary>
    /// <param name="query">Which exchange, as <see cref="FindExchanges"/> takes it.</param>
    /// <param name="timeout">How long to wait on <see cref="SurlServerOptions.TimeProvider"/>, or <see cref="Timeout.InfiniteTimeSpan"/>.</param>
    /// <param name="cancellationToken">Gives up the wait.</param>
    /// <returns>A snapshot of the exchange as it stood when it matched; it may not have ended.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="SurlServerOptions.RecordExchanges"/> is off, so nothing was recorded.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is negative and not infinite.</exception>
    /// <exception cref="TimeoutException">None matched in time; the message says what was asked and how many events were recorded meanwhile.</exception>
    /// <exception cref="ObjectDisposedException">None recorded matches and none can come: the server stopped, before or during the wait.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<SurlExchangeRecord> WaitForExchangeAsync(
        SurlEventQuery query, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RecordOrThrow().WaitForExchangeAsync(query, timeout, cancellationToken);
    }

    /// <summary>
    /// The first kept event <paramref name="query"/> asks for: one already kept is returned at once, so a test
    /// cannot miss an event by awaiting too late; else the wait ends when one is published.
    /// </summary>
    /// <param name="query">Which event, as <see cref="FindEvents"/> takes it.</param>
    /// <param name="timeout">How long to wait on <see cref="SurlServerOptions.TimeProvider"/>, or <see cref="Timeout.InfiniteTimeSpan"/>.</param>
    /// <param name="cancellationToken">Gives up the wait.</param>
    /// <returns>The event.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="SurlServerOptions.RecordExchanges"/> is off, so nothing was recorded.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is negative and not infinite.</exception>
    /// <exception cref="TimeoutException">None matched in time; the message says what was asked and how many events were recorded meanwhile.</exception>
    /// <exception cref="ObjectDisposedException">None recorded matches and none can come: the server stopped, before or during the wait.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<SurlEvent> WaitForEventAsync(SurlEventQuery query, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RecordOrThrow().WaitForEventAsync(query, timeout, cancellationToken);
    }

    /// <summary>
    /// Runs <paramref name="callback"/> for each event <paramref name="query"/> matches from now on (ADR-0124,
    /// decision 5), whether or not <see cref="SurlServerOptions.RecordExchanges"/> is on, until the registration is
    /// disposed or the server stops. The callback runs on its own subscription of the server's event stream, one event
    /// at a time and off the serving path, so it never blocks a server: a callback slower than the events loses the
    /// oldest, as any slow subscriber does. A callback that throws writes a warning to
    /// <see cref="SurlServerOptions.Log"/>, is listed in <see cref="CallbackFailures"/> and is published as a
    /// <see cref="HookFailedEvent"/> naming it (<c>h1</c>, <c>h2</c> ...), and runs again for the next event; exchange
    /// bytes never reach it. A throw on another callback's <see cref="HookFailedEvent"/> is logged and listed but not
    /// published.
    /// </summary>
    /// <param name="query">Which events, as <see cref="FindEvents"/> takes it.</param>
    /// <param name="callback">What to run; its token is cancelled when the registration is disposed.</param>
    /// <returns>The registration; disposing it stops the callback being run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> or <paramref name="callback"/> is null.</exception>
    public IDisposable OnEvent(SurlEventQuery query, Func<SurlEvent, CancellationToken, ValueTask> callback)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(callback);
        lock (callbacks)
        {
            var hookId = "h" + (++lastCallbackNumber).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var hook = new EventCallbackHook(hookId, query, callback, composedServing.Events, callbackFailures);
            callbacks.Add(hook);
            return hook;
        }
    }

    /// <summary>
    /// What <see cref="OnEvent"/> callbacks threw, oldest first, whether or not
    /// <see cref="SurlServerOptions.RecordExchanges"/> is on: a snapshot of the first 100, readable after the server
    /// stopped. A test asserts it is empty so that a failed assertion inside a callback fails the test. It holds what
    /// has thrown by the time it is read, so a test first waits for its callback's own work; a callback that ends
    /// after its registration was disposed or the server stopped is not listed.
    /// </summary>
    public IReadOnlyList<HookFailedEvent> CallbackFailures => callbackFailures.Snapshot();

    /// <summary>How many times <see cref="OnEvent"/> callbacks threw, past the 100 <see cref="CallbackFailures"/> keeps too.</summary>
    public long CallbackFailureCount => callbackFailures.Count;

    /// <summary>
    /// Each listen URL in the order given, as the status line writes it, with port 0 replaced by the
    /// port bound (<c>http://127.0.0.1:49731/</c>).
    /// </summary>
    public IReadOnlyList<Uri> BoundUrls { get; }

    /// <summary>
    /// The server's fault plan (ADR-0124, decision 4): the rules <see cref="SurlServerOptions.Faults"/> gave at start,
    /// and adding, removing and clearing rules while it serves.
    /// </summary>
    public SurlServerFaults Faults { get; }

    /// <summary>The server's mail store, to seed messages into mailboxes (ADR-0124, decision 3).</summary>
    public SurlServerMail Mail { get; }

    /// <summary>The server's content store, to seed files (ADR-0124, decision 3).</summary>
    public SurlServerFiles Files { get; }

    /// <summary>The server's message bus, to seed messages onto topics and queues (ADR-0124, decision 3).</summary>
    public SurlServerMessages Messages { get; }

    /// <summary>The server's Redis keyspace, to seed string keys (ADR-0158, decision 9).</summary>
    public SurlServerKeys Keys { get; }

    /// <summary>
    /// The server's memcached items, to seed, read and list them (ADR-0234, decision 11); the store <c>memcached</c>,
    /// held when a <c>memcached</c> or <c>memcacheds</c> listen URL is served.
    /// </summary>
    public SurlServerMemcachedItems MemcachedItems { get; }

    /// <summary>
    /// The server's LDAP directory, to seed entries (ADR-0158, decision 9). Naming
    /// <see cref="StoreKind.Directory"/> resets, snapshots or restores it alone, with a data directory too
    /// (ADR-0195).
    /// </summary>
    public SurlServerDirectory Directory { get; }

    /// <summary>
    /// The server's DNS zones, to seed zones (ADR-0158, decision 9). Naming <see cref="StoreKind.Zones"/> resets,
    /// snapshots or restores them alone, with a data directory too (ADR-0195).
    /// </summary>
    public SurlServerZones Zones { get; }

    /// <summary>The server's accounts, to add and remove them while it serves (ADR-0124, decision 3).</summary>
    public SurlServerAccounts Accounts { get; }

    /// <summary>The server's proxy accounts, to add and remove them while it serves (ADR-0170, decision 4).</summary>
    public SurlServerProxyAccounts ProxyAccounts { get; }

    /// <summary>The server's TLS-SRP accounts, to add and remove them while it serves (ADR-0170, decision 4).</summary>
    public SurlServerTlsSrpAccounts TlsSrpAccounts { get; }

    /// <summary>
    /// Returns every store the server holds to its state at start (ADR-0124, decision 3), one at a time in this
    /// order: the content store, the mail store, the message bus and the accounts, then, each only when the server
    /// holds it, the proxy accounts, the TLS-SRP accounts, the Redis keyspace, the LDAP directory, the AMQP 0-9-1
    /// exchanges, the Kafka producers, the sessions, the DNS zones and the uploads. The server holds the Redis
    /// keyspace, the LDAP directory and the DNS zones only when a listen URL serves them (ADR-0158, Amendment 1).
    /// A server with a data directory (<see cref="SurlServerOptions.DataDirectory"/>) or a share on disk refuses this
    /// reset of every store and resets nothing;
    /// <see cref="ResetAsync(IReadOnlyCollection{StoreKind}, CancellationToken)"/> there resets the named stores it
    /// holds in memory.
    /// <para>
    /// After a reset the content store holds the files <see cref="SurlServerOptions.Files"/> gave and no others; the
    /// configured mailboxes hold no messages (each with a new <c>UIDVALIDITY</c>); the configured topics and queues
    /// hold no messages; the accounts, proxy accounts and TLS-SRP accounts are exactly those given at start; the
    /// Redis databases hold the keys <see cref="SurlServerOptions.RedisKeys"/> gave and no others, each expiry
    /// measured again from the reset; the LDAP directory holds the entries
    /// <see cref="SurlServerOptions.DirectoryLdif"/> gave and no others; the DNS zones are those
    /// <see cref="SurlServerOptions.DnsZones"/> gave and no others; no client-declared AMQP 0-9-1
    /// exchange or binding remains; and the Kafka brokers hold no producer state and no consumer group.
    /// </para>
    /// <para>
    /// What clients left on the servers goes too: every open or staged object upload (S3, Azure Storage, Google
    /// Cloud Storage, OCI) is discarded, with the Azure Storage server's remembered committed block lists; every OCI
    /// registry token is revoked; every MCP server OAuth client, code and token is deleted and every MCP HTTP session
    /// ended; and the MQTT 5 brokers' sessions kept with no connection, pending Wills, queued deliveries and
    /// unacknowledged publishes are discarded. Open connections stay open and see the new contents on their next
    /// command.
    /// </para>
    /// <para>
    /// Each store publishes one <see cref="StoreChangedEvent"/> with <see cref="StoreChange.Reset"/>, except
    /// <see cref="StoreKind.Uploads"/> and <see cref="StoreKind.Sessions"/>, under which each server publishes its
    /// own: the composed object servers' uploads name theirs <c>s3</c>, <c>azure</c>, <c>gcs</c> and <c>oci</c>; the
    /// sessions are the MQTT 5 brokers' (an empty name), <c>oci</c> and <c>mcp</c>.
    /// </para>
    /// </summary>
    /// <param name="cancellationToken">Cancels a wait for the content store or for an object server's uploads.</param>
    /// <returns>A task that completes once every store is reset.</returns>
    /// <exception cref="InvalidOperationException">A store refused; the message starts with its name, and the stores
    /// before it are reset. A server with a data directory (<see cref="SurlServerOptions.DataDirectory"/>) or a share
    /// on disk is refused by the content store (<c>Content: </c>), first in the order, so every store is as it was. The
    /// mail store (<c>Mail: </c>), second, refuses when the clock (<see cref="SurlServerOptions.TimeProvider"/>) is so
    /// near 2106-02-07T06:28:15Z that the mailboxes cannot all get a new <c>UIDVALIDITY</c>.</exception>
    public Task ResetAsync(CancellationToken cancellationToken = default) =>
        composedServing.Stores.ResetAsync(cancellationToken);

    /// <summary>
    /// Returns the named stores to their state at start, as <see cref="ResetAsync(CancellationToken)"/> does for each,
    /// and changes no other (ADR-0195, decisions 2 to 5). They are taken one at a time in the order that overload
    /// lists, whatever order they are named in, a name given twice counting once. No store follows another:
    /// <see cref="StoreKind.Content"/> alone leaves open uploads, and <see cref="StoreKind.Bus"/> alone leaves
    /// exchanges, sessions and Kafka producer state. The one exception: a reset of exactly one of
    /// <see cref="StoreKind.Mail"/> and <see cref="StoreKind.Accounts"/> then makes the mail store's owners agree with
    /// the accounts, publishing <see cref="StoreChange.Created"/> for a mailbox that has to be made.
    /// <para>
    /// With a data directory (<see cref="SurlServerOptions.DataDirectory"/>) the content store, the mail store, the
    /// message bus, the AMQP 0-9-1 exchanges and the uploads are refused; with a share on disk and no data directory,
    /// the content store and the uploads are. Every other store is in memory and resets.
    /// </para>
    /// </summary>
    /// <param name="stores">The stores, at least one, each held by the server.</param>
    /// <param name="cancellationToken">Cancels a wait for the content store or for an object server's uploads.</param>
    /// <returns>A task that completes once every named store is reset.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stores"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The server does not hold a named store
    /// (<c>Keyspace: This instance does not hold this store.</c>), and nothing is changed; or a store refused, such as
    /// one on disk, the message starting with its name, and the named stores before it are reset; or the mail owners
    /// could not be made to agree, the message starting <c>Mail: </c>, and the store just reset stays so.</exception>
    public Task ResetAsync(IReadOnlyCollection<StoreKind> stores, CancellationToken cancellationToken = default) =>
        composedServing.Stores.ResetAsync(NamesOf(stores), cancellationToken);

    /// <summary>
    /// Takes an in-memory copy of the stores <see cref="ResetAsync(CancellationToken)"/> lists, those this server
    /// holds, in that order, that <see cref="RestoreAsync(SurlSnapshot, CancellationToken)"/> gives back to this server
    /// (ADR-0124, decision 3): files, mail with its UIDs and
    /// flags, the message bus's retained messages, topic logs, queues and committed offsets (no queue exclusive to a
    /// connection), accounts, proxy accounts, TLS-SRP accounts, Redis keys, LDAP entries, AMQP 0-9-1 exchanges and
    /// bindings, Kafka producer state, the MQTT 5 brokers' sessions kept with no connection (without queued
    /// deliveries) and DNS zones. Changes nothing and publishes nothing.
    /// <para>
    /// It copies nothing from the uploads (S3, Azure Storage, Google Cloud Storage, OCI), the OCI registry tokens or
    /// the MCP servers' OAuth state and HTTP sessions. Nor does it copy a Kafka consumer group or an MQTT 5 pending
    /// Will or unacknowledged publish. <see cref="SurlSnapshot"/> says which secrets it holds.
    /// </para>
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait for the content store.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="InvalidOperationException">A store refused, such as one on disk, or the stores together
    /// hold more than 256 MiB.</exception>
    public async Task<SurlSnapshot> SnapshotAsync(CancellationToken cancellationToken = default) =>
        new(this, await composedServing.Stores.TakeSnapshotAsync(cancellationToken));

    /// <summary>
    /// Takes an in-memory copy of the named stores alone, copying from each what
    /// <see cref="SnapshotAsync(CancellationToken)"/> copies, in the order
    /// <see cref="ResetAsync(CancellationToken)"/> lists, whatever order they are named in, a name given twice
    /// counting once (ADR-0195, decisions 2, 3 and 7). Changes nothing and publishes nothing. A store on disk is
    /// refused as for <see cref="ResetAsync(IReadOnlyCollection{StoreKind}, CancellationToken)"/>.
    /// </summary>
    /// <param name="stores">The stores, at least one, each held by the server.</param>
    /// <param name="cancellationToken">Cancels the wait for the content store.</param>
    /// <returns>The snapshot, whose <see cref="SurlSnapshot.Stores"/> are those named.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stores"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The server does not hold a named store; or a store refused, such
    /// as one on disk, the message starting with its name; or the named stores together hold more than
    /// 256 MiB.</exception>
    public async Task<SurlSnapshot> SnapshotAsync(
        IReadOnlyCollection<StoreKind> stores, CancellationToken cancellationToken = default) =>
        new(this, await composedServing.Stores.TakeSnapshotAsync(NamesOf(stores), cancellationToken));

    /// <summary>
    /// Puts back what <paramref name="snapshot"/> copied, and only that, replacing the contents of each store in
    /// <see cref="SurlSnapshot.Stores"/> in that order; every mailbox restored gets a new <c>UIDVALIDITY</c>. A
    /// snapshot holding exactly one of <see cref="StoreKind.Mail"/> and <see cref="StoreKind.Accounts"/> is followed by
    /// making the mail store's owners agree with the accounts (ADR-0195, decision 4). The points below apply to the
    /// stores the snapshot holds.
    /// <para>
    /// What <see cref="SnapshotAsync(CancellationToken)"/> did not copy is not brought back, and what there is of it
    /// when the restore runs goes, even if it began before the snapshot was taken: every open or staged object upload
    /// (S3, Azure Storage, Google Cloud Storage, OCI) is discarded, with the Azure Storage server's remembered
    /// committed block lists; every OCI registry token is revoked; every MCP server OAuth client, code and token is
    /// deleted and every MCP HTTP session ended; every Kafka consumer group is dropped; the MQTT 5 brokers' pending
    /// Wills, queued deliveries and unacknowledged publishes are discarded; and the messages of queues exclusive to a
    /// connection are dropped, while the queues themselves are kept.
    /// </para>
    /// <para>
    /// Each store publishes one <see cref="StoreChangedEvent"/> with <see cref="StoreChange.Restored"/>, except
    /// <see cref="StoreKind.Uploads"/> and <see cref="StoreKind.Sessions"/>, under which each server publishes its
    /// own, named as for <see cref="ResetAsync(CancellationToken)"/>.
    /// </para>
    /// </summary>
    /// <param name="snapshot">A snapshot this server took.</param>
    /// <param name="cancellationToken">Cancels a wait for the content store or for an object server's uploads.</param>
    /// <returns>A task that completes once every store the snapshot holds is restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="snapshot"/> was taken by another server.</exception>
    /// <exception cref="InvalidOperationException">A store refused; the message names it, and the stores before it are
    /// restored; or, for a snapshot holding exactly one of <see cref="StoreKind.Mail"/> and
    /// <see cref="StoreKind.Accounts"/>, the mail owners could not be made to agree, the message starting
    /// <c>Mail: </c>, and the store just restored stays so.</exception>
    public Task RestoreAsync(SurlSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        ThrowIfNotTakenByThisServer(snapshot);
        return composedServing.Stores.RestoreAsync(snapshot.ComposedSnapshot, cancellationToken);
    }

    /// <summary>
    /// Restores the named stores alone from <paramref name="snapshot"/>, a whole one or one of a set, as
    /// <see cref="RestoreAsync(SurlSnapshot, CancellationToken)"/> does for each, and changes no other (ADR-0195,
    /// decisions 2 to 5). They are taken in the order <see cref="SurlSnapshot.Stores"/> lists, whatever order they are
    /// named in, a name given twice counting once. A restore of exactly one of <see cref="StoreKind.Mail"/> and
    /// <see cref="StoreKind.Accounts"/> then makes the mail store's owners agree with the accounts. A store on disk is
    /// never in a snapshot, since no snapshot of it can be taken.
    /// </summary>
    /// <param name="snapshot">A snapshot this server took.</param>
    /// <param name="stores">The stores, at least one, each held by the server and by the snapshot.</param>
    /// <param name="cancellationToken">Cancels a wait for the content store or for an object server's uploads.</param>
    /// <returns>A task that completes once every named store is restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> or <paramref name="stores"/> is
    /// null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> is empty, or <paramref name="snapshot"/> was
    /// taken by another server.</exception>
    /// <exception cref="InvalidOperationException">The server does not hold a named store, or the snapshot does not
    /// (<c>Mail: The snapshot does not hold this store.</c>), and nothing is changed; or a store refused, the message
    /// starting with its name, and the named stores before it are restored; or the mail owners could not be made to
    /// agree, the message starting <c>Mail: </c>, and the store just restored stays so.</exception>
    public Task RestoreAsync(
        SurlSnapshot snapshot, IReadOnlyCollection<StoreKind> stores, CancellationToken cancellationToken = default)
    {
        ThrowIfNotTakenByThisServer(snapshot);
        return composedServing.Stores.RestoreAsync(snapshot.ComposedSnapshot, NamesOf(stores), cancellationToken);
    }

    private void ThrowIfNotTakenByThisServer(SurlSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!ReferenceEquals(snapshot.Owner, this))
        {
            throw new ArgumentException("The snapshot was taken by another server; restore it into the server that took it.", nameof(snapshot));
        }
    }

    /// <summary>
    /// The control endpoint's bound URL, port 0 replaced by the port bound, or <see langword="null"/> without
    /// <see cref="SurlServerOptions.ControlListenUrl"/>.
    /// </summary>
    public Uri? ControlUrl => composedServing.ControlListenUrl is { } url ? ToUri(url) : null;

    /// <summary>
    /// The public certificate the server made for <see cref="SurlServerOptions.SelfSigned"/>, as PEM, so a test can
    /// trust exactly it and keep TLS verification on; the private key is never exposed. <see langword="null"/>
    /// when the server made none: <see cref="SurlServerOptions.SelfSigned"/> is off, a certificate file is
    /// served instead, or no listen URL needs TLS. Each server has its own certificate.
    /// </summary>
    public string? SelfSignedCertificatePem => composedServing.ThrowawayCertificatePem;

    /// <summary>
    /// The <c>ECHConfigList</c> the server's TLS listeners serve, in base64 as <c>curl --ech ecl:</c> takes it, at
    /// every log level (ADR-0240 decision 4). <see langword="null"/> when the server serves no ECH: neither
    /// <see cref="SurlServerOptions.EchKeyFiles"/> nor <see cref="SurlServerOptions.ThrowawayEchKeyPublicName"/> is
    /// given, or no listen URL needs TLS. It holds public keys only, never a private key.
    /// </summary>
    public string? EchConfigListBase64 => composedServing.EchConfigListBase64;

    /// <summary>
    /// The Windows named pipe the server listens on, <c>\\.\pipe\&lt;name&gt;</c> with a <c>*</c> in
    /// <see cref="SurlServerOptions.NamedPipe"/> replaced by the name chosen (ADR-0217, decision 7), or
    /// <see langword="null"/> when no listener is on a pipe. A test connects a <c>NamedPipeClientStream</c> to the
    /// part after <c>\\.\pipe\</c>; <see cref="BoundUrls"/> holds the listen URL, as for a Unix socket.
    /// </summary>
    public string? BoundNamedPipe { get; private init; }

    /// <summary>The WireGuard peer's public key, base64 of 32 bytes (ADR-0219 decision 7), for the test's initiator: the key of <see cref="SurlServerOptions.WireGuardPrivateKey"/> or the one made at start; <see langword="null"/> without a <c>wireguard</c> listen URL.</summary>
    public string? WireGuardPublicKey => composedServing.WireGuardPublicKey;

    /// <summary>
    /// The Hyper-V socket or vsock the server listens on, in <see cref="SurlServerOptions.VmSocket"/>'s grammar with a vsock
    /// port <c>*</c> replaced by the port the system chose and a Hyper-V service in GUID form (ADR-0218, decision 8), or
    /// <see langword="null"/> when no listener is on one. A test connects to this endpoint; <see cref="BoundUrls"/> holds the
    /// listen URL, as for a Unix socket and a named pipe.
    /// </summary>
    public string? BoundVmSocket { get; private init; }

    /// <summary>The first of <see cref="BoundUrls"/>.</summary>
    public Uri BoundUrl => BoundUrls[0];

    /// <summary>
    /// Starts a server on every listen URL in <paramref name="options"/> and returns once every
    /// listener has bound. Before any binds, its stores hold the start-time seeds
    /// <see cref="SurlServerOptions.RedisKeys"/>, <see cref="SurlServerOptions.MemcachedItems"/>,
    /// <see cref="SurlServerOptions.DirectoryLdif"/> and <see cref="SurlServerOptions.DnsZones"/> give, applied in that
    /// order.
    /// </summary>
    /// <param name="options">What to serve.</param>
    /// <param name="cancellationToken">Cancels the start only; a started server ignores it.</param>
    /// <returns>The running server.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are misused (<see cref="SurlServerOptions"/> says how).</exception>
    /// <exception cref="SurlServerStartException"><c>surl</c> would refuse the start; nothing is left bound or locked.</exception>
    /// <exception cref="SurlSeedRefusedException">A store refused a start-time seed, or no listen URL serves it; nothing
    /// is left bound or locked.</exception>
    /// <exception cref="SurlStoreOperationRefusedException">The memcached cache refused one of
    /// <see cref="SurlServerOptions.MemcachedItems"/>, or no <c>memcached</c> or <c>memcacheds</c> listen URL is served;
    /// nothing is left bound or locked.</exception>
    /// <exception cref="OperationCanceledException">The start was cancelled before every listener bound.</exception>
    public static Task<SurlServer> StartAsync(SurlServerOptions options, CancellationToken cancellationToken = default) =>
        StartAsync(options, SurlServerHostSeams.Production, cancellationToken);

    /// <summary>
    /// Stops serving, after the same shutdown grace period as <c>surl</c> after Ctrl+C, and releases
    /// the data directory's lock. Stopping again returns the same exit code.
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait, not the stop.</param>
    /// <returns>The exit code <c>surl</c> would have exited with: <see cref="SurlExitCode.Ok"/>; <see cref="SurlExitCode.InternalError"/> when serving failed; or <see cref="SurlExitCode.CouldNotWriteFile"/> when a store could not be saved. <see cref="StopFailure"/> says why.</returns>
    public Task<SurlExitCode> StopAsync(CancellationToken cancellationToken = default) =>
        stopping.Value.WaitAsync(cancellationToken);

    /// <summary>
    /// Why the stop was not clean, once <see cref="StopAsync"/> or <see cref="DisposeAsync"/> has completed: the lines
    /// <c>surl</c> would have written after <c>surl: </c>, one per line, such as <c>(125) Internal error: ...</c> when
    /// serving crashed, or <c>(23) Could not write &lt;store folder&gt;: &lt;reason&gt;</c> for each store that could not be
    /// saved under <see cref="SurlServerOptions.DataDirectory"/> (the stop then returns <see cref="SurlExitCode.CouldNotWriteFile"/>
    /// unless serving had already failed). <see langword="null"/> when the stop was clean, and before any stop.
    /// </summary>
    public string? StopFailure { get; private set; }

    /// <summary>Stops the server as <see cref="StopAsync"/> does, discarding its exit code; disposing again does nothing more.</summary>
    /// <returns>A task that completes once the server has stopped.</returns>
    public async ValueTask DisposeAsync() => await stopping.Value;

    /// <summary>Starts a server through <paramref name="host"/>'s seams.</summary>
    /// <param name="options">What to serve.</param>
    /// <param name="host">How listeners start, how the data directory is locked and where <c>SURL_EXTENSIONS</c> is read.</param>
    /// <param name="cancellationToken">Cancels the start only.</param>
    /// <returns>The running server.</returns>
    internal static async Task<SurlServer> StartAsync(
        SurlServerOptions options, SurlServerHostSeams host, CancellationToken cancellationToken)
    {
        SurlServerArguments.ThrowIfMisused(options);
        var timeProvider = options.TimeProvider;
        var areExtensionsTurnedOn = options.AreExtensionsTurnedOn ?? ExtendedProtocolServers.AreTurnedOn(host.EnvironmentVariables);
        var custom = CustomProtocolServers.Of(options);
        var readStartFile = WireGuardArguments.ReadStartFileWithKeys(options, ObliviousHttpArguments.ReadStartFileWithKey(options, PrivacyPassArguments.ReadStartFileWithKeys(
            options, ObliviousDohArguments.ReadStartFileWithKey(options, OAuth2OpenIdArguments.ReadStartFileWithSigningKey(options, host.ReadStartFile)))));
        var commandLine = SurlServerArguments.Parse(
            options, SurlServerComposition.ComposeExtendedSchemes(areExtensionsTurnedOn, null, timeProvider), readStartFile, custom);
        if (McpStdioComposition.IsAsked(commandLine))
        {
            throw new SurlServerStartException(new SurlStartFailure(SurlExitCode.FailedInit, [McpStdioRefusal]));
        }

        var seams = new SurlServerCompositionSeams(
            tlsSettings => host.CreateListenerFactory(tlsSettings, timeProvider), host.CanOpenDataDirectory, host.TakeDataDirectoryLock, timeProvider, areExtensionsTurnedOn)
        {
            DataDirectoryFileSystem = host.DataDirectoryFileSystem,
            ReadStartFile = readStartFile,
            IntermediateStoreLeases = host.IntermediateStoreLeases,
            CanOpenShareDirectory = host.CanOpenDataDirectory,
            ShareFileSystem = host.DataDirectoryFileSystem,
            ContentWithoutDataDirectory = await InMemoryFiles.ComposeAsync(options.Files, timeProvider, cancellationToken),
            AdditionalProtocolServers = custom.AdditionalProtocolServers,
            AdditionalStores = custom.AdditionalStores,
        };

        var start = await SurlServerComposition.ComposeAsync(commandLine, seams, cancellationToken);
        if (start.Failure is { } failure)
        {
            // A start cancelled while loading the service state is refused with Ok and no lines.
            cancellationToken.ThrowIfCancellationRequested();
            CustomProtocolServers.ThrowIfStoreRegistrationRefused(options, failure);
            throw new SurlServerStartException(failure);
        }

        var record = options.RecordExchanges
            ? new ExchangeRecordSubscriber(start.Serving!.Events, timeProvider, ExchangeRecordBounds.Of(options))
            : null;
        await ApplyStartTimeSeedsAsync(start.Serving!, options, record, cancellationToken);
        return await ServeUntilBoundAsync(commandLine, start.Serving!, options, custom, record, cancellationToken);
    }

    // After the recording subscribed, so it holds each Seeded event; before serving, so no client sees a store unseeded.
    // Not try/catch: an await in a catch block compiles to a rethrow branch no test can reach.
    private static async Task ApplyStartTimeSeedsAsync(
        ComposedServing composedServing, SurlServerOptions options, ExchangeRecordSubscriber? record, CancellationToken cancellationToken)
    {
        var seeding = StartTimeSeeds.ApplyAsync(composedServing.Stores, options, cancellationToken);
        await seeding.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (!seeding.IsCompletedSuccessfully)
        {
            await StopRecordingAsync(record);
            await composedServing.DisposeAsync();
        }

        // Throws the refusal, or the cancellation, once nothing is left recording or locked.
        await seeding;
    }

    /// <summary>The exchange log <c>surl</c> would write at the command line's level, to <paramref name="log"/>.</summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <param name="log">Where the log goes.</param>
    /// <param name="timeProvider">The clock that stamps the lines.</param>
    /// <returns>The exchange log factory.</returns>
    internal static IExchangeLogFactory CreateExchangeLogFactory(SurlCommandLine commandLine, TextWriter log, TimeProvider timeProvider) =>
        commandLine.LogLevel == LogLevel.Trace
            ? new TraceExchangeLogFactory(log, commandLine.TraceLayout, commandLine.TraceTime, timeProvider)
            : new LevelledExchangeLogFactory(log, commandLine.LogLevel, commandLine.TraceTime, timeProvider);

    private static async Task<SurlServer> ServeUntilBoundAsync(
        SurlCommandLine commandLine,
        ComposedServing composedServing,
        SurlServerOptions options,
        CustomProtocolServers custom,
        ExchangeRecordSubscriber? record,
        CancellationToken cancellationToken)
    {
        var timeProvider = options.TimeProvider;
        var log = options.Log is null ? TextWriter.Null : TextWriter.Synchronized(options.Log);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stop = new CancellationTokenSource();
        var exchangeLogFactory = CreateExchangeLogFactory(commandLine, log, timeProvider);
        var outputs = new SurlServingOutputs(
            log,
            log,
            exchangeLogFactory,
            boundUrls => bound.TrySetResult(boundUrls));
        var serving = composedServing.ServeAsync(outputs, stop.Token);
        using (cancellationToken.Register(stop.Cancel))
        {
            await Task.WhenAny(bound.Task, serving);
        }

        if (bound.Task.IsCompletedSuccessfully)
        {
            return new SurlServer(
                composedServing,
                stop,
                serving,
                custom.InOrderGiven([.. bound.Task.Result.Select(ToUri)]),
                new ServerInstruments(record, custom, timeProvider, options.HookTimeLimit, log))
            {
                BoundNamedPipe = bound.Task.Result.Select(url => url.NamedPipe?.PipePath).FirstOrDefault(pipe => pipe is not null),
                BoundVmSocket = bound.Task.Result.Select(url => url.VmSocket?.VmSocketText).FirstOrDefault(vmSocket => vmSocket is not null),
            };
        }

        // Serving ended before every listener bound: cancelled, or a bind failure (45 or 6).
        var outcome = await serving;
        await StopRecordingAsync(record);
        await composedServing.DisposeAsync();
        stop.Dispose();
        cancellationToken.ThrowIfCancellationRequested();
        throw new SurlServerStartException(outcome.Failure!);
    }

    // A read-back of a store (ADR-0164) is refused once the server was told to stop, as a disposed object refuses use.
    private void ThrowIfStopped() => ObjectDisposedException.ThrowIf(stopping.IsValueCreated, this);

    // The member's name comes from the caller, so the message names what the test asked for.
    private ExchangeRecordSubscriber RecordOrThrow([System.Runtime.CompilerServices.CallerMemberName] string member = "") =>
        record ?? throw new InvalidOperationException(
            $"RecordExchanges is off, so nothing was recorded; set SurlServerOptions.RecordExchanges to use {member}.");

    // The record stays readable once stopped: the pump has applied every event the subscription held.
    private static async ValueTask StopRecordingAsync(ExchangeRecordSubscriber? record)
    {
        if (record is not null)
        {
            await record.DisposeAsync();
        }
    }

    private void StopCallbacks()
    {
        lock (callbacks)
        {
            callbacks.ForEach(callback => callback.Dispose());
        }
    }

    private static Uri ToUri(ListenUrl boundUrl) => new(ListenerStatusLine.FormatBoundListenUrl(boundUrl));

    // What a started server observes and controls with, beside what it serves.
    private sealed record ServerInstruments(
        ExchangeRecordSubscriber? Record, CustomProtocolServers Custom, TimeProvider TimeProvider, TimeSpan HookTimeLimit, TextWriter Log);

    // Releases the callbacks, the serving and the data directory's lock even when the recording's pump faulted, then
    // throws that fault (BL-2529). Not try/finally: an await in a finally block compiles to a branch no test can reach.
    private async Task<SurlExitCode> StopServingAsync()
    {
        await stop.CancelAsync();
        var outcome = await serving;

        // The serving goes first, while the recording and the callbacks still subscribe: disposing it ends the WireGuard
        // tunnel's sessions, and each publishes its ended event (BL-2915).
        await composedServing.DisposeAsync();
        var recording = StopRecordingAsync(record).AsTask();
        await recording.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        StopCallbacks();
        stop.Dispose();
        await recording;
        StopFailure = outcome.Failure is { } failure ? string.Join(Environment.NewLine, failure.Lines) : null;
        return outcome.ExitCode;
    }

    private static IReadOnlyCollection<StoreName> NamesOf(IReadOnlyCollection<StoreKind> stores)
    {
        ArgumentNullException.ThrowIfNull(stores);
        return [.. stores.Select(store => (StoreName)store)];
    }
}
