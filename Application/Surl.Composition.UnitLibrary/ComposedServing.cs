using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Control;
using Surl.Core;
using Surl.Networking;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// A start <see cref="SurlServerComposition.ComposeAsync"/> composed: the protocol servers, the
/// server TLS and the data-directory lock, ready to serve (ADR-0099, decision 2).
/// <see cref="ServeAsync"/> writes the start-up warnings, builds the <see cref="ServingEngine"/> and
/// serves until cancelled; disposing releases the TLS certificates and the data-directory lock.
/// </summary>
/// <remarks>
/// Public because more than one host calls it, but not a supported programming interface: it may
/// change in any release (ADR-0099, decision 1).
/// </remarks>
public sealed class ComposedServing : IAsyncDisposable
{
    private const string MessagePrefix = "surl: ";

    private readonly SurlCommandLine commandLine;
    private readonly SurlServerCompositionSeams seams;
    private readonly IProtocolServer[] servers;
    private readonly ComposedAuthentication authentication;
    private readonly EventStreamAndFaultPlan instruments;
    private readonly ServerTlsComposition tls;
    private readonly IDisposable? dataDirectoryLock;
    private readonly SeededIdentifierRandom? seededIdentifiers;
    private readonly BoundProxyEndPoints boundProxyEndPoints;

    /// <summary>The Privacy Pass issuer this instance hosts (ADR-0224), whose key ID the status line names when the key was made at start; <see langword="null"/> without one.</summary>
    internal PrivacyPassIssuerEndpoint? PrivacyPassIssuer { get; init; }

    /// <summary>The MASQUE CONNECT-IP tunnel (BL-2883): listen URLs whose host is its tunnel address bind inside it, others through the socket factory; <see langword="null"/> without a <c>masque</c> listen URL.</summary>
    internal MasqueTunnelComposition? MasqueTunnel { get; init; }

    /// <summary>The WireGuard peer (BL-2713): listen URLs whose host is its tunnel address bind inside the tunnel, others through the socket factory; <see langword="null"/> without a <c>wireguard</c> listen URL.</summary>
    internal WireGuardTunnelComposition? WireGuard { get; init; }

    /// <summary>The WireGuard peer's public key, base64 of 32 bytes (BL-2714), whether it was read from a key file or made at start; <see langword="null"/> without a <c>wireguard</c> listen URL.</summary>
    public string? WireGuardPublicKey => WireGuard is null ? null : Convert.ToBase64String(WireGuard.Tunnel.Server.PublicKey);

    internal ComposedServing(
        SurlCommandLine commandLine,
        SurlServerCompositionSeams seams,
        IProtocolServer[] servers,
        ComposedAuthentication authentication,
        EventStreamAndFaultPlan instruments,
        ComposedStores stores,
        ServerTlsComposition tls,
        IDisposable? dataDirectoryLock,
        BoundProxyEndPoints boundProxyEndPoints)
    {
        this.boundProxyEndPoints = boundProxyEndPoints;
        this.commandLine = commandLine;
        this.seams = seams;
        this.servers = servers;
        this.authentication = authentication;
        this.instruments = instruments;
        Stores = stores;
        this.tls = tls;
        this.dataDirectoryLock = dataDirectoryLock;
        seededIdentifiers = commandLine.RandomSeed is { } seed ? new SeededIdentifierRandom(seed) : null;
    }

    /// <summary>
    /// The source of non-secret generated identifiers for one exchange (ADR-0124, decision 6): the
    /// bytes <c>--random-seed</c> and <paramref name="exchangeId"/> give, the same every run, or, without
    /// a seed, the cryptographic source. This instance's own; another instance never shares it.
    /// </summary>
    /// <param name="exchangeId">The exchange's <see cref="ExchangeContext.ExchangeId"/>.</param>
    /// <returns>The source the serving engine stamps on that exchange's <see cref="ExchangeContext.Identifiers"/>.</returns>
    public IIdentifierRandom IdentifiersForExchange(long exchangeId) =>
        seededIdentifiers?.ForExchange(exchangeId) ?? CryptographicIdentifierRandom.Instance;

