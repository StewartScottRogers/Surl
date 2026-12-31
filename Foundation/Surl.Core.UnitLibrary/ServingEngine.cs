using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// The serving engine: starts one listener per listen URL through the listener seam, hands
/// each accepted connection or datagram flow, with a fresh <see cref="ExchangeContext"/>, to
/// the protocol server registered for the URL's scheme, and shuts down cleanly (ADR-0004;
/// exit codes from ADR-0005). It refuses a connection or flow past its
/// <see cref="ConnectionLimits"/> and cancels an exchange that idles or lasts too long
/// (ADR-0006, sections 1 and 5). A connection for a scheme that is TLS from the first byte
/// reaches its server only after the engine's handshake completed (ADR-0010, section 2).
/// Every connection exchange's context carries the start of its first head clock,
/// <see cref="ExchangeContext.FirstHeadClockStartTimestamp"/>, read from the engine's
/// <see cref="TimeProvider"/> after any <c>Accept</c>-stage delay fault and before that handshake,
/// so a server that times its first head with <see cref="ExchangeContext.GetFirstHeadTimeLeft"/>
/// has one clock over the handshake and that head; a datagram exchange carries none
/// (ADR-0006, Amendment 6, whose decision 5 lists what times its first head otherwise).
/// </summary>
/// <remarks>
/// A listen URL whose scheme belongs to an <see cref="IConnectionProtocolServer"/> gets a
/// connection listener; one whose scheme belongs to an <see cref="IDatagramProtocolServer"/>
/// gets a datagram listener (ADR-0004, section 4). A scheme that an <see cref="IConnectionProtocolServer"/>
/// and an <see cref="IDatagramProtocolServer"/> both list (https with HTTP/3) gets both, bound on one
/// port through <see cref="IListenerFactory.StartSharedPortListenersAsync"/> (ADR-0082, decision 6), unless the listen URL's
/// <see cref="ListenUrl.OnlyTransport"/> names one of the two (ADR-0092, Amendment 1).
/// Datagram flows are served in <c>ServingEngine.Datagrams.cs</c>.
/// </remarks>
public sealed partial class ServingEngine
{
    /// <summary>
    /// How long shutdown waits for exchanges in flight before cancelling them, when the
    /// caller has no reason to choose otherwise.
    /// </summary>
    public static readonly TimeSpan DefaultShutdownGracePeriod = TimeSpan.FromSeconds(5);

    private readonly IListenerFactory listenerFactory;
    private readonly Dictionary<string, IProtocolServer> serversByScheme;
    private readonly Dictionary<string, IDatagramProtocolServer> sharedPortDatagramServersByScheme = new(StringComparer.Ordinal);
    private readonly IExchangeLogFactory exchangeLogFactory;
    private readonly TimeProvider timeProvider;
    private readonly TimeSpan shutdownGracePeriod;
    private readonly ConnectionLimits connectionLimits;
    private readonly IDataConnectionOpener dataConnectionOpener;
    private readonly ExchangeLimits exchangeLimits;
    private readonly ISurlEventPublisher events;
    private readonly IFaultPlan faults;
    private long lastExchangeId;

    /// <summary>
    /// How long a protocol server has to write its refusal to a connection past a connection
    /// limit before the engine closes the connection anyway (ADR-0006, section 5). When the
    /// refusal writer throws anything but an <see cref="OperationCanceledException"/>, completing
    /// the connection's writes before that close has as long again.
    /// </summary>
    public static readonly TimeSpan RefusalWriteDeadline = TimeSpan.FromSeconds(1);

    // The most an Accept-stage hold reads ahead while it watches for the client leaving
    // (ADR-0141, amendment 2, decision 2).
    private const int PeerWatchBufferBytes = 64 * 1024;

    /// <summary>
    /// Creates the engine with ADR-0006's default connection limits,
    /// <see cref="ConnectionLimits.Default"/>.
    /// </summary>
    /// <param name="listenerFactory">Starts the listeners.</param>
    /// <param name="protocolServers">Every protocol server, each answering the schemes it lists.</param>
    /// <param name="exchangeLogFactory">Hands out one log per exchange.</param>
    /// <param name="timeProvider">The one clock: the shutdown grace period and every exchange's time come from it.</param>
    /// <param name="shutdownGracePeriod">
    /// How long shutdown waits for exchanges in flight before cancelling them; zero or more.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Two protocol servers list the same scheme, other than one connection server and one datagram server, or one takes both connections and datagram flows.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shutdownGracePeriod"/> is negative.</exception>
    public ServingEngine(
        IListenerFactory listenerFactory,
        IReadOnlyList<IProtocolServer> protocolServers,
        IExchangeLogFactory exchangeLogFactory,
        TimeProvider timeProvider,
        TimeSpan shutdownGracePeriod)
        : this(listenerFactory, protocolServers, exchangeLogFactory, timeProvider, shutdownGracePeriod, ConnectionLimits.Default)
    {
    }

    /// <summary>
    /// Creates the engine with no data connections: every exchange's
    /// <see cref="ExchangeContext.DataConnections"/> refuses, through
    /// <see cref="RefusingDataConnectionOpener.Instance"/> (ADR-0052, decision 9).
    /// </summary>
    /// <param name="listenerFactory">Starts the listeners.</param>
    /// <param name="protocolServers">Every protocol server, each answering the schemes it lists.</param>
    /// <param name="exchangeLogFactory">Hands out one log per exchange.</param>
    /// <param name="timeProvider">The one clock: the shutdown grace period and every exchange's time come from it.</param>
    /// <param name="shutdownGracePeriod">
    /// How long shutdown waits for exchanges in flight before cancelling them; zero or more.
    /// </param>
    /// <param name="connectionLimits">
    /// How many connections the engine holds at once, and how long one exchange may idle or last.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Two protocol servers list the same scheme, other than one connection server and one datagram server, or one takes both connections and datagram flows.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shutdownGracePeriod"/> is negative.</exception>
    public ServingEngine(
        IListenerFactory listenerFactory,
        IReadOnlyList<IProtocolServer> protocolServers,
        IExchangeLogFactory exchangeLogFactory,
        TimeProvider timeProvider,
        TimeSpan shutdownGracePeriod,
        ConnectionLimits connectionLimits)
        : this(listenerFactory, protocolServers, exchangeLogFactory, timeProvider, shutdownGracePeriod, connectionLimits, RefusingDataConnectionOpener.Instance)
    {
    }

