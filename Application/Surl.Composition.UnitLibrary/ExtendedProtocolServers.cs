using System.Reflection;
using System.Security.Cryptography;
using Surl.Content;
using Surl.Extended.Protocol.Amqp0;
using Surl.Extended.Protocol.Amqp1;
using Surl.Extended.Protocol.AzureStorage;
using Surl.Extended.Protocol.Coap;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Extended.Protocol.GoogleCloudStorage;
using Surl.Extended.Protocol.Grpc;
using Surl.Extended.Protocol.Kafka;
using Surl.Extended.Protocol.Masque;
using Surl.Extended.Protocol.McpServer;
using Surl.Extended.Protocol.Memcached;
using Surl.Extended.Protocol.Mqtt5;
using Surl.Extended.Protocol.Nats;
using Surl.Extended.Protocol.OciRegistry;
using Surl.Extended.Protocol.Redis;
using Surl.Extended.Protocol.S3;
using Surl.Extended.Protocol.SignalR;
using Surl.Extended.Protocol.SocketIo;
using Surl.Extended.Protocol.Stomp;
using Surl.Extended.Protocol.Syslog;
using Surl.Extended.Protocol.WebTransport;
using Surl.Extended.Protocol.WireGuard;
using Surl.Extended.Protocol.Xmpp;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The one place <c>surl</c> composes its extended protocol servers, the
/// <c>Surl.Extended.Protocol.*</c> servers for schemes the Curl port adds and upstream curl does
/// not have, and the one switch that turns them all off (ADR-0083, decisions 6 and 7).
/// </summary>
/// <remarks>
/// An extended server joins with one entry in <see cref="Registrations"/>; its schemes' default ports
/// are already rows of <c>Surl.Cli</c>'s <c>ExtendedSchemeDefaultPorts</c>. The original servers
/// are <see cref="ProtocolServerRegistrations.Original"/> and are never touched by this class.
/// </remarks>
public static class ExtendedProtocolServers
{
    /// <summary>
    /// The version the MCP server reports as <c>serverInfo.version</c>: this assembly's informational
    /// version without build metadata (every surl assembly shares it).
    /// </summary>
    public static string SurlVersion { get; } = typeof(ExtendedProtocolServers).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    /// <summary>The environment variable whose value <see cref="TurnedOffValue"/> turns every extended server off.</summary>
    public const string SwitchVariable = "SURL_EXTENSIONS";

    /// <summary>The value of <see cref="SwitchVariable"/> that turns every extended server off.</summary>
    public const string TurnedOffValue = "0";

    /// <summary>
    /// Tells whether the extended servers are on: <see cref="SwitchVariable"/> unset, empty or
    /// any value but <see cref="TurnedOffValue"/> leaves them on, mirroring the Curl port's
    /// <c>CURL_EXTENSIONS=0</c>.
    /// </summary>
    /// <param name="environmentVariables">Reads the process's environment.</param>
    /// <returns><see langword="true"/> unless <c>SURL_EXTENSIONS=0</c>.</returns>
    public static bool AreTurnedOn(IEnvironmentVariableReader environmentVariables) =>
        environmentVariables.Read(SwitchVariable) != TurnedOffValue;