    /// <summary>
    /// The source of identifiers a server draws once, when it is created (ADR-0124, decision 6), such as
    /// the Kafka cluster ID or the NATS <c>server_id</c>: derived from <c>--random-seed</c> and
    /// <paramref name="serverName"/> alone, so adding a server never shifts another's; without a seed,
    /// the cryptographic source.
    /// </summary>
    /// <param name="serverName">Names the server, such as <c>nats</c>; compared ordinally.</param>
    /// <returns>A fresh source, not safe to share between threads.</returns>
    /// <exception cref="ArgumentException"><paramref name="serverName"/> is null or empty.</exception>
    public IIdentifierRandom IdentifiersForServer(string serverName)
    {
        ArgumentException.ThrowIfNullOrEmpty(serverName);
        return seededIdentifiers?.ForServer(serverName) ?? CryptographicIdentifierRandom.Instance;
    }

    /// <summary>
    /// The instance's one event stream (ADR-0124, decision 1): every exchange the serving engine
    /// serves, every change of the content store, the mail store, the message bus and the object
    /// metadata index, every judged login and every applied fault is published on it. Subscribe to
    /// see the events published after the subscription is made; another instance's are never on it.
    /// </summary>
    public SurlEventStream Events => instruments.Events;

    /// <summary>
    /// The instance's one fault plan (ADR-0124, decision 4), holding the <c>--fault</c> rules in
    /// command-line order as <c>f1</c>, <c>f2</c> ...; rules may be added, removed and cleared
    /// while serving.
    /// </summary>
    public FaultPlan Faults => instruments.Faults;

    /// <summary>The schemes this instance listens on, a proxy listener as <c>http-proxy</c> (<see cref="ResponseCutListeners.SchemesOf"/>).</summary>
    public IReadOnlyList<string> ListenerSchemes => ResponseCutListeners.SchemesOf(commandLine);

    /// <summary>
    /// The instance's stores, every one in <see cref="ComposedStores.RegisteredStoreOrder"/>, as a
    /// test controls them: reset, snapshot and restore, one at a time, a chosen set or all together
    /// (<c>Surl.Api</c> offers all together and a chosen set; <c>surl-mcp</c> and the control endpoint
    /// only all together today; ADR-0195, decision 9), and seeding
    /// for those <see cref="ComposedStores"/> has a seed or add method for (ADR-0124, decision 3).
    /// Every change they make is published on <see cref="Events"/>.
    /// </summary>
    public ComposedStores Stores { get; }

    /// <summary>
    /// The loopback control endpoint's bound listen URL once <see cref="ServeAsync"/> has bound it, port 0 replaced by
    /// the port bound; <see langword="null"/> without <c>--control</c> or before it binds (ADR-0124, decision 7).
    /// </summary>
    public ListenUrl? ControlListenUrl { get; private set; }

    /// <summary>
    /// The protocol servers the serving engine routes each listen URL to, original and extended, in
    /// registration order.
    /// </summary>
    internal IReadOnlyList<IProtocolServer> Servers => servers;

    /// <summary>
    /// The public part of the throwaway certificate <c>--self-signed</c> made, as PEM (never its key), or
    /// <see langword="null"/> when no certificate was made.
    /// </summary>
    public string? ThrowawayCertificatePem => tls.ThrowawayCertificatePem;

    /// <summary>
    /// The <c>ECHConfigList</c> the TLS listeners serve, in base64, or <see langword="null"/> when they serve no ECH
    /// (ADR-0240 decision 4). It holds public keys only.
    /// </summary>
    public string? EchConfigListBase64 => tls.EchConfigListBase64;

    /// <summary>
    /// The SHA-256 fingerprint of the throwaway certificate <c>--self-signed</c> made, or none when
    /// no certificate was made.
    /// </summary>
    public IReadOnlyList<string> ThrowawayCertificateFingerprints =>
        tls.ThrowawayCertificateFingerprint is { } fingerprint ? [fingerprint] : [];