    /// <summary>
    /// Creates the engine with ADR-0006's default exchange limits,
    /// <see cref="ExchangeLimits.Default"/>, in every exchange's <see cref="ExchangeContext.Limits"/>.
    /// </summary>
    /// <param name="listenerFactory">Starts the listeners.</param>
    /// <param name="protocolServers">Every protocol server, each answering the schemes it lists.</param>
    /// <param name="exchangeLogFactory">Hands out one log per exchange.</param>
    /// <param name="timeProvider">The one clock: the shutdown grace period and every exchange's time come from it.</param>
    /// <param name="shutdownGracePeriod">
    /// How long shutdown waits for exchanges in flight before cancelling them; zero or more.
    /// </param>
    /// <param name="connectionLimits">
    /// How many connections the engine holds at once, and how long one exchange may idle or last.
    /// </param>
    /// <param name="dataConnectionOpener">
    /// Opens the FTP data connections each connection exchange asks for through its
    /// <see cref="ExchangeContext.DataConnections"/> (ADR-0052, decision 9). The engine wraps it
    /// per exchange: data bytes restart the exchange's idle clock and reach its log, and what
    /// the server leaves open is disposed when the exchange ends. Data connections do not count
    /// against <paramref name="connectionLimits"/>.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Two protocol servers list the same scheme, other than one connection server and one datagram server, or one takes both connections and datagram flows.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shutdownGracePeriod"/> is negative.</exception>
    public ServingEngine(
        IListenerFactory listenerFactory,
        IReadOnlyList<IProtocolServer> protocolServers,
        IExchangeLogFactory exchangeLogFactory,
        TimeProvider timeProvider,
        TimeSpan shutdownGracePeriod,
        ConnectionLimits connectionLimits,
        IDataConnectionOpener dataConnectionOpener)
        : this(listenerFactory, protocolServers, exchangeLogFactory, timeProvider, shutdownGracePeriod, connectionLimits, dataConnectionOpener, ExchangeLimits.Default)
    {
    }

    /// <summary>
    /// Creates the engine.
    /// </summary>
    /// <param name="listenerFactory">Starts the listeners.</param>
    /// <param name="protocolServers">Every protocol server, each answering the schemes it lists.</param>
    /// <param name="exchangeLogFactory">Hands out one log per exchange.</param>
    /// <param name="timeProvider">The one clock: the shutdown grace period and every exchange's time come from it.</param>
    /// <param name="shutdownGracePeriod">
    /// How long shutdown waits for exchanges in flight before cancelling them; zero or more.
    /// </param>
    /// <param name="connectionLimits">
    /// How many connections the engine holds at once, and how long one exchange may idle or last.
    /// </param>
    /// <param name="dataConnectionOpener">
    /// Opens the FTP data connections each connection exchange asks for through its
    /// <see cref="ExchangeContext.DataConnections"/> (ADR-0052, decision 9). The engine wraps it
    /// per exchange: data bytes restart the exchange's idle clock and reach its log, and what
    /// the server leaves open is disposed when the exchange ends. Data connections do not count
    /// against <paramref name="connectionLimits"/>.
    /// </param>
    /// <param name="exchangeLimits">
    /// The limits every exchange's <see cref="ExchangeContext.Limits"/> holds, as the command line
    /// gave them (ADR-0006, sections 1 and 6); the engine's own TLS handshake on a listen URL that
    /// is TLS from the first byte runs within their head timeout.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Two protocol servers list the same scheme, other than one connection server and one datagram server, or one takes both connections and datagram flows.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shutdownGracePeriod"/> is negative.</exception>
    public ServingEngine(
        IListenerFactory listenerFactory,
        IReadOnlyList<IProtocolServer> protocolServers,
        IExchangeLogFactory exchangeLogFactory,
        TimeProvider timeProvider,
        TimeSpan shutdownGracePeriod,
        ConnectionLimits connectionLimits,
        IDataConnectionOpener dataConnectionOpener,
        ExchangeLimits exchangeLimits)
        : this(
            listenerFactory, protocolServers, exchangeLogFactory, timeProvider, shutdownGracePeriod,
            connectionLimits, dataConnectionOpener, exchangeLimits, DiscardingSurlEventPublisher.Instance)
    {
    }

    /// <summary>
    /// Creates the engine with no fault plan: every exchange's <see cref="ExchangeContext.Faults"/> is
    /// <see cref="EmptyFaultPlan.Instance"/>, so nothing misbehaves on purpose.
    /// </summary>
    /// <param name="listenerFactory">Starts the listeners.</param>
    /// <param name="protocolServers">Every protocol server, each answering the schemes it lists.</param>
    /// <param name="exchangeLogFactory">Hands out one log per exchange.</param>
    /// <param name="timeProvider">The one clock: the shutdown grace period and every exchange's time come from it.</param>
    /// <param name="shutdownGracePeriod">
    /// How long shutdown waits for exchanges in flight before cancelling them; zero or more.
    /// </param>
    /// <param name="connectionLimits">
    /// How many connections the engine holds at once, and how long one exchange may idle or last.
    /// </param>
    /// <param name="dataConnectionOpener">
    /// Opens the FTP data connections each connection exchange asks for through its
    /// <see cref="ExchangeContext.DataConnections"/> (ADR-0052, decision 9).
    /// </param>
    /// <param name="exchangeLimits">The limits every exchange's <see cref="ExchangeContext.Limits"/> holds.</param>
    /// <param name="events">
    /// The instance's event stream (ADR-0124, decision 1): every exchange's
    /// <see cref="ExchangeContext.Events"/>, and where the engine publishes each exchange's
    /// <see cref="ExchangeStartedEvent"/>, its <see cref="ExchangeBytesEvent"/>s in the order they
    /// crossed the connection, flow or data connections (only while it wants bytes), and its
    /// <see cref="ExchangeEndedEvent"/>. The exchange log is unchanged by it.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Two protocol servers list the same scheme, other than one connection server and one datagram server, or one takes both connections and datagram flows.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shutdownGracePeriod"/> is negative.</exception>
    public ServingEngine(
        IListenerFactory listenerFactory,
        IReadOnlyList<IProtocolServer> protocolServers,
        IExchangeLogFactory exchangeLogFactory,
        TimeProvider timeProvider,
        TimeSpan shutdownGracePeriod,
        ConnectionLimits connectionLimits,
        IDataConnectionOpener dataConnectionOpener,
        ExchangeLimits exchangeLimits,
        ISurlEventPublisher events)
        : this(
            listenerFactory, protocolServers, exchangeLogFactory, timeProvider, shutdownGracePeriod,
            connectionLimits, dataConnectionOpener, exchangeLimits, events, EmptyFaultPlan.Instance)
    {
    }