    /// <summary>
    /// Gets every extended protocol server's entry this build has, on the same
    /// <see cref="ProtocolServerRegistration"/> as the originals (ADR-0124, decision 2). This list is
    /// the set of extended servers and their schemes; <see cref="Compose"/> builds them in its order.
    /// </summary>
    /// <remarks>
    /// The AMQP 1.0 container answers <c>amqp1</c> and <c>amqp1s</c> with the one message bus the MQTT
    /// and NATS servers share as its nodes (ADR-0107; ADR-0100 decision 3), judging logins by the policy
    /// over the accounts allowed on <c>amqp1</c>, with <c>--idle-timeout</c> and <c>--allow-anonymous</c>,
    /// and answering a TLS header on <c>amqp1</c> only when a TLS upgrade is available, with a
    /// certificate or under TLS-SRP (ADR-0107 decision 1; ADR-0122 decision 5). <c>amqp1s</c> is TLS from the first byte through <see cref="TlsSchemes"/>
    /// (ADR-0107 decision 7), so, like <c>mqtts</c>, it needs no second registration. The container draws its
    /// <c>container-id</c> from the <c>amqp1</c> server-life identifier source
    /// (<see cref="ComposedProtocolServices.IdentifiersForServer"/>; ADR-0124 decision 6), so runs with the same
    /// <c>--random-seed</c> send the same one.
    /// The DNS server is two entries for <c>dns</c>: a <see cref="DnsDatagramRoutingProtocolServer"/>
    /// (a <see cref="DnsUdpProtocolServer"/>, or DNS over QUIC) and a
    /// <see cref="DnsConnectionRoutingProtocolServer"/> (a <see cref="DnsTcpProtocolServer"/> for TCP
    /// and TLS, or DNS over HTTPS), so by default the serving engine binds UDP and TCP on the one port of
    /// each <c>dns</c> listen URL, and <c>--dns-transport</c> chooses otherwise (ADR-0092 decisions 3
    /// to 5); all answer from the one DNS zone set and answer zone
    /// transfers only with <c>--allow-zone-transfer</c>.
    /// The NATS server answers <c>nats</c> and <c>natss</c> over the one message bus the MQTT server
    /// shares (ADR-0100 decision 3.2), judging logins by the policy over the accounts allowed on
    /// <c>nats</c>, with <c>--idle-timeout</c> and <c>--allow-anonymous</c> (ADR-0113 decisions 2 and 5).
    /// <c>natss</c> starts in plain text and requires TLS before CONNECT (ADR-0113 decision 6), so it is
    /// no implicit-TLS scheme; <see cref="ServerTlsComposition"/> requires a certificate for it unless
    /// TLS-SRP is served.
    /// The OCI registry server answers <c>oci</c> over the one content store, judging its token endpoint logins by the policy over the accounts allowed on <c>oci</c> (ADR-0115 decisions 2 and 4), holding its open uploads and tokens in memory, where <see cref="ComposedStores"/> controls them, and given no object metadata index (BL-1028); <c>oci</c> is TLS from the first byte through <see cref="TlsSchemes"/> (ADR-0115 decision 6) unless <c>--oci-plaintext</c> is given, so it needs no second registration.
    /// The S3 server answers <c>s3</c> over the one content store, its object metadata index and the
    /// policy over the accounts allowed on <c>s3</c> (ADR-0108; ADR-0102 decision 4.3); <c>s3</c> is TLS from the first byte (ADR-0108, decision 5), which
    /// the serving engine reads from <see cref="ListenUrl.IsImplicitTls"/>, by default what <see cref="TlsSchemes"/> says and
    /// <see langword="false"/> under <c>--s3-plaintext</c>, so it needs no second registration.
    /// The Socket.IO server answers <c>socketio</c> and <c>socketios</c> as one server, so its
    /// sessions and <c>broadcast</c> span every Socket.IO listen URL of the run; it serves the main
    /// namespace <c>/</c> only, because a <c>socketio</c> listen URL takes no path to name another (ADR-0120 amendment 2),
    /// and judges CONNECT logins by the policy over the accounts allowed on <c>socketio</c>.
    /// <c>socketios</c> is TLS from the first byte through <see cref="TlsSchemes"/>.
    /// The WebTransport server answers <c>webtransport</c> over QUIC and HTTP/3 on UDP, accepting a session
    /// on every path (a <c>webtransport</c> listen URL takes no path to name one), judging each <c>CONNECT</c> by the policy over the
    /// accounts allowed on <c>webtransport</c>. It reads the certificate from
    /// <see cref="ComposedProtocolServices.QuicCertificate"/>, which the TLS composition fills because a
    /// <c>webtransport</c> listen URL needs a certificate (<c>--cert</c> or <c>--self-signed</c>), under TLS-SRP too.
    /// The MASQUE proxy answers <c>masque</c> twice, as two entries: a <see cref="MasqueHttp3ProtocolServer"/> over QUIC and HTTP/3 on UDP and a
    /// <see cref="MasqueUpgradeProtocolServer"/> over TLS and the HTTP/1.1 Upgrade on TCP (ADR-0216 amendment 1), so the serving engine binds UDP and TCP
    /// on the one port of each <c>masque</c> listen URL. Both relay CONNECT-UDP (RFC 9298) and CONNECT-IP (RFC 9484) to the origins
    /// the allowed-target rule admits (loopback unless <c>--proxy-allow-origin</c> widens it), judging each request by the proxy's accounts
    /// (<c>-U</c>, <c>--proxy-user-file</c>). They read the certificate from <see cref="ComposedProtocolServices.QuicCertificate"/> as WebTransport does, so a
    /// <c>masque</c> listen URL needs <c>--cert</c> or <c>--self-signed</c>, under TLS-SRP too.
    /// The memcached server answers <c>memcached</c> and <c>memcacheds</c> over one set of items apart from the Redis keys, judging logins by the policy over the accounts allowed on <c>memcached</c>, with <c>--allow-anonymous</c>, <c>--allow-plaintext-auth</c> and <c>--max-filesize</c> (ADR-0234); <c>memcacheds</c> is TLS from the first byte through <see cref="TlsSchemes"/>.
    /// The STOMP broker answers <c>stomp</c> over the one message bus the MQTT server shares, judging logins by the policy over the accounts allowed on <c>stomp</c>, with <c>--idle-timeout</c>; <c>stomps</c> is TLS from the first byte through <see cref="TlsSchemes"/> and an <c>ImplicitTls</c> entry.
    /// The syslog collector is two entries for <c>syslog</c>, a datagram and a connection server, so one listen URL binds UDP and TCP
    /// on one port unless <c>--syslog-transport</c> chooses otherwise, and the connection one also answers <c>syslogs</c>; it publishes each
    /// message to the one message bus with no account and writes nothing to a sender (ADR-0232).
    /// The XMPP server answers <c>xmpp</c> (STARTTLS offered when a TLS upgrade is available, with a certificate or
    /// under TLS-SRP, and then required unless <c>--allow-plaintext-auth</c>), serving the listen URL host and every <c>--mail-domain</c>, and <c>xmpps</c>, the same server
    /// over a connection TLS from the first byte (XEP-0368, ALPN <c>xmpp-client</c>), judging logins by the policy over the accounts allowed on <c>xmpp</c>.
    /// </remarks>
    public static IReadOnlyList<ProtocolServerRegistration> Registrations { get; } =
    [
        new(["amqp", "amqps"], services => new Amqp0Broker(
            services.AuthenticationPolicyFor("amqp"),
            services.GetStore<MessageBus.MessageBus>(),
            new Amqp0BrokerOptions
            {
                IdleTimeout = services.IdleTimeout,
                OffersAnonymous = services.AuthenticationPolicy.Settings.AllowAnonymous,
            })),
        new(["amqp1", "amqp1s"], services => new Amqp1Container(
            services.AuthenticationPolicyFor("amqp1"),
            services.GetStore<MessageBus.MessageBus>(),
            new Amqp1ContainerOptions { IdleTimeout = services.IdleTimeout },
            new Amqp1SecurityNegotiationOptions
            {
                AllowsAnonymous = services.AuthenticationPolicy.Settings.AllowAnonymous,
                CanUpgradeToTls = services.IsTlsUpgradeAvailable,
            },
            services.IdentifiersForServer("amqp1"))),
        new(["az", "abfs", "abfss"], services => new AzureStorageProtocolServer(
            services.GetStore<ContentStore>(), services.ObjectMetadataIndex, services.AuthenticationPolicyFor("az"), services.TimeProvider,
            allowsPlaintextAuthentication: services.AuthenticationPolicy.Settings.AllowPlaintextAuthentication)),
        new(["coap"], services => new CoapProtocolServer(services.GetStore<ContentStore>(), CoapAccessRulesFor(services), services.CoapObservations)),
        new(["coaps"], services => new DeferredCoapsProtocolServer(services)),
        new(["dns"], services => new DnsDatagramRoutingProtocolServer(
            new DnsUdpProtocolServer(services.GetStore<DnsZoneSet>(), services.AllowsZoneTransfer), () => ComposeDnsOverQuic(services))),
        new(["dns"], services => new DnsConnectionRoutingProtocolServer(
            new DnsTcpProtocolServer(services.GetStore<DnsZoneSet>(), services.AllowsZoneTransfer), services.GetStore<DnsZoneSet>(), services.AllowsZoneTransfer, services.AuthenticationPolicyFor("dns"), services.ObliviousDohTarget, services.ObliviousDohProxy)),
        new(["gs"], services => new GoogleCloudStorageProtocolServer(
            services.GetStore<ContentStore>(), services.ObjectMetadataIndex, services.AuthenticationPolicyFor("gs"), services.TimeProvider)),
        // The gRPC server (ADR-0116, BL-445): stateless echo and reflection over HTTP/2 prior knowledge; grpcs is TLS from the
        // first byte through TlsSchemes (ALPN h2 then http/1.1), so the one registration claims both schemes.
        new([GrpcProtocolServer.PlainScheme, GrpcProtocolServer.TlsScheme], services => new GrpcProtocolServer(
            services.AuthenticationPolicyFor(GrpcProtocolServer.PlainScheme), services.RegisterGrpcScriptedMethods())),
        new(["kafka", "kafkas"], ComposeKafkaBroker),
        // The MASQUE proxy (ADR-0216, BL-2690) over QUIC and HTTP/3 on UDP, judging Proxy-Authorization by the proxy's policy (-U and
        // --proxy-user-file) and opening its outbound UDP flows through the one seam, whose allowed-target rule is the HTTP proxy's
        // and SOCKS's (--proxy-allow-origin). The certificate comes from QuicCertificate, as WebTransport's does. A composition
        // that offers no UDP seam (nothing is served through it) gets one that connects nowhere.
        new([MasqueHttp3ProtocolServer.Scheme], services => new MasqueHttp3ProtocolServer(
            services.ProxyAuthenticationPolicy,
            () => MasqueCertificateFrom(services.QuicCertificate),
            services.UdpOriginConnector ?? new InMemoryUdpOriginConnector(),
            services.IdleTimeout,
            services.MasqueTunnel?.Settings,
            services.MasqueTunnel?.Listeners)),
        // The same proxy over TCP with TLS from the first byte and an HTTP/1.1 Upgrade (RFC 9298 section 3.3, BL-2914), on the port the
        // HTTP/3 server above uses on UDP: the two share one masque listen URL as an https listen URL shares its port with --http3.
        new([MasqueHttp3ProtocolServer.Scheme], services => new MasqueUpgradeProtocolServer(
            services.ProxyAuthenticationPolicy,
            services.UdpOriginConnector ?? new InMemoryUdpOriginConnector(),
            services.MasqueTunnel?.Settings,
            services.MasqueTunnel?.Listeners)),
        // The MCP server (ADR-0111, BL-978) at /mcp, since an mcp listen URL takes no path; mcps is TLS from the first byte
        // through TlsSchemes with ALPN http/1.1, so the one registration claims both schemes.
        new([McpProtocolServer.PlainScheme, McpProtocolServer.SecureScheme], services => new McpProtocolServer(
            services.GetStore<ContentStore>(), services.AuthenticationPolicyFor(McpProtocolServer.PlainScheme), SurlVersion,
            services.TimeProvider, RandomNumberGenerator.Create())),
        // mcp+stdio (ADR-0111 decision 5, BL-979) claims its scheme only; McpStdioComposition serves it on standard input and output.
        new(["mcp+stdio"], _ => new McpStdioListenUrlServer()),
        // The memcached server (ADR-0234, BL-3047): one set of items for memcached and memcacheds, memory only and held by
        // ComposedProtocolServices.RegisterMemcachedItems so ComposedStores controls it; memcacheds is TLS from the first byte through TlsSchemes.
        new(["memcached", "memcacheds"], ComposeMemcachedServer),
        // The MQTT 5.0 broker (ADR-0093, BL-975) over the one message bus the MQTT server shares, so retained messages
        // persist where the bus persists them; only session state is the broker's. mqtt5s is TLS from the first byte through
        // TlsSchemes. mqtt5+ws is a WebSocket upgrade in front of a second Mqtt5Broker over the same Mqtt5BrokerState,
        // so its logins are judged over the accounts allowed on mqtt5+ws (ADR-0102 decision 4.3, BL-1911). mqtt stays
        // the 3.1.1 server.
        new(["mqtt5", "mqtt5s"], services => ComposeMqtt5Broker(services, "mqtt5")),
        new(["mqtt5+ws"], services => new Mqtt5WebSocketServer(ComposeMqtt5Broker(services, "mqtt5+ws"))),
        new(["nats", NatsServer.TlsScheme], services => new NatsServer(
            services.AuthenticationPolicyFor("nats"),
            services.GetStore<MessageBus.MessageBus>(),
            new NatsServerOptions
            {
                IdleTimeout = services.IdleTimeout,
                AllowsAnonymous = services.AuthenticationPolicy.Settings.AllowAnonymous,
            },
            services.IdentifiersForServer("nats"))),
        new([OciRegistryProtocolServer.Scheme], services => new OciRegistryProtocolServer(
            services.GetStore<ContentStore>(), services.AuthenticationPolicyFor(OciRegistryProtocolServer.Scheme), services.TimeProvider)),
        // The Redis server (ADR-0106, BL-492): one keyspace for redis and rediss, memory only and held by ComposedProtocolServices.RegisterKeyspace so ComposedStores controls it (BL-1161); rediss is TLS from the first byte through TlsSchemes.
        new(["redis", "rediss"], services => new RedisServer(services.AuthenticationPolicyFor("redis"), services.RegisterKeyspace(), services.GetStore<MessageBus.MessageBus>())),
        new(["s3"], services => new S3ProtocolServer(
            services.GetStore<ContentStore>(), services.ObjectMetadataIndex, services.AuthenticationPolicyFor("s3"), services.TimeProvider)),
        // The SignalR hubs (ADR-0119, BL-450; ADR-0153, BL-1039): each listen URL's hub at its own path, with its own
        // SignalRHubConnections; signalrs is TLS from the first byte through TlsSchemes, so the one registration claims both.
        new([SignalRProtocolServer.PlainScheme, SignalRProtocolServer.TlsScheme], services => new SignalRHubRoutingProtocolServer(
            hubPath => new SignalRProtocolServer(
                hubPath,
                new SignalRHubConnections(services.TimeProvider),
                services.AuthenticationPolicyFor(SignalRProtocolServer.PlainScheme)))),
        new([SocketIoProtocolServer.PlainScheme,SocketIoProtocolServer.TlsScheme], services => new SocketIoProtocolServer(
            SocketIoServedNamespaces.FromListenPath(null), new SocketIoSessions(), services.AuthenticationPolicyFor(SocketIoProtocolServer.PlainScheme))),
        new(["stomp"], services => new StompServer(
            services.AuthenticationPolicyFor("stomp"),
            services.GetStore<MessageBus.MessageBus>(),
            new StompServerOptions { IdleTimeout = services.IdleTimeout })),
        ProtocolServerRegistration.ImplicitTls("stomps", "stomp"),
        // The syslog collector (ADR-0232, BL-3026) over the one message bus: syslog is received over UDP and TCP on one port, so it is
        // two entries; syslogs is TLS from the first byte through TlsSchemes. Nothing in syslog logs in.
        new(["syslog"], services => new SyslogDatagramProtocolServer(services.GetStore<MessageBus.MessageBus>())) { MakesLogin = false },
        new(["syslog", "syslogs"], services => new SyslogConnectionProtocolServer(services.GetStore<MessageBus.MessageBus>())) { MakesLogin = false },
        new([WebTransportProtocolServer.Scheme], services => new WebTransportProtocolServer(
            services.AuthenticationPolicyFor(WebTransportProtocolServer.Scheme),
            () => WebTransportCertificateFrom(services.QuicCertificate),
            services.IdleTimeout)
        {
            ShutdownGrace = ComposeWebTransportShutdownGrace(services.ShutdownGracePeriod),
        }),
        // The WireGuard peer (ADR-0219, BL-2713) over UDP: the instance's one tunnel when it serves a wireguard listen URL, else (only the
        // schemes are wanted, nothing is served) a peer with a key of its own and no client.
        new([WireGuardProtocolServer.Scheme], services => services.WireGuard?.Tunnel.Server
            ?? new WireGuardProtocolServer(RandomNumberGenerator.GetBytes(WireGuardPeer.KeyLength), [], new CryptographicWireGuardRandom())),
        new(["xmpp"], services => new XmppServer(new XmppServerOptions
        {
            MailDomains = services.MailDomains,
            IsTlsUpgradeAvailable = services.IsTlsUpgradeAvailable,
            AllowPlaintextAuthentication = services.AuthenticationPolicy.Settings.AllowPlaintextAuthentication,
            OffersAnonymous = services.AuthenticationPolicy.Settings.AllowAnonymous,
            AuthenticationPolicy = services.AuthenticationPolicyFor("xmpp"),
            RandomSource = new IdentifierXmppRandomSource(services.IdentifiersForServer("xmpp")),
            AccountBook = services.RegisterXmppAccountBook(),
        })),
        ProtocolServerRegistration.ImplicitTls("xmpps", "xmpp"),
    ];