    /// <summary>
    /// Writes the start-up warnings to <see cref="SurlServingOutputs.Log"/>, then serves every listen
    /// URL until <paramref name="cancellationToken"/> is cancelled, writing the status lines once
    /// every listener has bound.
    /// </summary>
    /// <param name="outputs">Where the warnings, the status lines and the exchange log go.</param>
    /// <param name="cancellationToken">Cancelled to stop serving.</param>
    /// <returns>The exit code, and the <c>(45)</c>, <c>(6)</c> or <c>(125)</c> failure when there was one.</returns>
    public async Task<SurlServingOutcome> ServeAsync(SurlServingOutputs outputs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outputs);
        // The stop is a save point (ADR-0200, Amendment 2026-12-09, BL-2519), failed or not (BL-2527).
        var saved = new StoresSavedWhenDisposed(Stores);
        // A stop ends every login-refusal delay at once, so dispose never waits one out on any clock (BL-2818).
        await using var refusalDelaysEnded = cancellationToken.Register(authentication.Policy.Settings.RefusalDelayStop.Stop);
        SurlServingOutcome outcome;
        await using (saved)
        {
            outcome = await ServeUntilStoppedAsync(outputs, cancellationToken);
        }

        return WithStoreSaveFailures(outcome, saved.Failures, outputs.Log);
    }

    // A store that could not be saved makes the stop (23), unless serving already failed: that outcome stands and the
    // save failures are written to the log instead (ADR-0200, Amendment 2026-12-10, BL-2529).
    private static SurlServingOutcome WithStoreSaveFailures(
        SurlServingOutcome outcome, IReadOnlyList<string> saveFailures, TextWriter log)
    {
        if (saveFailures.Count == 0)
        {
            return outcome;
        }

        if (outcome.ExitCode != SurlExitCode.Ok)
        {
            foreach (var failure in saveFailures)
            {
                log.WriteLine(MessagePrefix + "warning: " + failure);
            }

            return outcome;
        }

        return new SurlServingOutcome(SurlExitCode.CouldNotWriteFile, new SurlStartFailure(SurlExitCode.CouldNotWriteFile, saveFailures));
    }

    private async Task<SurlServingOutcome> ServeUntilStoppedAsync(SurlServingOutputs outputs, CancellationToken cancellationToken)
    {
        var listenerFactory = seams.CreateListenerFactory(tls.Settings);
        if (authentication.ControlToken is { } controlToken)
        {
            return await ServeWithControlAsync(listenerFactory, controlToken, outputs, cancellationToken);
        }

        WriteStartUpLines(outputs.Log, null);
        return await ServeProtocolsAsync(listenerFactory, outputs, outputs.AllListenersBound, cancellationToken);
    }

    /// <summary>Ends the WireGuard tunnel's sessions, then releases the TLS certificates and the data-directory lock.</summary>
    /// <returns>A task that completes when everything is released.</returns>
    public async ValueTask DisposeAsync()
    {
        if (WireGuard is not null)
        {
            await WireGuard.Tunnel.DisposeAsync();
        }

        tls.Dispose();
        dataDirectoryLock?.Dispose();
    }

    private IDataConnectionOpener CreateDataConnectionOpener() =>
        seams.CreateDataConnectionOpener is { } create
            ? create(tls.Settings)
            : new SocketDataConnectionOpener(tls.Settings, seams.TimeProvider);

    // The status lines are written from the info level up (ADR-0033, section 1).
    private TextWriter StatusOutputOf(SurlServingOutputs outputs) =>
        commandLine.LogLevel >= LogLevel.Info ? outputs.StatusOutput : TextWriter.Null;

    // The issuer's key ID, when the key was made at start and not read from a file (ADR-0224 decision 3), after the Listening on lines.
    private void WriteKeyIdLine(TextWriter statusOutput)
    {
        if (PrivacyPassComposition.FormatKeyIdLine(PrivacyPassIssuer, authentication.PrivacyPassKeys) is { } line)
        {
            statusOutput.WriteLine(line);
        }

        if (PrivacyPassComposition.FormatVoprfKeyIdLine(PrivacyPassIssuer, authentication.PrivacyPassKeys) is { } voprfLine)
        {
            statusOutput.WriteLine(voprfLine);
        }

        if (WireGuard?.FormatPublicKeyLine() is { } publicKeyLine)
        {
            statusOutput.WriteLine(publicKeyLine);
        }
    }

    private Task<SurlServingOutcome> ServeProtocolsAsync(
        IListenerFactory listenerFactory,
        SurlServingOutputs outputs,
        Action<IReadOnlyList<ListenUrl>> allListenersBound,
        CancellationToken cancellationToken)
    {
        var reporter = new ListenerStartReporter(
            TunnelRoutingListenerFactory.Over(listenerFactory, MasqueTunnel, WireGuard),
            new ListenerStatusLine(StatusOutputOf(outputs)),
            commandLine.ListenUrls.Count,
            listenUrls =>
            {
                WriteKeyIdLine(StatusOutputOf(outputs));
                allListenersBound(listenUrls);
            },
            listenUrl => WriteHttp3Note(listenUrl, outputs.Log))
        {
            ListenUrlBound = boundProxyEndPoints.Record,
        };
        var engine = new ServingEngine(
            reporter,
            servers,
            outputs.ExchangeLogFactory,
            seams.TimeProvider,
            commandLine.ShutdownGracePeriod,
            SurlServerComposition.ComposeConnectionLimits(commandLine),
            CreateDataConnectionOpener(),
            commandLine.Limits,
            instruments.Events,
            instruments.Faults)
        {
            IdentifiersForExchange = IdentifiersForExchange,
            ReadsProxyProtocolHeader = ProxyProtocolComposition.ReadsHeader(commandLine),
        };
        return RunEngineAsync(engine, reporter, commandLine.ListenUrls, cancellationToken);
    }

    // The control listener binds first, through the same listener factory, on its own serving engine: at most 8
    // connections of its own, never --max-connections, no fault plan, and nothing published or logged, so watching
    // the stream does not record the watching and no log holds the token (ADR-0124 decision 7). Its warning names
    // its bound URL, so the start-up lines follow its bind; its status line follows the Listening on lines.
    private async Task<SurlServingOutcome> ServeWithControlAsync(
        IListenerFactory listenerFactory, ControlToken controlToken, SurlServingOutputs outputs, CancellationToken cancellationToken)
    {
        using var stopControl = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var endpoint = new ControlEndpoint(new ComposedControlTarget(Events, Faults, Stores, outputs.Log, ListenerSchemes), controlToken);
        var feed = endpoint.FeedEventsAsync(stopControl.Token);
        var bound = new TaskCompletionSource<ListenUrl>(TaskCreationOptions.RunContinuationsAsynchronously);
        var controlReporter = new ListenerStartReporter(
            listenerFactory, new ListenerStatusLine(TextWriter.Null), 1, listenUrls => bound.TrySetResult(listenUrls[0]), null);
        var controlServing = RunEngineAsync(
            ComposeControlEngine(controlReporter, endpoint), controlReporter, [commandLine.ControlListenUrl!], stopControl.Token);
        SurlServingOutcome outcome;
        try
        {
            outcome = await ServeOnceControlBindsAsync(listenerFactory, outputs, bound.Task, controlServing, cancellationToken);
        }
        finally
        {
            // Stops the control engine and its event feed. A failure thrown out of the serve is the host's to see at
            // once, so only the normal end waits for both to finish.
            stopControl.Cancel();
        }

        // The control engine's own failure is logged, never the serve's outcome (BL-2529); the feed is awaited as before.
        var controlOutcome = await controlServing;
        if (controlOutcome.Failure is { } controlFailure && !ReferenceEquals(controlOutcome, outcome))
        {
            foreach (var line in controlFailure.Lines)
            {
                outputs.Log.WriteLine(MessagePrefix + "warning: the control endpoint failed: " + line);
            }
        }

        await feed;
        return outcome;
    }

    private async Task<SurlServingOutcome> ServeOnceControlBindsAsync(
        IListenerFactory listenerFactory,
        SurlServingOutputs outputs,
        Task<ListenUrl> bound,
        Task<SurlServingOutcome> controlServing,
        CancellationToken cancellationToken)
    {
        if (await Task.WhenAny(bound, controlServing) != bound)
        {
            // Not bound: the bind failure (45, 6), or a stop before it bound.
            return await controlServing;
        }

        ControlListenUrl = await bound;
        WriteStartUpLines(outputs.Log, ControlListenUrl);
        var statusOutput = StatusOutputOf(outputs);
        return await ServeProtocolsAsync(
            listenerFactory,
            outputs,
            listenUrls =>
            {
                statusOutput.WriteLine(ControlComposition.FormatStatusLine(ControlListenUrl));
                outputs.AllListenersBound(listenUrls);
            },
            cancellationToken);
    }

    private ServingEngine ComposeControlEngine(ListenerStartReporter controlReporter, ControlEndpoint endpoint) =>
        new(
            controlReporter,
            [new ControlProtocolServer(endpoint)],
            new LevelledExchangeLogFactory(TextWriter.Null, LogLevel.None, false, seams.TimeProvider),
            seams.TimeProvider,
            commandLine.ShutdownGracePeriod,
            ConnectionLimits.Default with
            {
                MaxConnections = ControlComposition.MaxConnections,
                MaxConnectionsPerAddress = ControlComposition.MaxConnections,
            },
            RefusingDataConnectionOpener.Instance,
            ExchangeLimits.Default,
            DiscardingSurlEventPublisher.Instance,
            EmptyFaultPlan.Instance);

    private static async Task<SurlServingOutcome> RunEngineAsync(
        ServingEngine engine, ListenerStartReporter reporter, IReadOnlyList<ListenUrl> listenUrls, CancellationToken cancellationToken)
    {
        try
        {
            var exitCode = await engine.ServeAsync(listenUrls, cancellationToken);
            return reporter.BindFailure is { } bindFailure
                ? new SurlServingOutcome(exitCode, new SurlStartFailure(exitCode, [SurlServerComposition.FormatBindFailure(bindFailure)]))
                : new SurlServingOutcome(exitCode, null);
        }
        catch (Exception exception)
        {
            // Any failure while serving ends surl with (125) (ADR-0007, section 5).
            return new SurlServingOutcome(
                SurlExitCode.InternalError,
                new SurlStartFailure(SurlExitCode.InternalError, [$"(125) Internal error: {exception.Message}"]));
        }
    }

    private void WriteStartUpLines(TextWriter log, ListenUrl? boundControlUrl)
    {
        // Each loosening option's warning (ADR-0032, section 9).
        AuthenticationComposition.WriteLooseningWarnings(commandLine, log);
        ProxyComposition.WriteLooseningWarning(commandLine, log);
        ProxyProtocolComposition.WriteLooseningWarning(commandLine, log);
        TcpForwardingComposition.WriteLooseningWarnings(commandLine, log);
        OAuth2Composition.WriteLooseningWarnings(commandLine, log);
        ObliviousDohComposition.WriteLooseningWarnings(commandLine, log);
        PrivacyPassComposition.WriteLooseningWarning(commandLine, log);
        ObliviousHttpComposition.WriteLooseningWarnings(commandLine, log);
        DpopComposition.WriteLooseningWarning(commandLine, log);
        WebDavComposition.WriteLooseningWarning(commandLine, log);
        SurlServerComposition.WritePeerLinksWarning(commandLine, log);
        VmSocketComposition.WriteLooseningWarning(commandLine, log);
        MasqueTunnelComposition.WriteLooseningWarning(commandLine, log);
        WireGuardTunnelComposition.WriteLooseningWarning(commandLine, log);

        // The --fault warning, once, with the other loosening warnings (ADR-0124, decision 4).
        FaultPlanComposition.WriteWarning(commandLine, log);

        // The --control warning, naming the bound control URL (ADR-0124, decision 7).
        if (boundControlUrl is not null)
        {
            ControlComposition.WriteWarning(commandLine.LogLevel, boundControlUrl, log);
        }

        // Each share granting @everyone, with the other widening warnings (ADR-0102 decision 2.2).
        ContentShareComposition.WriteWarnings(commandLine.LogLevel, Stores.Content, log);

        // Each topic filter granting @everyone, with the other widening warnings (ADR-0102 decision 3.4).
        MessageBusComposition.WriteWarnings(commandLine.LogLevel, Stores.Bus.Configuration, log);

        // Each mail catch-all, with the other widening warnings (ADR-0102 decision 1.3, ADR-0101 decision 4).
        MailboxComposition.WriteWarnings(commandLine, log);

        // Each -K file, then the --user-file, readable by other users, at the warnings' level (ADR-0101, decision 5).
        ReadableByOthersWarning.WriteForFilesThatMayHoldPasswords(
            commandLine, seams.ReadStartFileUnixMode ?? ReadableByOthersWarning.ReadDiskMode, log);

        // Each skipped keytab entry's warning, then the unused --keytab one (ADR-0057, decision 1).
        KeytabComposition.WriteStartLines(commandLine, authentication.SkippedKeytabEntries, log);

        // The --self-signed warning from the info level up, the fingerprint note from verbose
        // up, both unstamped (ADR-0032, section 9; ADR-0033, section 7).
        if (tls.ThrowawayCertificateFingerprint is { } fingerprint)
        {
            WriteThrowawayCertificateLines(commandLine.LogLevel, fingerprint, log);
        }

        // The ECHConfigList served, from info up (ADR-0240 decision 4), then each --srp-groups group outside
        // RFC 5054 Appendix A, once, from verbose up (ADR-0122 decision 4).
        tls.WriteStartLines(commandLine.LogLevel, log);

        // The --throwaway-hostkey and --allow-weak-ssh-algorithms warnings, then each SSH host key's note
        // (ADR-0051, decisions 8 and 11).
        authentication.SshHostKeys.WriteStartLines(commandLine, log);

        // The LDAP account source's note, and from here on its per-login notes (ADR-0149 decision 9).
        LdapAccountSourceComposition.WriteStartLine(commandLine, log);
        authentication.DirectoryNotes.Attach(log, commandLine.LogLevel);

        // Each group's note, after the warnings (ADR-0102 decision 5).
        authentication.AccountGroups.WriteStartLines(commandLine.LogLevel, log);

        // The mail domains' and each mailbox's note, after the groups' (ADR-0102 decision 5).
        authentication.Mailboxes.WriteStartLines(commandLine, log);

        // Each share's and bucket's note, after the mailboxes' (ADR-0102 decision 5).
        ContentShareComposition.WriteStartLines(commandLine.LogLevel, Stores.Content, log);

        // Each topic's, queue's and topic map's note and the topic access count, after the shares' (ADR-0102 decision 5).
        MessageBusComposition.WriteStartLines(commandLine.LogLevel, Stores.Bus.Configuration, log);
    }

    // From verbose up, unstamped, once per https listen URL served over HTTP/3 too (ADR-0082,
    // decision 6): the status line names the port both transports share.
    private void WriteHttp3Note(ListenUrl datagramListenUrl, TextWriter log)
    {
        // A dns listen URL binds UDP and TCP on one port too (ADR-0092), and is no HTTP/3.
        if (commandLine.LogLevel >= LogLevel.Verbose && datagramListenUrl.Scheme == "https")
        {
            log.WriteLine($"* Serving HTTP/3 over QUIC on UDP port {datagramListenUrl.BoundPort ?? datagramListenUrl.Port}");
        }
    }

    private static void WriteThrowawayCertificateLines(LogLevel logLevel, string fingerprint, TextWriter log)
    {
        if (logLevel >= LogLevel.Info)
        {
            log.WriteLine(MessagePrefix + "warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)");
        }

        if (logLevel >= LogLevel.Verbose)
        {
            log.WriteLine($"* Serving a throwaway certificate, SHA-256 {fingerprint}");
        }
    }
}