    /// <summary>
    /// Creates the engine.
    /// </summary>
    /// <param name="listenerFactory">Starts the listeners.</param>
    /// <param name="protocolServers">Every protocol server, each answering the schemes it lists.</param>
    /// <param name="exchangeLogFactory">Hands out one log per exchange.</param>
    /// <param name="timeProvider">The one clock: the shutdown grace period, every exchange's time and every fault rule's delay come from it.</param>
    /// <param name="shutdownGracePeriod">
    /// How long shutdown waits for exchanges in flight before cancelling them; zero or more.
    /// </param>
    /// <param name="connectionLimits">
    /// How many connections the engine holds at once, and how long one exchange may idle or last.
    /// </param>
    /// <param name="dataConnectionOpener">
    /// Opens the FTP data connections each connection exchange asks for through its
    /// <see cref="ExchangeContext.DataConnections"/> (ADR-0052, decision 9).
    /// </param>
    /// <param name="exchangeLimits">The limits every exchange's <see cref="ExchangeContext.Limits"/> holds.</param>
    /// <param name="events">The instance's event stream (ADR-0124, decision 1).</param>
    /// <param name="faults">
    /// The instance's fault plan (ADR-0124, decision 4): every exchange's
    /// <see cref="ExchangeContext.Faults"/>. The engine asks it at <see cref="FaultStage.Accept"/>
    /// for each connection and flow, before any byte and before an implicit TLS handshake, and
    /// applies what it finds: a <see cref="FaultKind.Delay"/> holds the exchange on
    /// <paramref name="timeProvider"/> with the idle clock stopped; a <see cref="FaultKind.Drop"/>
    /// aborts the connection, or leaves the flow unanswered, before the server sees it - or, with
    /// <see cref="FaultRule.AfterBytes"/>, once the server has sent that many bytes, closing the
    /// connection gracefully instead when <see cref="FaultRule.Close"/> is
    /// <see cref="FaultClose.Graceful"/>. Each application publishes a <see cref="FaultAppliedEvent"/> on
    /// <paramref name="events"/>; a drop's event carries <see cref="FaultAppliedEvent.Close"/>, how the
    /// engine ended it (<see cref="FaultClose.Reset"/> for a datagram flow, except that an
    /// <see cref="IGracefulCutDatagramProtocolServer"/> under a graceful rule with
    /// <see cref="FaultRule.AfterBytes"/>, on a listen URL it says it closes gracefully, is handed an
    /// <see cref="IGracefullyCutDatagramFlow"/>, closes its connection with no error at the count, and its event
    /// is <see cref="FaultClose.Graceful"/>).
    /// </param>
    /// <exception cref="ArgumentException">
    /// Two protocol servers list the same scheme, other than one connection server and one datagram server, or one takes both connections and datagram flows.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shutdownGracePeriod"/> is negative.</exception>
    public ServingEngine(
        IListenerFactory listenerFactory,
        IReadOnlyList<IProtocolServer> protocolServers,
        IExchangeLogFactory exchangeLogFactory,
        TimeProvider timeProvider,
        TimeSpan shutdownGracePeriod,
        ConnectionLimits connectionLimits,
        IDataConnectionOpener dataConnectionOpener,
        ExchangeLimits exchangeLimits,
        ISurlEventPublisher events,
        IFaultPlan faults)
    {
        ArgumentNullException.ThrowIfNull(listenerFactory);
        ArgumentNullException.ThrowIfNull(protocolServers);
        ArgumentNullException.ThrowIfNull(exchangeLogFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(connectionLimits);
        ArgumentNullException.ThrowIfNull(dataConnectionOpener);
        ArgumentNullException.ThrowIfNull(exchangeLimits);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(faults);
        ArgumentOutOfRangeException.ThrowIfLessThan(shutdownGracePeriod, TimeSpan.Zero);

        this.listenerFactory = listenerFactory;
        serversByScheme = MapServersByScheme(protocolServers);
        this.exchangeLogFactory = exchangeLogFactory;
        this.timeProvider = timeProvider;
        this.shutdownGracePeriod = shutdownGracePeriod;
        this.connectionLimits = connectionLimits;
        this.dataConnectionOpener = dataConnectionOpener;
        this.exchangeLimits = exchangeLimits;
        this.events = events;
        this.faults = faults;
    }

    /// <summary>
    /// Makes the source of non-secret generated identifiers each exchange's
    /// <see cref="ExchangeContext.Identifiers"/> (ADR-0124, decision 6): called once per exchange with its
    /// <see cref="ExchangeContext.ExchangeId"/>. Null, the default, leaves the context's cryptographic source.
    /// </summary>
    public Func<long, IIdentifierRandom>? IdentifiersForExchange { get; init; }

    /// <summary>
    /// Listens on every listen URL and serves until <paramref name="cancellationToken"/> is
    /// cancelled, then stops accepting, waits up to the shutdown grace period for the exchanges
    /// in flight, cancels any still running, and waits for them to end.
    /// </summary>
    /// <param name="listenUrls">What to listen on; at least one.</param>
    /// <param name="cancellationToken">Cancelled to stop serving, as by Ctrl+C or SIGTERM.</param>
    /// <returns>
    /// <see cref="SurlExitCode.Ok"/> once stopped, cancellation during startup included;
    /// <see cref="SurlExitCode.UnsupportedProtocol"/>, before any listener starts, when a listen
    /// URL's scheme has no connection or datagram server, or none for the listener its
    /// <see cref="ListenUrl.OnlyTransport"/> names; <see cref="SurlExitCode.CouldNotResolveHost"/> or
    /// <see cref="SurlExitCode.BindFailed"/> when a listener cannot bind, after stopping every
    /// listener already started.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="listenUrls"/> is empty.</exception>
    public async Task<SurlExitCode> ServeAsync(IReadOnlyList<ListenUrl> listenUrls, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listenUrls);

        if (listenUrls.Count == 0)
        {
            throw new ArgumentException("The engine needs at least one listen URL.", nameof(listenUrls));
        }

        var servers = FindServers(listenUrls);

        if (servers is null)
        {
            return SurlExitCode.UnsupportedProtocol;
        }

        var started = new List<StartedListener>();
        var startupFailure = await CaptureFailureAsync(() => StartListenersAsync(listenUrls, servers, started, cancellationToken));

        if (startupFailure is not null)
        {
            // A listener that fails to stop does not hide why startup failed.
            _ = await StopListenersAsync(started);

            return MapStartupFailure(startupFailure.SourceException, cancellationToken) ?? await RethrowAsync(startupFailure);
        }

        await ServeUntilCancelledAsync(started, cancellationToken);

        return SurlExitCode.Ok;
    }

    // A scheme belongs to one server, except that a connection server and a datagram server may
    // share one: its listen URLs then bind both transports on one port (ADR-0082, decision 6).
    private Dictionary<string, IProtocolServer> MapServersByScheme(IReadOnlyList<IProtocolServer> protocolServers)
    {
        RefuseServersThatTakeBothTransports(protocolServers);

        var serversByScheme = new Dictionary<string, IProtocolServer>(StringComparer.Ordinal);

        foreach (var scheme in protocolServers.SelectMany(server => server.Schemes, (server, scheme) => (server, scheme)))
        {
            if (!serversByScheme.TryAdd(scheme.scheme, scheme.server) && !TryShareThePort(serversByScheme, scheme.scheme, scheme.server))
            {
                throw new ArgumentException(
                    $"Two protocol servers list the scheme '{scheme.scheme}'.", nameof(protocolServers));
            }
        }

        return serversByScheme;
    }