    // The memcached server over the instance's one set of items. Its second policy judges the login under the key "auth"
    // where no login is needed: the same accounts with anonymous use off, plain-text logins allowed and no fault plan
    // (ADR-0234 decision 5); the server applies the plain-text rule itself.
    internal static MemcachedServer ComposeMemcachedServer(ComposedProtocolServices services)
    {
        var policy = services.AuthenticationPolicyFor("memcached");
        var optionalLoginPolicy = AuthenticationComposition.ComposePolicy(
            policy.Settings with { AllowAnonymous = false, AllowPlaintextAuthentication = true },
            services.TimeProvider,
            services.Events,
            faults: null);
        var options = new MemcachedServerOptions
        {
            AllowsAnonymous = services.AuthenticationPolicy.Settings.AllowAnonymous,
            AllowsPlaintextAuth = services.AuthenticationPolicy.Settings.AllowPlaintextAuthentication,
        };

        return new MemcachedServer(options, policy, optionalLoginPolicy, services.RegisterMemcachedItems(), services.TimeProvider);
    }

    // The Kafka broker (ADR-0105, BL-973) over the one message bus the MQTT server shares. kafkas is TLS from the
    // first byte through TlsSchemes, so the one registration claims both schemes. Fetch is served in the
    // codec --kafka-fetch-compression names (BL-974), uncompressed by default; Produce and InitProducerId share one KafkaProducerStates.
    internal static KafkaBroker ComposeKafkaBroker(ComposedProtocolServices services)
    {
        var bus = services.GetStore<MessageBus.MessageBus>();
        var policy = services.AuthenticationPolicyFor("kafka");
        var producerStates = new KafkaProducerStates();
        var coordinator = new KafkaGroupCoordinator(services.TimeProvider);
        return new KafkaBroker(policy,
        [
            new KafkaApiVersionsAnswerer(),
            ComposeKafkaMetadataAnswerer(services),
            new KafkaSaslHandshakeAnswerer(policy),
            new KafkaSaslAuthenticateAnswerer(),
            new KafkaProduceAnswerer(bus, producerStates),
            new KafkaInitProducerIdAnswerer(producerStates),
            new KafkaFetchAnswerer(bus, services.KafkaFetchCompression),
            new KafkaListOffsetsAnswerer(bus),
            new KafkaCreateTopicsAnswerer(bus),
            new KafkaFindCoordinatorAnswerer(bus),
            new KafkaJoinGroupAnswerer(coordinator, bus),
            new KafkaSyncGroupAnswerer(coordinator, bus),
            new KafkaHeartbeatAnswerer(coordinator, bus),
            new KafkaLeaveGroupAnswerer(coordinator, bus),
            new KafkaOffsetCommitAnswerer(coordinator, bus),
            new KafkaOffsetFetchAnswerer(bus),
            new KafkaDescribeGroupsAnswerer(coordinator, bus),
            new KafkaListGroupsAnswerer(coordinator, bus),
        ], new KafkaBrokerState(producerStates, coordinator));
    }

