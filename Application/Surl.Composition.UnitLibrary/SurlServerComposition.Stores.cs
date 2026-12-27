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
using Surl.Extended.Protocol.Memcached;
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
    // Every store a test seeds, resets, snapshots and restores, behind one surface (ADR-0124, decision 3). The keyspace, the
    // zones and the directory exist only when a listen URL serves them (ADR-0158 Amendment 1, BL-1410). Each is registered
    // in the registry ComposedStores is built from, held under the conditions below; the order a reset visits them in is
    // derived from what they declare (StoreOrdering, BuiltInStoreOrder), so the sequence they are registered in does not matter for the built-ins.
    private static ComposedStores ComposeStores(
        SurlCommandLine served,
        IProtocolServer[] servers,
        ServiceState state,
        ContentStore contentStore,
        ComposedAuthentication authentication,
        ComposedProtocolServices services,
        EventStreamAndFaultPlan instruments,
        IReadOnlyList<ISurlStore> additionalStores,
        TlsSrpAccounts? tlsSrpAccounts)
    {
        var registry = new StoreRegistry();
        CoreStoreRegistrations.AddTo(
            registry,
            contentStore,
            state.ObjectMetadataIndex,
            services.GetStore<MailboxStore>(),
            services.GetStore<MessageBus.MessageBus>(),
            authentication.Policy.Settings.Accounts,
            (authentication.ProxyPolicy as Surl.Authentication.AuthenticationPolicy)?.Settings.Accounts,
            instruments.Events,
            services.TimeProvider);
        if (tlsSrpAccounts is not null)
        {
            registry.AddBuiltIn(new TlsSrpAccountStoreRegistration(
                tlsSrpAccounts,
                served.RandomSeed is { } seed ? new SeededIdentifierRandom(seed).ForServer("tls-srp") : CryptographicIdentifierRandom.Instance,
                (change, name) => instruments.Events.Publish(new StoreChangedEvent(StoreKind.TlsSrpAccounts, change, name, null, null))));
        }

        List<ISurlStore> keyspaceAndTelemetry = [.. ControlledRedisKeyspace(servers, ServesScheme(served, "redis", "rediss"), services), .. ControlledMemcachedItems(servers, ServesScheme(served, "memcached", "memcacheds"), services), .. ControlledOtlp(services, instruments.Events), .. ControlledDpop(services, instruments.Events), .. ControlledPrivacyPass(services, served.PrivacyPassSeed, instruments.Events)];
        keyspaceAndTelemetry.ForEach(store => registry.AddBuiltIn(store));
        registry.AddBuiltIn(LdapDirectoryStoreRegistration.For(services.GetStore<LdapProtocolServer>()), ServesScheme(served, "ldap", "ldaps"));
        ControlledBrokerAndSessionStores(servers, services, instruments.Events).ForEach(store => registry.AddBuiltIn(store));
        registry.AddBuiltIn(DnsZoneStoreRegistration.For(services.GetStore<DnsZoneSet>()), ServesScheme(served, "dns") && IsDnsComposed(servers));
        registry.AddBuiltIn(
            ScriptedResponseStoreRegistration.For(services.RegisterScriptedResponses(), instruments.Events),
            ServesScheme(served, "http", "https"));
        ControlledHttpServerState(services, instruments.Events).ForEach(store => registry.AddBuiltIn(store));

        if (services.OpenIdProvider is { } provider && ServesScheme(served, "http", "https"))
        {
            registry.AddBuiltIn(OAuth2StoreRegistration.For(provider, instruments.Events));
        }

        registry.AddBuiltIn(
            XmppAccountStoreRegistration.For(services.RegisterXmppAccountBook(), instruments.Events),
            ServesScheme(served, "xmpp", "xmpps"));
        registry.AddBuiltIn(
            GrpcScriptedMethodStoreRegistration.For(services.RegisterGrpcScriptedMethods(), instruments.Events),
            ServesScheme(served, "grpc", "grpcs"));
        registry.AddBuiltIn(
            TelnetScriptStoreRegistration.For(services.RegisterTelnetScript(), instruments.Events),
            ServesScheme(served, "telnet"));
        if (served.WebDav)
        {
            var webDavState = services.RegisterWebDavState();
            registry.AddBuiltIn(WebDavStoreRegistration.For(webDavState, instruments.Events, new WebDavContentFollower(webDavState, instruments.Events, contentStore)));
        }

        ControlledUploads(servers, contentStore, instruments.Events, services).ForEach(store => registry.AddBuiltIn(store));
        additionalStores.ToList().ForEach(store => registry.AddBuiltIn(store));
        return new ComposedStores(registry);
    }

    // The event streams and the compression dictionaries the HTTP servers read, each held only by an instance that serves `http` or
    // `https` (ADR-0220 decision 7, ADR-0214 decision 8, BL-2719, BL-2893), the `sse` store first.
    // Both are made only for an instance serving them (`UnderTheLock`), so the services say whether the store is held.
    internal static List<ISurlStore> ControlledHttpServerState(ComposedProtocolServices services, ISurlEventPublisher events) =>
        [.. new ISurlStore?[]
        {
            services.EventStreams is { } streams ? ServerSentEventStoreRegistration.For(streams, events) : null,
            services.CompressionDictionaries is { } rules ? CompressionDictionaryStoreRegistration.For(rules, events) : null,
        }.OfType<ISurlStore>()];

    // The Redis keyspace joins the order after the accounts when a redis server is composed and a redis or rediss
    // listen URL is served (ADR-0158 decision 5); with SURL_EXTENSIONS=0 there is no server and so no store.
    // The `otlp` store is held only by an instance that has an OTLP receiver, whose sink is the telemetry the store keeps (ADR-0212 decision 6, BL-2645).
    internal static List<ISurlStore> ControlledOtlp(ComposedProtocolServices services, ISurlEventPublisher events) =>
        services.Otlp is { } telemetry ? [OtlpStoreRegistration.For(telemetry, events)] : [];

    // The `dpop` store is held only by an instance with --dpop-required: a reset forgets the remembered proofs (ADR-0223 decision 7, BL-2889).
    internal static List<ISurlStore> ControlledDpop(ComposedProtocolServices services, ISurlEventPublisher events) =>
        services.Dpop is { } requirement ? [DpopComposition.ComposeStore(requirement, events)] : [];

    // The `privacy_pass` store is held only by an instance that is a Privacy Pass issuer or origin: its spent set resets with the instance (ADR-0224 decision 6, BL-2810).
    internal static List<ISurlStore> ControlledPrivacyPass(ComposedProtocolServices services, long? seed, ISurlEventPublisher events) =>
        PrivacyPassComposition.ComposeStore(new PrivacyPassComposed(services.PrivacyPassIssuer, services.PrivacyPassOrigin), seed, events) is { } store ? [store] : [];

    private static List<ISurlStore> ControlledRedisKeyspace(IProtocolServer[] servers, bool isServed, ComposedProtocolServices services) =>
        isServed && servers.OfType<RedisServer>().Any() ? [RedisKeyspaceStoreRegistration.For(services.GetStore<RedisKeyspace>())] : [];

    // The memcached items join the order after the keyspace when a memcached server is composed and a memcached or
    // memcacheds listen URL is served (ADR-0234 decision 11).
    private static List<ISurlStore> ControlledMemcachedItems(IProtocolServer[] servers, bool isServed, ComposedProtocolServices services) =>
        isServed && servers.OfType<MemcachedServer>().Any() ? [MemcachedItemsStoreRegistration.For(services.GetStore<MemcachedItems>())] : [];

    // The open uploads the composed object servers hold (ADR-0167 decision 3), after the content their temporary files live in.
    // An instance that holds a resumable uploads book (--resumable-uploads, ADR-0221 decision 8, BL-2863) adds the HTTP servers'
    // half to the same `uploads` store, after the extended servers' (events in that order); without a book the store is as before.
    internal static List<ISurlStore> ControlledUploads(
        IProtocolServer[] servers,
        ContentStore content,
        SurlEventStream events,
        ComposedProtocolServices services) =>
        [.. new[]
        {
            SameNameStores.Combine(
                StoreKind.Uploads,
                S3UploadStoreRegistration.For([.. servers.OfType<S3ProtocolServer>()], content, events),
                AzureStagedUploadStoreRegistration.For([.. servers.OfType<AzureStorageProtocolServer>()], content, events),
                GcsStagedUploadStoreRegistration.For([.. servers.OfType<GoogleCloudStorageProtocolServer>()], content, events),
                OciUploadStoreRegistration.For([.. servers.OfType<OciRegistryProtocolServer>()], content, events),
                services.ResumableUploads is { } book
                    ? ResumableUploadStoreRegistration.For(book, services.TimeProvider, services.IdentifiersForServer("uploads"), events)
                    : null),
        }.OfType<ISurlStore>()];

    private static bool ServesScheme(SurlCommandLine commandLine, params string[] schemes) =>
        commandLine.ListenUrls.Any(url => schemes.Contains(url.Scheme));

    // ExtendedProtocolServers registers the datagram and the connection DNS server together under the one `dns` scheme, so
    // every composition that has a DNS server has the datagram one; testing for it alone is the same answer, reachable both ways.
    private static bool IsDnsComposed(IProtocolServer[] servers) =>
        servers.OfType<DnsDatagramRoutingProtocolServer>().Any();

    // The broker and session stores the composed servers hold beside the bus (ADR-0159 decision 3, ADR-0167), each only when
    // its server is composed: the AMQP 0-9-1 exchanges, the Kafka producers, then the one sessions entry (MQTT 5 sessions,
    // OCI tokens, MCP OAuth state and sessions, in that order).
    private static List<ISurlStore> ControlledBrokerAndSessionStores(IProtocolServer[] servers, ComposedProtocolServices services, SurlEventStream events) =>
        [.. new[]
        {
            Amqp0ExchangeStoreRegistration.For([.. servers.OfType<Amqp0Broker>()], events),
            KafkaBrokerStoreRegistration.For([.. servers.OfType<KafkaBroker>()], events),
            SameNameStores.Combine(
                StoreKind.Sessions,
                Mqtt5SessionStoreRegistration.For([.. servers.OfType<Mqtt5Broker>()], events),
                OciTokenStoreRegistration.For([.. servers.OfType<OciRegistryProtocolServer>()], events),
                McpSessionStoreRegistration.For([.. servers.OfType<McpProtocolServer>()], events),
                SignalRSessionStore(servers, events),
                SocketIoSessionStore(servers, events),
                CoapSessionStore(servers, services, events)),
        }.OfType<ISurlStore>()];

    // The live SignalR connections, Socket.IO sessions and CoAP observers and block-wise uploads join the one sessions entry
    // after the MCP server's (BL-2535). WebTransport holds none: each session echoes its own client only.
    private static DelegateStoreAdapter? SignalRSessionStore(IProtocolServer[] servers, SurlEventStream events)
    {
        var routers = servers.OfType<SignalRHubRoutingProtocolServer>().ToArray();

        return ConnectionSessionStoreRegistration.For(
            "signalr",
            routers.Length > 0,
            () =>
            {
                Array.ForEach(routers, router => router.EndAllConnections());
                return Task.CompletedTask;
            },
            events);
    }

    private static DelegateStoreAdapter? SocketIoSessionStore(IProtocolServer[] servers, SurlEventStream events)
    {
        var listeners = servers.OfType<SocketIoProtocolServer>().ToArray();

        return ConnectionSessionStoreRegistration.For(
            "socketio",
            listeners.Length > 0,
            () =>
            {
                Array.ForEach(listeners, listener => listener.EndAllSessions());
                return Task.CompletedTask;
            },
            events);
    }

    private static DelegateStoreAdapter? CoapSessionStore(IProtocolServer[] servers, ComposedProtocolServices services, SurlEventStream events) =>
        ConnectionSessionStoreRegistration.For(
            "coap", servers.OfType<CoapProtocolServer>().Any(), services.CoapObservations.StopObserversAndDiscardUploadsAsync, events);
}