    // Pairs a connection server and a datagram server listing one scheme, the connection server
    // serving the listen URL and the datagram server riding its port; false for any other pair.
    private bool TryShareThePort(Dictionary<string, IProtocolServer> serversByScheme, string scheme, IProtocolServer server)
    {
        var registered = serversByScheme[scheme];
        var connectionServer = registered as IConnectionProtocolServer ?? server as IConnectionProtocolServer;
        var datagramServer = server as IDatagramProtocolServer ?? registered as IDatagramProtocolServer;
        if (connectionServer is null || datagramServer is null || !sharedPortDatagramServersByScheme.TryAdd(scheme, datagramServer))
        {
            return false;
        }

        serversByScheme[scheme] = connectionServer;
        return true;
    }

    // A server takes connections or flows, never both (ADR-0004, section 4).
    private static void RefuseServersThatTakeBothTransports(IReadOnlyList<IProtocolServer> protocolServers)
    {
        foreach (var server in protocolServers)
        {
            if (server is IConnectionProtocolServer and IDatagramProtocolServer)
            {
                throw new ArgumentException(
                    $"The protocol server for '{string.Join("', '", server.Schemes)}' takes both connections and datagram flows.",
                    nameof(protocolServers));
            }
        }
    }

    // Runs work and hands back what it threw instead of throwing it, so the caller cleans up
    // with an await outside any catch or finally block.
    private static async Task<ExceptionDispatchInfo?> CaptureFailureAsync(Func<Task> work)
    {
        try
        {
            await work();

            return null;
        }
        catch (Exception exception)
        {
            return ExceptionDispatchInfo.Capture(exception);
        }
    }

    // A bind failure and the caller's own cancellation are outcomes with an exit code (ADR-0005);
    // anything else has none.
    private static SurlExitCode? MapStartupFailure(Exception failure, CancellationToken cancellationToken) =>
        failure switch
        {
            ListenerBindException bindFailure => MapBindFailure(bindFailure.Failure),
            OperationCanceledException when cancellationToken.IsCancellationRequested => SurlExitCode.Ok,
            _ => null,
        };

    // Awaiting the returned task rethrows the failure with its original stack trace.
    private static Task<SurlExitCode> RethrowAsync(ExceptionDispatchInfo failure) =>
        Task.FromException<SurlExitCode>(failure.SourceException);

    private static SurlExitCode MapBindFailure(ListenerBindFailure failure) =>
        failure == ListenerBindFailure.HostNotFound ? SurlExitCode.CouldNotResolveHost : SurlExitCode.BindFailed;

    // Disposes every listener, even after one fails to dispose, and hands back the first failure.
    private static async Task<ExceptionDispatchInfo?> StopListenersAsync(IEnumerable<StartedListener> listeners)
    {
        ExceptionDispatchInfo? firstFailure = null;

        foreach (var listener in listeners)
        {
            var failure = await CaptureFailureAsync(() => listener.Listener.DisposeAsync().AsTask());

            firstFailure ??= failure;
        }

        return firstFailure;
    }

    // An exchange the engine cancelled ends gracefully, whatever limit cancelled it (ADR-0006,
    // section 5), and so does one whose TLS handshake failed; a server that threw for any other
    // reason failed the exchange, and the caller aborts its connection.
    private bool NoteHowTheExchangeEnded(
        Exception? failure, IExchangeLog log, long exchangeId, ExchangeCancellation? cancellation)
    {
        var (note, failed) = DescribeHowTheExchangeEnded(failure, exchangeId, cancellation);

        if (note is not null)
        {
            log.Note(note);
        }

        return failed;
    }

    // A server's own STARTTLS or AUTH TLS upgrade that failed is the client's handshake
    // failing, not a server fault (ADR-0010, section 2), so its connection is only closed.
    private (string? Note, bool Failed) DescribeHowTheExchangeEnded(
        Exception? failure, long exchangeId, ExchangeCancellation? cancellation) =>
        (failure, cancellation) switch
        {
            (null or OperationCanceledException, { } reason) => (DescribeCancellation(exchangeId, reason), false),
            (null, null) => (null, false),
            (TlsHandshakeException handshakeFailure, _) => ($"TLS handshake failed: {handshakeFailure.OperatorReason}", false),
            (IOException { InnerException: SocketException { SocketErrorCode: var closeCode } }, _)
                when IsClientClose(closeCode) =>
                ($"Exchange {exchangeId} ended: the client closed the connection ({closeCode}).", false),
            ({ } thrown, _) =>
                ($"Exchange {exchangeId} ended because the protocol server threw {thrown.GetType().Name}: {LoggedFailure.Describe(thrown)}", true),
        };

    // The socket errors a peer going away leaves behind, the same three AcceptFailureClassifier
    // treats as a peer leaving; Shutdown is a broken pipe on Linux and macOS.
    private static bool IsClientClose(SocketError code) =>
        code is SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.Shutdown;

    private string DescribeCancellation(long exchangeId, ExchangeCancellation cancellation) =>
        cancellation switch
        {
            ExchangeCancellation.IdleTimeout =>
                $"Exchange {exchangeId} cancelled: no byte moved for the idle timeout of {FormatSeconds(connectionLimits.IdleTimeout)} s.",
            ExchangeCancellation.MaxExchangeDuration =>
                $"Exchange {exchangeId} cancelled: it reached the maximum exchange duration of {FormatSeconds(connectionLimits.MaxExchangeDuration)} s.",
            _ => $"Exchange {exchangeId} cancelled at shutdown.",
        };

    private static string FormatSeconds(TimeSpan duration) =>
        duration.TotalSeconds.ToString(CultureInfo.InvariantCulture);

    // Each listen URL's servers, or null when one listen URL is left with no listener to bind.
    private ListenUrlServers[]? FindServers(IReadOnlyList<ListenUrl> listenUrls)
    {
        var servers = new ListenUrlServers[listenUrls.Count];

        for (var index = 0; index < servers.Length; index++)
        {
            if (FindServers(listenUrls[index]) is not { } found)
            {
                return null;
            }

            servers[index] = found;
        }

        return servers;
    }

    // The servers one listen URL binds a listener for: every one its scheme has, or only the one
    // its OnlyTransport names (ADR-0092, Amendment 1); null when that leaves none.
    private ListenUrlServers? FindServers(ListenUrl listenUrl)
    {
        var server = serversByScheme.GetValueOrDefault(listenUrl.Scheme);
        var connectionServer = listenUrl.OnlyTransport is null or ListenTransport.Connections
            ? server as IConnectionProtocolServer
            : null;
        var datagramServer = listenUrl.OnlyTransport is null or ListenTransport.Datagrams
            ? server as IDatagramProtocolServer ?? sharedPortDatagramServersByScheme.GetValueOrDefault(listenUrl.Scheme)
            : null;

        return connectionServer is null && datagramServer is null
            ? null
            : new ListenUrlServers(connectionServer, datagramServer);
    }