    // An MQTT 5.0 broker over the instance's one broker state, judging logins by the scheme's view of the accounts; the
    // one policy judges both the CONNECT password and enhanced authentication (ADR-0093 decision 2, BL-1903).
    private static Mqtt5Broker ComposeMqtt5Broker(ComposedProtocolServices services, string scheme)
    {
        var policy = services.AuthenticationPolicyFor(scheme);
        return new Mqtt5Broker(
            services.Mqtt5BrokerState, policy,
            saslAuthenticationPolicy: policy,
            disconnectsAfterRetained: services.Mqtt5DisconnectsAfterRetained);
    }

    // The Metadata answerer draws the cluster ID once from the "kafka" server-life source (ADR-0124 decision 6, BL-1001),
    // so a seeded instance announces the same cluster_id every run.
    internal static KafkaMetadataAnswerer ComposeKafkaMetadataAnswerer(ComposedProtocolServices services) =>
        new(services.GetStore<MessageBus.MessageBus>(), services.IdentifiersForServer("kafka"));

    // The WebTransport server's drain once the engine has given up on the exchange (ADR-0117 decision 6): its own
    // five seconds, or --shutdown-grace when that is shorter, so a stop asked to be at once is (ADR-0237).
    internal static TimeSpan ComposeWebTransportShutdownGrace(TimeSpan shutdownGracePeriod) =>
        shutdownGracePeriod < WebTransportApplicationProtocol.ShutdownGrace ? shutdownGracePeriod : WebTransportApplicationProtocol.ShutdownGrace;

