using System.Net;
using System.Security.Cryptography.X509Certificates;
using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.Amqp0;
using Surl.Extended.Protocol.AzureStorage;
using Surl.Extended.Protocol.Coap;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Extended.Protocol.GoogleCloudStorage;
using Surl.Extended.Protocol.Kafka;
using Surl.Extended.Protocol.McpServer;
using Surl.Extended.Protocol.Mqtt5;
using Surl.Extended.Protocol.OciRegistry;
using Surl.Extended.Protocol.Redis;
using Surl.Extended.Protocol.S3;
using Surl.Extended.Protocol.SocketIo;
using Surl.Kerberos;
using Surl.MailStore;
using Surl.MessageBus;
using Surl.Networking;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;
using Surl.Protocol.Ldap;
using Surl.TlsSrp;

namespace Surl.Composition;

public static partial class SurlServerComposition
{
    // The SOCKS5 server's GSS-API login (BL-1066): over the authentication policy's --keytab acceptor, so the
    // keytab is read once and the instance has one replay cache (ADR-0057 amendment 5), and the service name
    // rcmd that curl's --socks5-gssapi-service defaults to. None without a keytab.
    private static Surl.Protocol.Socks.SocksGssApiLogin? ComposeSocksGssApiLogin(KerberosAcceptor? acceptor) =>
        acceptor is null ? null : new Surl.Protocol.Socks.SocksGssApiLogin(acceptor, Surl.Protocol.Socks.SocksGssApiLogin.DefaultService);