    private async Task StartListenersAsync(
        IReadOnlyList<ListenUrl> listenUrls,
        ListenUrlServers[] servers,
        List<StartedListener> started,
        CancellationToken cancellationToken)
    {
        for (var index = 0; index < servers.Length; index++)
        {
            var listenUrl = listenUrls[index];
            var (connectionServer, datagramServer) = servers[index];
            if (connectionServer is not null && datagramServer is not null)
            {
                started.AddRange(await StartSharedPortListenersAsync(listenUrl, connectionServer, datagramServer, cancellationToken));
                continue;
            }

            started.Add(datagramServer is not null
                ? await StartDatagramListenerAsync(listenUrl, datagramServer, cancellationToken)
                : await StartConnectionListenerAsync(listenUrl, connectionServer!, cancellationToken));
        }
    }

    // The servers a listen URL binds listeners for; at least one is set, and both share one port.
    private readonly record struct ListenUrlServers(
        IConnectionProtocolServer? ConnectionServer, IDatagramProtocolServer? DatagramServer);

    // The connection listener and, on its port, the datagram listener of a scheme two servers
    // share (ADR-0082, decision 6).
    private async Task<StartedListener[]> StartSharedPortListenersAsync(
        ListenUrl listenUrl,
        IConnectionProtocolServer connectionServer,
        IDatagramProtocolServer datagramServer,
        CancellationToken cancellationToken)
    {
        var listeners = await listenerFactory.StartSharedPortListenersAsync(listenUrl, cancellationToken);

        return
        [
            StartedConnectionListener(listeners.ConnectionListener, connectionServer),
            StartedDatagramListener(listeners.DatagramListener, datagramServer),
        ];
    }

    private async Task<StartedListener> StartConnectionListenerAsync(
        ListenUrl listenUrl, IConnectionProtocolServer server, CancellationToken cancellationToken)
    {
        var listener = await listenerFactory.StartConnectionListenerAsync(listenUrl, cancellationToken);

        return StartedConnectionListener(listener, server);
    }

    private StartedListener StartedConnectionListener(IConnectionListener listener, IConnectionProtocolServer server)
    {
        listener.ReportRefusedPeersTo((peer, reason) => PublishPeerRefused(listener.ListenUrl, peer, reason));
        listener.ReportDroppedConnectionsTo(reason => NoteOutsideExchange(
            $"Dropped a connection on {ReportedListenUrl.Format(listener.ListenUrl)} before an exchange opened: {reason}"));

        return new(
            listener,
            state =>
            {
                var route = new AcceptedConnectionRoute(
                    listener.ListenUrl, server, state.Admission, state.ShutdownToken, state.StopAccepting.Token, state.LingeringCloseEnd);

                return AcceptUntilStoppedAsync(listener.ListenUrl, token => AcceptConnectionAsync(listener, route, token), state);
            });
    }

    // A listener closed a connection unanswered because its peer is not one it admits (ADR-0218, decision 6).
    // It has no exchange, so it is an event with no exchange ID and a note outside any exchange (ADR-0028).
    private void PublishPeerRefused(ListenUrl listenUrl, EndPoint? peer, string reason)
    {
        var reportedListenUrl = ReportedListenUrl.Format(listenUrl);
        NoteOutsideExchange($"Refused a connection from {peer?.ToString() ?? "an unreadable peer"} on {reportedListenUrl}: {reason}.");
        events.Publish(new PeerRefusedEvent(reportedListenUrl, listenUrl.Scheme, peer, reason));
    }

    private async Task ServeUntilCancelledAsync(List<StartedListener> listeners, CancellationToken cancellationToken)
    {
        var stopAccepting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var giveUpOnExchanges = new CancellationTokenSource();
        var inFlight = new InFlightExchanges();
        var endLingering = new CancellationTokenSource();
        var state = new ServingState(
            new ConnectionAdmission(connectionLimits.MaxConnections, connectionLimits.MaxConnectionsPerAddress),
            inFlight,
            stopAccepting,
            giveUpOnExchanges.Token,
            endLingering.Token);
        var acceptLoops = listeners.Select(listener => listener.AcceptUntilStoppedAsync(state)).ToArray();

        var acceptFailure = await CaptureFailureAsync(() => Task.WhenAll(acceptLoops));

        var stopFailure = await StopListenersAsync(listeners);

        await inFlight.WaitForAllAsync(shutdownGracePeriod, timeProvider, giveUpOnExchanges, endLingering);
        stopAccepting.Dispose();
        giveUpOnExchanges.Dispose();
        endLingering.Dispose();
        (acceptFailure ?? stopFailure)?.Throw();
    }

    // Accepts until stopAccepting is cancelled, starting each exchange or refusal the listener
    // hands over. A listener that fails to accept cancels it, so every other listener stops
    // too, and the failure reaches the caller of ServeAsync. An IOException is also noted, with
    // why, since its own message does not say (ADR-0207, Amendment 6).
    private async Task AcceptUntilStoppedAsync(
        ListenUrl listenUrl, Func<CancellationToken, Task<Func<Task>>> acceptNextAsync, ServingState state)
    {
        try
        {
            while (true)
            {
                state.InFlight.Start(await acceptNextAsync(state.StopAccepting.Token));
            }
        }
        catch (OperationCanceledException) when (state.StopAccepting.IsCancellationRequested)
        {
        }
        catch (IOException failure)
        {
            state.StopAccepting.Cancel();
            NoteOutsideExchange($"Accepting on {ReportedListenUrl.Format(listenUrl)} failed: {LoggedFailure.Describe(failure)}");
            throw;
        }
        catch
        {
            state.StopAccepting.Cancel();
            throw;
        }
    }

    // Accepts one connection and hands back what to run for it. A connection past a connection
    // limit is refused, uncounted, and never becomes an exchange.
    private async Task<Func<Task>> AcceptConnectionAsync(
        IConnectionListener listener, AcceptedConnectionRoute route, CancellationToken cancellationToken)
    {
        var connection = await listener.AcceptAsync(cancellationToken);
        var remoteEndPoint = connection.RemoteEndPoint;

        return route.Admission.TryAdmit(remoteEndPoint) is { } refusal
            ? () => RefuseAsync(connection, route, refusal)
            : () => RunExchangeAsync(connection, remoteEndPoint, route);
    }