    // DNS over QUIC (ADR-0092 decision 5) over the served certificate; built on its first flow, once server
    // TLS has filled the source. --dns-transport quic without a certificate is refused (58) before any listener binds.
    internal static DnsOverQuicProtocolServer ComposeDnsOverQuic(ComposedProtocolServices services)
    {
        var certificate = services.QuicCertificate.Certificate
            ?? throw new InvalidOperationException("DNS over QUIC needs the served certificate, which the start refuses to go without.");
        return new DnsOverQuicProtocolServer(
            services.GetStore<DnsZoneSet>(), certificate.Chain, certificate.Key, services.IdleTimeout, services.AllowsZoneTransfer)
        {
            EchKeys = certificate.EchKeys,
        };
    }

    // What the MASQUE and WebTransport servers serve in QUIC's TLS 1.3 once server TLS has filled the source: the
    // certificate and the ECH keys that go with it (ADR-0240 decision 8).
    internal static MasqueServerCertificate? MasqueCertificateFrom(QuicCertificateSource source) =>
        source.Certificate is { } certificate
            ? new MasqueServerCertificate(certificate.Chain, certificate.Key) { EchKeys = certificate.EchKeys }
            : null;

    internal static WebTransportServerCertificate? WebTransportCertificateFrom(QuicCertificateSource source) =>
        source.Certificate is { } certificate
            ? new WebTransportServerCertificate(certificate.Chain, certificate.Key) { EchKeys = certificate.EchKeys }
            : null;