    private static async Task<SurlServerStart> ComposeUnderTheLockAsync(
        SurlCommandLine commandLine,
        SurlServerCompositionSeams seams,
        IContentFileSystem fileSystem,
        ContentStore contentStore,
        ComposedAuthentication authentication,
        MessageBusConfiguration busConfiguration,
        EventStreamAndFaultPlan instruments,
        IDisposable? dataDirectoryLock,
        CancellationToken cancellationToken)
    {
        var isTlsUpgradeAvailable = ServerTlsComposition.IsTlsUpgradeAvailable(commandLine);
        var registry = new StoreRegistry();
        var walk = new StoreLoadWalk(registry, fileSystem, commandLine.DataDirectory);
        (ServiceState? State, string? FailureMessage) loaded;
        try
        {
            var state = await LoadServiceStateAsync(
                registry,
                walk,
                commandLine,
                fileSystem,
                authentication.SchemePolicies.For("ldap"),
                authentication.AccountNames,
                isTlsUpgradeAvailable,
                seams.TimeProvider,
                instruments.Events,
                instruments.Faults,
                cancellationToken,
                authentication.Mailboxes.MailDomains,
                busConfiguration);
            loaded = await WithContentRecordsLoadedAsync(state, contentStore, commandLine, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopped before serving began: the same clean stop as one while serving.
            return Refuse(SurlExitCode.Ok);
        }

        if (loaded.State is null)
        {
            return RefuseLoad(loaded.FailureMessage!);
        }

        var (eventStreams, compressionDictionaries, httpExitCode, httpFailure) = ComposeHttpServerState(commandLine, seams, contentStore);
        if (httpFailure is not null)
        {
            return Refuse(httpExitCode, httpFailure);
        }

        var boundProxyEndPoints = new BoundProxyEndPoints();
        // The one rule --proxy-allow-origin and the proxy listen URLs make (ADR-0088 decision 2), which the TCP and UDP origin connectors share (ADR-0216).
        var allowedOrigins = ProxyComposition.ComposeAllowedOriginRule(commandLine, boundProxyEndPoints);
        var originConnector = CreateOriginConnector(seams, allowedOrigins);
        var privacyPass = PrivacyPassComposition.Compose(commandLine, authentication.PrivacyPassKeys);
        var obliviousGateway = ObliviousHttpComposition.ComposeGateway(commandLine, authentication.ObliviousHttpPrivateKey);
        var obliviousRelays = ObliviousHttpComposition.ComposeRelays(commandLine, originConnector, CreateOriginTlsConnector(seams, allowedOrigins));
        Func<string, IIdentifierRandom> identifiersForServer = commandLine.RandomSeed is { } seed
            ? new SeededIdentifierRandom(seed).ForServer
            : _ => CryptographicIdentifierRandom.Instance;
        var webDavState = WebDavComposition.ComposeState(commandLine, seams.TimeProvider, identifiersForServer);
        var dpop = DpopComposition.Compose(commandLine, seams.TimeProvider, instruments.Events);
        var (otlpTelemetry, otlpReceiver) = OtlpComposition.Compose(commandLine, seams.TimeProvider, instruments.Events);
        var services = new ComposedProtocolServices(
            contentStore,
            loaded.State,
            authentication.Policy,
            seams.TimeProvider,
            authentication.SshHostKeys.HostKeys,
            SshAlgorithmComposition.Compose(authentication.SshHostKeys.HostKeys.SignatureAlgorithms, commandLine),
            isTlsUpgradeAvailable,
            commandLine.WsEcho,
            commandLine.Http3)
        {
            Events = instruments.Events,
            MaxUploadBytes = commandLine.Limits.MaxUploadBytes,
            Faults = instruments.Faults,
            WebSocketSubprotocols = commandLine.WsSubprotocols,
            RequiresWebSocketSubprotocol = commandLine.WsSubprotocolRequired,
            WebSocketExtendedConnect = commandLine.WsExtendedConnect,
            AuthenticationPolicyForScheme = authentication.SchemePolicies.For,
            IdleTimeout = ComposeConnectionLimits(commandLine).IdleTimeout,
            ShutdownGracePeriod = commandLine.ShutdownGracePeriod,
            AllowsZoneTransfer = commandLine.AllowZoneTransfer,
            MqttHoldSubscriptionCount = commandLine.MqttHoldSubscriptionCount,
            Mqtt5DisconnectsAfterRetained = commandLine.Mqtt5DisconnectAfterRetained,
            Cookies = commandLine.Cookies,
            ResponseHeaders = ComposeResponseHeaders(commandLine),
            ClientHintHeaders = ComposeClientHintHeaders(commandLine),
            ClientHintVariants = ComposeClientHintVariants(commandLine),
            OpenIdProvider = OAuth2Composition.Compose(
                commandLine, seams.TimeProvider, authentication.OAuth2SigningKey, authentication.Policy.Settings.Accounts, dpop?.TokenEndpointBinding),
            WebDavState = webDavState,
            WebDav = WebDavComposition.Compose(commandLine, contentStore, webDavState),
            Dpop = dpop,
            PrivacyPassIssuer = privacyPass.Issuer,
            PrivacyPassOrigin = privacyPass.Origin,
            ObliviousGateway = obliviousGateway,
            ObliviousRelays = obliviousRelays,
            EventStreams = eventStreams ?? (ServesScheme(commandLine, "http", "https") ? new ServerSentEventStreams() : null),
            CompressionDictionaries = compressionDictionaries,
            Otlp = otlpTelemetry,
            OtlpReceiver = otlpReceiver,
            ResumableUploads = ResumableUploadsComposition.Compose(commandLine),
            KafkaFetchCompression = Enum.Parse<KafkaCompressionCodec>(commandLine.KafkaFetchCompression, ignoreCase: true),
            OriginConnector = originConnector,
            ObliviousDohTarget = ObliviousDohComposition.ComposeTarget(commandLine, authentication.ObliviousDohPrivateKey),
            ObliviousDohProxy = ObliviousDohComposition.ComposeProxy(commandLine, CreateOriginTlsConnector(seams, allowedOrigins), seams.TimeProvider),
            UdpOriginConnector = new SocketUdpOriginConnector(allowedOrigins, seams.TimeProvider),
            MasqueTunnel = MasqueTunnelComposition.Compose(commandLine, seams.TimeProvider, identifiersForServer("masque")),
            WireGuard = WireGuardTunnelComposition.Compose(commandLine, authentication.WireGuardKeys, seams.TimeProvider, identifiersForServer("wireguard")),
            SshTcpForwarding = TcpForwardingComposition.Compose(commandLine, rule => CreateOriginConnector(seams, rule)),
            ProxyAuthenticationPolicy = authentication.ProxyPolicy,
            SocksGssApiLogin = ComposeSocksGssApiLogin(authentication.Policy.Settings.KerberosAcceptor),
            MailDomains = commandLine.MailDomains,
            IdentifiersForServer = identifiersForServer,
        };
        // The account book is held by every instance but is not loaded by the walk; registering it here lets an additional
        // store depend on `accounts` (ADR-0200 decision 4). The registry ComposedStores builds holds the store that resets and snapshots it.
        registry.AddBuiltIn(new LoadedServiceStore<Surl.Authentication.AccountBook>(Surl.Protocol.Abstractions.StoreName.Accounts, [], authentication.Policy.Settings.Accounts));
        var (addedStores, registrationRefusal) = AddAdditionalStores(seams, registry, services);
        if (registrationRefusal is not null)
        {
            return RefuseLoad(registrationRefusal, isStoreRegistrationRefusal: true);
        }

        IProtocolServer[] servers =
        [
            .. ProxyComposition.RouteProxyListeners(
                ComposeProtocolServers(ProtocolServerRegistrations.Original, services), commandLine, originConnector, authentication.ProxyPolicy),
            .. ComposeExtendedProtocolServers(
                seams.AreExtensionsTurnedOn,
                seams.ComposeExtendedProtocolServers,
                new ExtendedProtocolServerServices(services)),
            .. ComposeProtocolServers([.. seams.AdditionalProtocolServers.Select(additional => additional.Registration)], services),
        ];
        RegisterAmqp0Exchanges(registry, servers, commandLine, fileSystem);
        // One walk loads the additional stores and the exchanges together, so a store that depends on `exchanges` loads after them.
        if (await walk.RunAsync(cancellationToken) is { } loadFailure)
        {
            return RefuseLoad(loadFailure);
        }

        var additionalStores = StoreOrdering.DeriveResetOrder(registry.Stores).Where(addedStores.Contains).ToList();

        var served = commandLine with
        {
            ListenUrls = [.. commandLine.ListenUrls, .. seams.AdditionalProtocolServers.SelectMany(additional => additional.ListenUrls)],
        };
        var serving = ComposeServing(
            served,
            seams,
            servers,
            tlsSrpAccounts => ComposeStores(served, servers, loaded.State, contentStore, authentication, services, instruments, additionalStores, tlsSrpAccounts)
                .SavingInto(fileSystem, served.DataDirectory),
            authentication, instruments, services.QuicCertificate, dataDirectoryLock, boundProxyEndPoints, services.RegisterScriptedResponses(), services.OpenIdProvider, services.WebDav, services.EventStreams, services.ResumableUploads, services.Dpop, services.PrivacyPassIssuer, services.PrivacyPassOrigin, services.WebDavState, services.MasqueTunnel, services.WireGuard, services.ObliviousGateway, services.ObliviousRelays, services.CompressionDictionaries, services.OtlpReceiver, WebSocketExtendedConnectComposition.ComposeHttp3HandlerFactory(services));
        return serving.Serving is null ? serving : await SeedThenReturnAsync(serving, commandLine, cancellationToken);
    }

    // The content store's owner and link records are read with the other stored state, under the same lock (ADR-0241
    // decision 2, ADR-0242 decision 9); a file that cannot be loaded leaves no state, as any other stored state's does.
    private static async Task<(ServiceState? State, string? FailureMessage)> WithContentRecordsLoadedAsync(
        (ServiceState? State, string? FailureMessage) loaded,
        ContentStore contentStore,
        SurlCommandLine commandLine,
        CancellationToken cancellationToken) =>
        loaded.State is not null
            && await LoadContentRecordsAsync(contentStore, commandLine.DataDirectory, cancellationToken) is { } failure
                ? (null, failure)
                : loaded;

    // The owners, then the links; null, or why the first that cannot be loaded cannot. mcp+stdio: loads them by this too.
    internal static async Task<string?> LoadContentRecordsAsync(ContentStore contentStore, string? dataDirectory, CancellationToken cancellationToken) =>
        await ContentStoreRegistration.LoadOwnersAsync(contentStore, dataDirectory, cancellationToken)
            ?? await ContentStoreRegistration.LoadLinksAsync(contentStore, dataDirectory, cancellationToken);

    // The host's own stores (ADR-0200 decision 4): created in list order after the built-ins, loaded by a walk of the
    // registry, and returned in the order a reset visits them (what each declares it depends on, then list order). A
    // refusal is the "(2) ..." text the load walk uses; IsRegistrationRefusal says the registration (not a load) was refused.
    private static (IReadOnlyList<ISurlStore> Stores, string? RefusalMessage) AddAdditionalStores(
        SurlServerCompositionSeams seams,
        StoreRegistry registry,
        ComposedProtocolServices services)
    {
        List<ISurlStore> added = [];
        try
        {
            added.AddRange(seams.AdditionalStores.Select(additional => additional.AddTo(registry, services)));
            // The load walk derives this same order; deriving it here marks a cycle or unknown dependency as a registration refusal.
            StoreOrdering.DeriveLoadOrder(registry.Stores);
        }
        catch (StoreRegistrationException failure)
        {
            return ([], $"(2) {failure.Message}");
        }

        return (added, null);
    }

    // The --seed items, in order, once every store is composed and before any listener binds (ADR-0200 decision 5, BL-2489);
    // a refused one ends the start and releases the lock the serving holds.
    private static async Task<SurlServerStart> SeedThenReturnAsync(
        SurlServerStart start, SurlCommandLine commandLine, CancellationToken cancellationToken)
    {
        // Whatever ends the seeds - a refusal or a crash - the serving's lock, certificates and keys are released.
        await using var release = new ServingReleasedUnlessKept(start.Serving!);
        var refusal = await CommandLineStoreSeeds.ApplyAsync(start.Serving!.Stores, commandLine.Seeds, cancellationToken);
        if (refusal is null)
        {
            release.Keep();
            return start;
        }

        return Refuse(SurlExitCode.FailedInit, refusal);
    }

    // What the HTTP servers read from the command line beside their content: the --sse streams (ADR-0220) and the --compression-dictionary
    // rules (ADR-0214), or the refusal of either.
    private static (ServerSentEventStreams? EventStreams, Surl.Protocol.Http.CompressionDictionaryRules? CompressionDictionaries, SurlExitCode ExitCode, string? Failure) ComposeHttpServerState(
        SurlCommandLine commandLine, SurlServerCompositionSeams seams, ContentStore contentStore)
    {
        var (eventStreams, eventStreamExitCode, eventStreamFailure) = ServerSentEventComposition.Compose(commandLine, seams.ReadStartFile);
        if (eventStreamFailure is not null)
        {
            return (null, null, eventStreamExitCode, eventStreamFailure);
        }

        var (rules, dictionaryExitCode, dictionaryFailure) = CompressionDictionaryComposition.Compose(
            commandLine, contentStore, ServesScheme(commandLine, "http", "https"));

        return (eventStreams, rules, dictionaryExitCode, dictionaryFailure);
    }
}