    // A plaintext connection gets the server's refusal, if it writes one, within the refusal
    // deadline; a secure one is closed before any handshake (ADR-0006, section 5). A limit never
    // resets a connection: whatever the writer did, the connection is closed gracefully by
    // disposing it. When the writer threw anything but an OperationCanceledException (which is how
    // the deadline and shutdown end it), the engine notes why and first completes the writes, best
    // effort, within a refusal deadline of its own (ADR-0004, section 2).
    private async Task RefuseAsync(IConnection connection, AcceptedConnectionRoute route, ConnectionRefusal refusal)
    {
        connection.EndLingeringCloseWhenCancelled(route.LingeringCloseEnd);
        NoteRefusal("a connection", connection.RemoteEndPoint, refusal);

        if (route.Server is IConnectionRefusalWriter writer && !route.ListenUrl.IsImplicitTls)
        {
            await SettleBeforeRefusalAsync(route.StopAcceptingToken);

            var failure = await CaptureFailureAsync(() => WaitWithinRefusalDeadlineAsync(
                token => writer.WriteRefusalAsync(connection, refusal, route.ListenUrl.Scheme, token), route.ShutdownToken));

            if (failure is { SourceException: not OperationCanceledException and var writeFailure })
            {
                NoteOutsideExchange(
                    $"The refusal for {connection.RemoteEndPoint} could not be written ({writeFailure.GetType().Name}: {LoggedFailure.Describe(writeFailure)}); closing the connection gracefully.");

                // A failure to complete the writes is ignored: the connection is disposed next either way.
                await CaptureFailureAsync(() => WaitWithinRefusalDeadlineAsync(connection.CompleteWritesAsync, route.ShutdownToken));
            }
        }

        await CaptureFailureAsync(() => connection.DisposeAsync().AsTask());
    }

    // Gives the client time to finish checking its own connect before the refusal and its close reach it.
    // The wait ends when the engine stops accepting, so shutdown never waits on it.
    private async Task SettleBeforeRefusalAsync(CancellationToken stopAcceptingToken)
    {
        if (connectionLimits.RefusalSettleDelay > TimeSpan.Zero)
        {
            await Task.Delay(connectionLimits.RefusalSettleDelay, timeProvider, stopAcceptingToken).ContinueWith(
                static _ => { }, TaskScheduler.Default);
        }
    }

    // A refusal has no exchange, so its note goes to the log outside any exchange (ADR-0028).
    // A log that fails to take it does not stop the refusal.
    private void NoteRefusal(string what, EndPoint remoteEndPoint, ConnectionRefusal refusal)
    {
        var limit = refusal == ConnectionRefusal.TooManyConnectionsFromAddress
            ? $"--max-connections-per-address {connectionLimits.MaxConnectionsPerAddress}"
            : $"--max-connections {connectionLimits.MaxConnections}";

        NoteOutsideExchange($"Refused {what} from {remoteEndPoint}: past {limit}.");
    }

    // A log that fails to take a note does not stop what the note is about.
    private void NoteOutsideExchange(string note)
    {
        try
        {
            exchangeLogFactory.NoteOutsideExchange(note);
        }
        catch (Exception)
        {
        }
    }

    // Runs one step of a refusal - writing it, or completing the writes after its writer threw -
    // for at most RefusalWriteDeadline. The engine stops waiting at the deadline or shutdown even
    // for a step that ignores the token, so no step holds a refused connection or flow longer.
    private async Task WaitWithinRefusalDeadlineAsync(
        Func<CancellationToken, ValueTask> refusalStepAsync, CancellationToken shutdownToken)
    {
        using var deadline = new CancellationTokenSource(RefusalWriteDeadline, timeProvider);
        using var deadlineOrShutdown = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, shutdownToken);