    /// <summary>
    /// Who may read and write over <c>coap</c> and <c>coaps</c> (ADR-0097 decision 6): <c>--allow-anonymous</c>, and whether a
    /// login is required to read: an account allowed on <c>coap</c> is held or has been held, or the <c>--user-ldap</c>
    /// directory serves it (ADR-0149, amendment 2). CoAP carries no password, so a directory only makes the server private: no
    /// peer logs in through it. The question is asked at each read, so an account added while the server runs counts at once,
    /// and removing the last one leaves reads refused until a reset or restore returns the accounts to a state in which there
    /// never was one (ADR-0132, amendment 5).
    /// </summary>
    internal static CoapAccessRules CoapAccessRulesFor(ComposedProtocolServices services)
    {
        var settings = services.AuthenticationPolicyFor("coap").Settings;
        return new CoapAccessRules(services.AuthenticationPolicy.Settings.AllowAnonymous, () => settings.IsLoginRequiredToRead("coap"));
    }

    /// <summary>
    /// Builds every extended protocol server <see cref="Registrations"/> lists, in its order.
    /// </summary>
    /// <param name="services">What the servers are built from.</param>
    /// <returns>The servers.</returns>
    public static IReadOnlyList<IProtocolServer> Compose(ExtendedProtocolServerServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return SurlServerComposition.ComposeProtocolServers(Registrations, services.ComposedServices);
    }
}