        await refusalStepAsync(deadlineOrShutdown.Token).AsTask().WaitAsync(deadlineOrShutdown.Token);
    }

    // Whatever the server or the log throws, the connection is disposed, and aborted first when
    // the exchange failed; then, whatever happened, it stops counting against the connection
    // limits.
    private async Task RunExchangeAsync(IConnection connection, EndPoint remoteEndPoint, AcceptedConnectionRoute route)
    {
        try
        {
            connection.EndLingeringCloseWhenCancelled(route.LingeringCloseEnd);
            using var deadlines = new ExchangeDeadlines(connectionLimits, timeProvider, route.ShutdownToken);
            var logFailure = await CaptureFailureAsync(
                () => ReadHeaderThenServeAsync(connection, route, deadlines));

            if (logFailure is { SourceException: var unlogged })
            {
                // The exchange's own log may be what failed, or may never have existed.
                NoteOutsideExchange(
                    $"Aborted the connection from {remoteEndPoint}: its exchange could not be opened or logged ({unlogged.GetType().Name}: {LoggedFailure.Describe(unlogged)})");
                connection.Abort();
            }

            await CaptureFailureAsync(() => connection.DisposeAsync().AsTask());
        }
        finally
        {
            route.Admission.Release(remoteEndPoint);
        }
    }

    private async Task ServeAndLogExchangeAsync(
        IConnection connection, AcceptedConnectionRoute route, ExchangeDeadlines deadlines)
    {
        var (exchangeId, log, context, bytesLog, redaction) = OpenExchange(
            route.ListenUrl, route.Server, connection.LocalEndPoint, connection.RemoteEndPoint, deadlines, connection as ProxyProtocolConnection);
        connection.UseTlsLoginJudge(new ExchangeTlsLoginJudge(context));

        try
        {
            var recordingConnection = new RecordingConnection(connection, bytesLog);
            var dataConnections = new ExchangeDataConnections(dataConnectionOpener, bytesLog.PayloadLog, deadlines)
            {
                LingeringCloseEnd = route.LingeringCloseEnd,
                ProxyProtocolHeaderClock = ReadsProxyProtocolHeader ? timeProvider : null,
            };
            var failure = await CaptureFailureAsync(() => FaultThenSecureThenServeAsync(
                recordingConnection, route, deadlines, context with { DataConnections = dataConnections }, dataConnections));

            // Never throws: a data connection that fails to dispose does not stop the exchange ending.
            await dataConnections.DisposeAsync();

            if (NoteHowTheExchangeEnded(failure?.SourceException, log, exchangeId, deadlines.Reason))
            {
                connection.Abort();
            }

            log.Note($"Exchange {exchangeId} ended; closing the connection.");
        }
        finally
        {
            PublishExchangeEnded(exchangeId, bytesLog, redaction);
        }
    }

    // The Accept-stage fault acts before any byte, the TLS handshake included (ADR-0124,
    // decision 4): a drop without after-bytes aborts the connection unserved; one with
    // after-bytes lets the server send that many.
    private async Task FaultThenSecureThenServeAsync(
        RecordingConnection connection, AcceptedConnectionRoute route, ExchangeDeadlines deadlines, ExchangeContext context,
        ExchangeDataConnections dataConnections)
    {
        var (drop, left) = await ApplyAcceptDelayOrFindDropAsync(context, deadlines, connection);

        if (left is PeerWatchOutcome.PeerClosed or PeerWatchOutcome.PeerReset)
        {
            // The client left during the hold (ADR-0141, amendment 2, decision 4): the exchange
            // ends unserved, closed gracefully after a half-close and aborted after a reset.
            if (left is PeerWatchOutcome.PeerReset)
            {
                connection.Abort();
            }
        }
        else if (drop is null)
        {
            await SecureThenServeAsync(connection, route, deadlines, context);
        }
        else if (drop.AfterBytes is long afterBytes and > 0)
        {
            var graceful = drop.Close == FaultClose.Graceful;
            var budget = new ExchangeDropBudget(
                afterBytes,
                () => NoteAndPublishAfterBytes(drop, context, afterBytes, graceful),
                graceful,
                failure => context.Log.Note(
                    $"Exchange {context.ExchangeId} could not close a connection after the cut by fault rule {drop.Id}: {failure.GetType().Name}: {LoggedFailure.Describe(failure)}"));
            dataConnections.DropBudget = budget;
            var dropping = new DroppingAfterBytesConnection(connection, budget);
            await SecureThenServeAsync(dropping, route, deadlines, context);
        }
        else
        {
            NoteAndPublishDrop(drop, context, "before any byte");
            connection.Abort();
        }
    }

    // Asks the plan at Accept. A Delay rule holds the exchange, with its idle clock stopped, and
    // yields null; a Drop rule is handed back for the caller to apply; any other kind a plan may
    // hand back at Accept is not the engine's to apply.
    // A connection exchange's hold also ends when the client leaves (ADR-0141, amendment 2); a
    // datagram flow passes no connection and is held for the full delay.
    private async Task<(FaultRule? Drop, PeerWatchOutcome Left)> ApplyAcceptDelayOrFindDropAsync(
        ExchangeContext context, ExchangeDeadlines deadlines, IConnection? connection)
    {
        var point = new FaultPoint(FaultStage.Accept)
        {
            ExchangeId = context.ExchangeId,
            ListenUrl = ReportedListenUrl.Format(context.ListenUrl),
            Scheme = context.ListenUrl.Scheme,
        };
        var rule = await faults.FindAsync(point, context.CancellationToken);

        if (rule is { Kind: FaultKind.Delay })
        {
            var delay = TimeSpan.FromMilliseconds(rule.DelayMilliseconds ?? 0);
            context.Log.Note($"Exchange {context.ExchangeId} held for {FormatSeconds(delay)} s by fault rule {rule.Id}.");
            PublishFaultApplied(rule, context, null);
            deadlines.PauseIdleClock();
            PeerWatchOutcome left;

            try
            {
                left = await HoldForDelayOrPeerLeavingAsync(delay, connection, context.CancellationToken);
            }
            finally
            {
                deadlines.RestartIdleClock();
            }

            if (left is PeerWatchOutcome.PeerClosed or PeerWatchOutcome.PeerReset)
            {
                var how = left is PeerWatchOutcome.PeerReset ? "reset" : "closed";
                context.Log.Note($"Exchange {context.ExchangeId}: the client {how} the connection during the hold by fault rule {rule.Id}.");
                return (null, left);
            }
        }

        return (rule is { Kind: FaultKind.Drop } ? rule : null, PeerWatchOutcome.NotWatched);
    }

    // Waits out the delay, or until the client half-closes or resets, whichever comes first.
    // Bytes the client sent are read ahead into the connection's bounded buffer and kept for the
    // server's next read. Shutdown cancels the wait with OperationCanceledException as before.
    // However the hold ends, this returns only once the watch has finished, so no watch call is
    // still running when the handshake or the server's first read starts. One rule says whether the
    // client left (ADR-0141, amendment 5): whichever ends first decides. A PeerClosed or PeerReset
    // the watch reports only after the delay has run out is ignored, and the handshake or the
    // server's first read meets the close or reset itself.
    private async Task<PeerWatchOutcome> HoldForDelayOrPeerLeavingAsync(
        TimeSpan delay, IConnection? connection, CancellationToken cancellationToken)
    {
        using var holdEnded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var hold = Task.Delay(delay, timeProvider, holdEnded.Token);
        var watch = connection is null ? Task.FromResult(PeerWatchOutcome.NotWatched) : WatchForPeerLeavingAsync(connection, holdEnded.Token);
        var left = PeerWatchOutcome.NotWatched;
        var failure = await CaptureFailureAsync(async () => left = await WaitForDelayOrPeerLeavingAsync(hold, watch));

        holdEnded.Cancel();
        await watch;
        failure?.Throw();

        return left;
    }

    // How the peer left, when its watch said so first; otherwise NotWatched, once the delay has run out.
    private static async Task<PeerWatchOutcome> WaitForDelayOrPeerLeavingAsync(Task hold, Task<PeerWatchOutcome> watch)
    {
        if (await Task.WhenAny(hold, watch) == watch)
        {
            var left = await watch;

            if (left is PeerWatchOutcome.PeerClosed or PeerWatchOutcome.PeerReset)
            {
                return left;
            }
        }

        await hold;

        return PeerWatchOutcome.NotWatched;
    }

    private static async Task<PeerWatchOutcome> WatchForPeerLeavingAsync(IConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            return await connection.WatchForPeerCloseAsync(PeerWatchBufferBytes, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PeerWatchOutcome.NotWatched;
        }
        catch (IOException)
        {
            return PeerWatchOutcome.PeerReset;
        }
    }

    // A graceful cut is told apart from a reset drop by its note (ADR-0188, decision 3) and by its
    // event's Close, which says how the engine ended it, not what the rule asked (ADR-0188,
    // amendment 4).
    private void NoteAndPublishAfterBytes(FaultRule rule, ExchangeContext context, long afterBytes, bool graceful)
    {
        if (graceful)
        {
            context.Log.Note(
                $"Exchange {context.ExchangeId} cut after {afterBytes} bytes sent by fault rule {rule.Id}, closing gracefully.");
            PublishFaultApplied(rule, context, FaultClose.Graceful);
        }
        else
        {
            NoteAndPublishDrop(rule, context, $"after {afterBytes} bytes sent");
        }
    }

    private void NoteAndPublishDrop(FaultRule rule, ExchangeContext context, string when)
    {
        context.Log.Note($"Exchange {context.ExchangeId} dropped {when} by fault rule {rule.Id}.");
        PublishFaultApplied(rule, context, FaultClose.Reset);
    }

    private void PublishFaultApplied(FaultRule rule, ExchangeContext context, FaultClose? close) =>
        events.Publish(new FaultAppliedEvent(
            rule.Id, rule.Kind, FaultStage.Accept, context.ExchangeId, ReportedListenUrl.Format(context.ListenUrl))
        {
            Close = close,
        });

    // The connection's first head clock starts here, past any Accept-stage hold, and the context carries
    // its start so the server can time its first head with what is left (ADR-0006, Amendment 6). A
    // listen URL that is TLS from the first byte (ListenUrl.IsImplicitTls) then gets its handshake, which
    // that clock covers, and the server sees the connection only once it completed (ADR-0010, section 2).
    private async Task SecureThenServeAsync(
        IConnection connection, AcceptedConnectionRoute route, ExchangeDeadlines deadlines, ExchangeContext context)
    {
        var timedContext = context with { FirstHeadClockStartTimestamp = timeProvider.GetTimestamp() };

        if (route.ListenUrl.IsImplicitTls && !await CompleteImplicitHandshakeAsync(connection, timedContext))
        {
            return;
        }

        await route.Server.ServeAsync(new IdleClockRestartingConnection(connection, deadlines), timedContext);
    }

    // Runs the handshake within the head timeout (ADR-0006, section 4), on a clock of its own started
    // at the same moment as the first head clock, and notes how it went; true when it completed.
    // Cancellation of the exchange itself escapes, so the exchange's own cancellation note follows.
    private async Task<bool> CompleteImplicitHandshakeAsync(IConnection connection, ExchangeContext context)
    {
        using var headTimeout = new CancellationTokenSource(context.Limits.HeadTimeout, timeProvider);
        using var headTimeoutOrExchangeEnd = CancellationTokenSource.CreateLinkedTokenSource(
            headTimeout.Token, context.CancellationToken);

        try
        {
            var session = await connection.UpgradeToTlsAsync(headTimeoutOrExchangeEnd.Token);

            context.Log.Note(
                $"TLS handshake completed: {session.Protocol}, {session.CipherSuite}, ALPN {session.ApplicationProtocol ?? "none"}{DescribeEch(session)}");

            return true;
        }
        catch (IOException failure)
        {
            context.Log.Note($"TLS handshake failed: {(failure is TlsHandshakeException handshake ? handshake.OperatorReason : failure.Message)}");

            // A peer that sent plain text to a TLS port gets a reset, as from stunnel in upstream's test 1244, not a clean end.
            connection.Abort();
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            context.Log.Note(
                $"TLS handshake failed: no handshake within the head timeout of {FormatSeconds(context.Limits.HeadTimeout)} s");
        }

        return false;
    }

    // What the handshake note adds for an ECH offer; nothing when none was seen, so the note is as before.
    private static string DescribeEch(TlsSession session) =>
        session.EchOutcome switch
        {
            TlsEchOutcome.Accepted => $", ECH accepted, outer name {session.EchOuterServerName ?? "none"}",
            TlsEchOutcome.Rejected => ", ECH rejected",
            _ => string.Empty,
        };

    // Numbers the exchange, creates its log and context, notes that it opened and publishes its
    // start. The server's context keeps the log itself; the bytes go through the publishing log,
    // which also counts them for the exchange's end. A server that redacts (ADR-0182) has a
    // redacting log between the publishing log and the level's log: the event stream is fed the
    // wire bytes, the level's log the redacted ones.
    private (long ExchangeId, IExchangeLog Log, ExchangeContext Context, EventPublishingExchangeLog BytesLog, RedactingExchangeLog? Redaction)
        OpenExchange(
            ListenUrl listenUrl, IProtocolServer server, EndPoint localEndPoint, EndPoint remoteEndPoint, ExchangeDeadlines deadlines,
            ProxyProtocolConnection? proxied = null)
    {
        var exchangeId = Interlocked.Increment(ref lastExchangeId);
        var log = exchangeLogFactory.Create(exchangeId, remoteEndPoint);
        var redactionContext = new ExchangeRedactionContext(exchangeId, listenUrl.Scheme);
        var redactingServer = server as IExchangeBytesRedactingServer;
        var redaction = redactingServer is null ? null : new RedactingExchangeLog(log, redactingServer.CreateRedactor(redactionContext));
        var context = new ExchangeContext(
            exchangeId, listenUrl, localEndPoint, remoteEndPoint, log, timeProvider, deadlines.Token)
        {
            TransportRemoteEndPoint = proxied?.TransportRemoteEndPoint ?? remoteEndPoint,
            Limits = exchangeLimits,
            ShutdownToken = deadlines.ShutdownToken,
            Events = events,
            Faults = faults,
            IdleClock = deadlines,
            Identifiers = IdentifiersForExchange?.Invoke(exchangeId) ?? CryptographicIdentifierRandom.Instance,
            DecryptedBytes = new EventPublishingDecryptedBytesSink(
                log, events, exchangeId, redactingServer is null ? null : () => redactingServer.CreateRedactor(redactionContext)),
        };

        log.Note($"Exchange {exchangeId} opened: {listenUrl.Scheme} on {ReportedListenUrl.Format(listenUrl)} from {remoteEndPoint}.");
        if (proxied is not null)
        {
            log.Note(proxied.DescribeHeader());
        }

        events.Publish(new ExchangeStartedEvent(exchangeId, ReportedListenUrl.Format(listenUrl), listenUrl.Scheme, remoteEndPoint)
        {
            TransportClient = proxied?.ReplacedRemoteEndPoint,
        });

        return (exchangeId, log, context, new EventPublishingExchangeLog(redaction ?? log, events, exchangeId, log), redaction);
    }

    private void PublishExchangeEnded(long exchangeId, EventPublishingExchangeLog bytesLog, RedactingExchangeLog? redaction)
    {
        redaction?.Flush();
        events.Publish(new ExchangeEndedEvent(exchangeId, bytesLog.ReceivedByteCount, bytesLog.SentByteCount));
    }

    // A started listener, and the loop that accepts from it until the engine stops accepting.
    private sealed record StartedListener(IAsyncDisposable Listener, Func<ServingState, Task> AcceptUntilStoppedAsync);

    // What every listener's exchanges share while the engine serves: the counts they are
    // admitted against, the exchanges in flight, the source cancelled to stop accepting, the
    // token cancelled when the engine gives up on the exchanges at shutdown, and the one that
    // ends lingering closes a grace period after that (ADR-0237).
    private sealed record ServingState(
        ConnectionAdmission Admission,
        InFlightExchanges InFlight,
        CancellationTokenSource StopAccepting,
        CancellationToken ShutdownToken,
        CancellationToken LingeringCloseEnd);

    // Where one listener's accepted connections go: the listen URL and server they are served
    // under, the counts they are admitted against, and the token cancelled at shutdown.
    private sealed record AcceptedConnectionRoute(
        ListenUrl ListenUrl,
        IConnectionProtocolServer Server,
        ConnectionAdmission Admission,
        CancellationToken ShutdownToken,
        CancellationToken StopAcceptingToken,
        CancellationToken LingeringCloseEnd);
}
