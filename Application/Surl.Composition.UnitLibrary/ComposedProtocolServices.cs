using Surl.Authentication;
using Surl.Content;
using Surl.Cookies;
using Surl.Core;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Extended.Protocol.Grpc;
using Surl.Extended.Protocol.Kafka;
using Surl.Extended.Protocol.Memcached;
using Surl.Extended.Protocol.Mqtt5;
using Surl.Extended.Protocol.Redis;
using Surl.Extended.Protocol.Xmpp;
using Surl.MailStore;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;
using Surl.Protocol.Ldap;
using Surl.Protocol.Ssh;
using Surl.Protocol.Telnet;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Composition;

/// <summary>
/// What a <see cref="ProtocolServerRegistration"/> builds its server from: the services composed
/// once per start and shared by every server (ADR-0124, decision 2), and the servers earlier
/// entries of a composition over them have built.
/// </summary>
/// <param name="contentStore">The one content store every protocol server reads.</param>
/// <param name="serviceState">The message bus, the mail store, the LDAP server and the object metadata index.</param>
/// <param name="authenticationPolicy">The one policy every login is judged by.</param>
/// <param name="timeProvider">The one clock.</param>
/// <param name="sshHostKeys">The SSH server's host keys.</param>
/// <param name="sshAlgorithms">The SSH algorithms offered.</param>
/// <param name="isTlsUpgradeAvailable">
/// Whether a TLS upgrade can be offered: a start passes
/// <see cref="ServerTlsComposition.IsTlsUpgradeAvailable"/>, true when a certificate is configured or TLS-SRP is served.
/// </param>
/// <param name="echoesWebSocketMessages">Whether <c>--ws-echo</c> is given.</param>
/// <param name="advertisesHttp3">Whether <c>--http3</c> is given.</param>
/// <remarks>
/// Public because more than one host calls it, but not a supported programming interface: it may
/// change in any release (ADR-0099, decision 1).
/// </remarks>
public sealed class ComposedProtocolServices(
    ContentStore contentStore,
    ServiceState serviceState,
    AuthenticationPolicy authenticationPolicy,
    TimeProvider timeProvider,
    SshHostKeySet sshHostKeys,
    SshAlgorithmOffer sshAlgorithms,
    bool isTlsUpgradeAvailable,
    bool echoesWebSocketMessages,
    bool advertisesHttp3) : IAdditionalStoreServices
{
    private readonly Dictionary<string, IProtocolServer> composedServers = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the one object metadata index of the content store's served root, which the
    /// object-store servers (the S3 server) keep each object's metadata and ETag in (ADR-0100, decision 2.3).
    /// </summary>
    public ObjectMetadataIndex ObjectMetadataIndex { get; } = serviceState.ObjectMetadataIndex;

    /// <summary>
    /// Gets a value indicating whether <c>--allow-zone-transfer</c> is given, so the DNS server
    /// answers AXFR and IXFR (ADR-0092 decision 4); off unless set.
    /// </summary>
    public bool AllowsZoneTransfer { get; init; }

    /// <summary>
    /// Gets the instance's store registry: the stores the start loaded (the message bus, the mail store, the LDAP server and the
    /// DNS zones), the content store the servers serve and, once a Redis server asks for it, the keyspace. Every one is reached
    /// through <see cref="GetStore{T}"/> (ADR-0200, decision 4).
    /// </summary>
    public StoreRegistry Stores { get; } = AddServedContent(serviceState.Stores, contentStore);

    /// <summary>Finds the one registered store whose instance is a <typeparamref name="T"/> (ADR-0200, decision 4).</summary>
    /// <typeparam name="T">The type of the store, or of the domain object a built-in registration returns.</typeparam>
    /// <returns>The matching store.</returns>
    /// <exception cref="InvalidOperationException">No registered store is a <typeparamref name="T"/>, or several are.</exception>
    public T GetStore<T>()
        where T : class => Stores.GetStore<T>();

    private static StoreRegistry AddServedContent(StoreRegistry stores, ContentStore contentStore)
    {
        if (stores.Find(StoreRegistry.ServedContentName) is null)
        {
            stores.AddBuiltIn(new LoadedServiceStore<ContentStore>(StoreRegistry.ServedContentName, [], contentStore));
        }

        return stores;
    }

    /// <summary>
    /// Gets <c>--mqtt-hold-subscription</c>'s count, which the MQTT server for <c>mqtt</c> and <c>mqtts</c> holds each
    /// subscription open to (ADR-0014 Amendment 1); <see langword="null"/>, holding none, unless set.
    /// </summary>
    public int? MqttHoldSubscriptionCount { get; init; }

    /// <summary>
    /// Gets a value indicating whether <c>--mqtt5-disconnect-after-retained</c> is given, so the MQTT 5 broker
    /// disconnects a client with <c>0x00</c> after a subscribe's retained messages (ADR-0093 decision 9); off unless set.
    /// </summary>
    public bool Mqtt5DisconnectsAfterRetained { get; init; }

    /// <summary>
    /// Gets the instance's one MQTT 5.0 broker state, over the message bus, which the broker for <c>mqtt5</c>
    /// and <c>mqtt5s</c> and the broker behind <c>mqtt5+ws</c> share, so connected clients, sessions and pending Wills
    /// are one set across the three schemes (ADR-0093 decision 0); built on first use.
    /// </summary>
    internal Mqtt5BrokerState Mqtt5BrokerState => field ??= new Mqtt5BrokerState(GetStore<MessageBus.MessageBus>()) { Events = Events };

    /// <summary>
    /// Gets the codec of the record batches the Kafka broker serves to a fetch, from
    /// <c>--kafka-fetch-compression</c> (ADR-0105 decision 4); none unless set.
    /// </summary>
    public KafkaCompressionCodec KafkaFetchCompression { get; init; }

    /// <summary>
    /// Gets the source of the certificate QUIC's TLS 1.3 serves, which the servers answering over QUIC
    /// read when a connection arrives and the composition fills once it has made the certificate.
    /// </summary>
    public QuicCertificateSource QuicCertificate { get; } = new();

    /// <summary>Gets the observers of the process, which <c>coap</c> and <c>coaps</c> share so a change notifies an observer over either (ADR-0097 decision 0).</summary>
    public Surl.Extended.Protocol.Coap.CoapObservations CoapObservations { get; } = new();

    /// <summary>Gets the one policy, over every account.</summary>
    public AuthenticationPolicy AuthenticationPolicy { get; } = authenticationPolicy;

    /// <summary>
    /// Gets the policy a server answering a scheme judges logins by, over the accounts allowed on it
    /// (ADR-0102, decision 4.3; <see cref="SchemeAuthenticationPolicies.For"/>); <see langword="null"/>,
    /// as when only schemes are wanted, for <see cref="AuthenticationPolicy"/> on every scheme. A
    /// server with a login is composed with <see cref="AuthenticationPolicyFor"/> its scheme.
    /// </summary>
    public Func<string, AuthenticationPolicy>? AuthenticationPolicyForScheme { get; init; }

    /// <summary>
    /// The policy a server answering <paramref name="scheme"/> judges logins by: its scheme's view
    /// of the accounts, or <see cref="AuthenticationPolicy"/> when no view is composed.
    /// </summary>
    /// <param name="scheme">The server's scheme, the plaintext one of a TLS twin.</param>
    /// <returns>The policy.</returns>
    public AuthenticationPolicy AuthenticationPolicyFor(string scheme) =>
        AuthenticationPolicyForScheme is { } policyFor ? policyFor(scheme) : AuthenticationPolicy;

    /// <summary>
    /// The instance's one XMPP account book (ADR-0204), made over <see cref="TimeProvider"/> and <see cref="Events"/> on
    /// first use and registered in <see cref="Stores"/>, which the composed <c>xmpp</c> and <c>xmpps</c> server serves
    /// rosters and offline messages from.
    /// </summary>
    /// <returns>The account book.</returns>
    internal XmppAccountBook RegisterXmppAccountBook()
    {
        if (Stores.FindHeld<XmppAccountBook>() is { } registered)
        {
            return registered;
        }

        var book = new XmppAccountBook(TimeProvider) { Events = Events, StoreName = XmppAccountStoreRegistration.Name };
        Stores.AddBuiltIn(new LoadedServiceStore<XmppAccountBook>(XmppAccountStoreRegistration.Name, [], book));
        return book;
    }

    /// <summary>
    /// The instance's one set of scripted gRPC methods (ADR-0116 amendment 3), made on first use and registered in
    /// <see cref="Stores"/>, which the composed <c>grpc</c> and <c>grpcs</c> server answers from.
    /// </summary>
    /// <returns>The scripted methods.</returns>
    internal GrpcScriptedMethods RegisterGrpcScriptedMethods()
    {
        if (Stores.FindHeld<GrpcScriptedMethods>() is { } registered)
        {
            return registered;
        }

        var scripted = new GrpcScriptedMethods();
        Stores.AddBuiltIn(new LoadedServiceStore<GrpcScriptedMethods>(GrpcScriptedMethodStoreRegistration.Name, [], scripted));
        return scripted;
    }

    /// <summary>
    /// The instance's one scripted TELNET conversation (ADR-0205), made over <see cref="Events"/> on first use and
    /// registered in <see cref="Stores"/>, which the composed <c>telnet</c> server answers from.
    /// </summary>
    /// <returns>The script.</returns>
    internal TelnetScript RegisterTelnetScript()
    {
        if (Stores.FindHeld<TelnetScript>() is { } registered)
        {
            return registered;
        }

        var script = new TelnetScript { Events = Events, StoreName = TelnetScriptStoreRegistration.Name };
        Stores.AddBuiltIn(new LoadedServiceStore<TelnetScript>(TelnetScriptStoreRegistration.Name, [], script));
        return script;
    }

    /// <summary>
    /// The instance's one WebDAV state (ADR-0213 decision 6), made by <see cref="WebDavComposition.ComposeState"/> and registered in <see cref="Stores"/> as the
    /// <c>webdav</c> store's; the HTTP servers and the answerer already hold this same object through <see cref="WebDavState"/>.
    /// </summary>
    /// <returns>The state.</returns>
    internal Surl.WebDav.WebDavState RegisterWebDavState()
    {
        Stores.AddBuiltIn(new LoadedServiceStore<Surl.WebDav.WebDavState>(WebDavStoreRegistration.Name, [], WebDavState!));
        return WebDavState!;
    }

    /// <summary>
    /// Gets the instance's one Redis keyspace, which the <c>redis</c> and <c>rediss</c> server keeps its keys in and
    /// <see cref="ComposedStores"/> seeds, resets, snapshots and restores (ADR-0158): the one registered in
    /// <see cref="Stores"/>, made over <see cref="TimeProvider"/> and <see cref="Events"/> by the first call, so set
    /// <see cref="Events"/> first.
    /// </summary>
    /// <returns>The keyspace, also found through <c>GetStore&lt;RedisKeyspace&gt;()</c> from then on.</returns>
    internal RedisKeyspace RegisterKeyspace()
    {
        if (Stores.FindHeld<RedisKeyspace>() is { } registered)
        {
            return registered;
        }

        var keyspace = new RedisKeyspace(TimeProvider, Events);
        Stores.AddBuiltIn(new LoadedServiceStore<RedisKeyspace>(StoreName.Keyspace, [], keyspace));
        return keyspace;
    }

    /// <summary>
    /// Gets <c>--max-filesize</c>, which lowers the memcached server's value limit when it is smaller; 0, no option,
    /// unless set.
    /// </summary>
    public long MaxUploadBytes { get; init; }

    /// <summary>
    /// The instance's one set of memcached items, which the <c>memcached</c> and <c>memcacheds</c> server keeps its
    /// values in and <see cref="ComposedStores"/> resets, snapshots and restores (ADR-0234 decision 11): the one
    /// registered in <see cref="Stores"/>, made over <see cref="TimeProvider"/>, <see cref="Events"/> and
    /// <see cref="MaxUploadBytes"/> by the first call.
    /// </summary>
    /// <returns>The items.</returns>
    internal MemcachedItems RegisterMemcachedItems()
    {
        if (Stores.FindHeld<MemcachedItems>() is { } registered)
        {
            return registered;
        }

        var items = new MemcachedItems(TimeProvider, Events, MaxUploadBytes);
        Stores.AddBuiltIn(new LoadedServiceStore<MemcachedItems>(MemcachedItems.StoreName, [], items));
        return items;
    }

    /// <summary>
    /// The instance's one set of scripted HTTP answers (ADR-0201), made on first use and registered in <see cref="Stores"/>, which
    /// the composed <c>http</c> and <c>https</c> servers and the HTTP/3 server ask.
    /// </summary>
    /// <returns>The scripted answers.</returns>
    internal ScriptedHttpResponses RegisterScriptedResponses()
    {
        if (Stores.FindHeld<ScriptedHttpResponses>() is { } registered)
        {
            return registered;
        }

        var responses = new ScriptedHttpResponses();
        Stores.AddBuiltIn(new LoadedServiceStore<ScriptedHttpResponses>(ScriptedResponseStoreRegistration.Name, [], responses));
        return responses;
    }

    /// <summary>Gets the one clock.</summary>
    public TimeProvider TimeProvider { get; } = timeProvider;

    /// <summary>
    /// Gets the instance's one event stream, which the stores, the policy and the serving engine
    /// publish on (ADR-0124, decision 1); a publisher that publishes nothing unless set.
    /// </summary>
    public ISurlEventPublisher Events { get; init; } = DiscardingSurlEventPublisher.Instance;

    /// <summary>
    /// Gets the instance's one fault plan, which the stores, the policy and the serving engine
    /// consult (ADR-0124, decision 4); a plan with no rules unless set.
    /// </summary>
    public IFaultPlan Faults { get; init; } = EmptyFaultPlan.Instance;

    /// <summary>
    /// Gets <c>--idle-timeout</c> as the serving engine applies it (ADR-0006 section 1),
    /// <see cref="TimeSpan.Zero"/> when it is off: what the NATS server paces its own PINGs by
    /// (ADR-0113 decision 5); 120 seconds, the option's default, unless set.
    /// </summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Gets <c>--shutdown-grace</c> as the serving engine applies it (ADR-0237), which bounds the WebTransport
    /// server's own drain; <see cref="ServingEngine.DefaultShutdownGracePeriod"/> unless set.
    /// </summary>
    public TimeSpan ShutdownGracePeriod { get; init; } = ServingEngine.DefaultShutdownGracePeriod;

    /// <summary>
    /// Gets the source of identifiers a server draws once, when it is created, named by the server (ADR-0124
    /// decision 6, BL-1001): from <c>--random-seed</c> and the name alone when a seed is given, so the Kafka cluster ID,
    /// the NATS <c>server_id</c> and the AMQP 1.0 <c>container-id</c> repeat every run; the cryptographic source unless set.
    /// </summary>
    public Func<string, IIdentifierRandom> IdentifiersForServer { get; init; } = _ => CryptographicIdentifierRandom.Instance;

    /// <summary>
    /// Gets every <c>--mail-domain</c>, which the XMPP server serves beside the listen URL host (ADR-0114 decision 1); none unless set.
    /// </summary>
    public IReadOnlyList<string> MailDomains { get; init; } = [];

    /// <summary>
    /// Gets how the proxies reach origins (ADR-0088 decision 2): the connector over the allowed-origin
    /// rule the start composed, which the SOCKS server shares; <see langword="null"/> when none is composed.
    /// </summary>
    public IOriginConnector? OriginConnector { get; init; }

    /// <summary>
    /// Gets the Oblivious DoH target <c>--odoh-target</c> asks for (ADR-0222 decision 3), one key for the instance's life; <see langword="null"/> without it.
    /// </summary>
    public ObliviousDohTarget? ObliviousDohTarget { get; init; }

    /// <summary>
    /// Gets the Oblivious DoH proxy <c>--odoh-proxy</c> asks for (ADR-0222 decision 4), over the outbound TLS seam under the same allowed-origin rule
    /// as <see cref="OriginConnector"/>; <see langword="null"/> without it.
    /// </summary>
    public ObliviousDohProxy? ObliviousDohProxy { get; init; }

    /// <summary>
    /// Gets the Oblivious HTTP gateway <c>--ohttp-gateway</c> asks for (ADR-0215 decision 3), one key for the instance's life, which the HTTP server and the HTTP/3 server share; <see langword="null"/> without it.
    /// </summary>
    public Surl.Protocol.Http.ObliviousGatewayEndpoint? ObliviousGateway { get; init; }

    /// <summary>
    /// Gets the Oblivious HTTP relays each <c>--ohttp-relay</c> asks for (ADR-0215 decision 4), over the same allowed-origin rule as <see cref="OriginConnector"/>; <see langword="null"/> without any.
    /// </summary>
    public IReadOnlyList<Surl.Protocol.Http.ObliviousRelayEndpoint>? ObliviousRelays { get; init; }

    /// <summary>
    /// Gets how a server opens outbound UDP flows to origins (ADR-0216 decision 4): a <c>SocketUdpOriginConnector</c>
    /// over the very allowed-origin rule <see cref="OriginConnector"/> is composed over; <see langword="null"/> when none is composed.
    /// </summary>
    public IUdpOriginConnector? UdpOriginConnector { get; init; }

    /// <summary>
    /// Gets the MASQUE proxy's CONNECT-IP tunnel (ADR-0216 decision 5, BL-2883): the addresses and the one listener factory of the listen URLs on the
    /// tunnel address; <see langword="null"/> when the instance serves no <c>masque</c> listen URL.
    /// </summary>
    public MasqueTunnelComposition? MasqueTunnel { get; init; }

    /// <summary>
    /// Gets the WireGuard peer and its user-space IP endpoint (ADR-0219, BL-2713): the one tunnel whose listener factory serves the listen URLs
    /// on the tunnel address; <see langword="null"/> when the instance serves no <c>wireguard</c> listen URL.
    /// </summary>
    public WireGuardTunnelComposition? WireGuard { get; init; }

    /// <summary>
    /// Gets the <c>direct-tcpip</c> forwarding the SSH server is given (ADR-0051 Amendment 3): the destinations a client may
    /// open channels to and the connector that reaches them; <see langword="null"/> without <c>--allow-tcp-forwarding</c>.
    /// </summary>
    public SshTcpForwarding? SshTcpForwarding { get; init; }

    /// <summary>
    /// Gets the policy the HTTP proxy judges <c>Proxy-Authorization</c> by (ADR-0088 decision 5): over
    /// the proxy's own accounts, which asks for a login even after the last of them is removed (ADR-0132
    /// amendment 4), or, for a start given neither <c>-U</c> nor <c>--proxy-user-file</c>, one that asks for no login.
    /// </summary>
    public IAuthenticationPolicy ProxyAuthenticationPolicy { get; init; } = new AnonymousAuthenticationPolicy();

    /// <summary>
    /// Gets the GSS-API login the SOCKS5 server offers as method <c>01</c> (BL-1066): built over the
    /// <c>--keytab</c> acceptor; <see langword="null"/> without a keytab, so SOCKS5 offers none.
    /// </summary>
    public Surl.Protocol.Socks.SocksGssApiLogin? SocksGssApiLogin { get; init; }

    /// <summary>Gets the SSH server's host keys.</summary>
    public SshHostKeySet SshHostKeys { get; } = sshHostKeys;

    /// <summary>Gets the SSH algorithms offered.</summary>
    public SshAlgorithmOffer SshAlgorithms { get; } = sshAlgorithms;

    /// <summary>
    /// Gets a value indicating whether a TLS upgrade can be offered: a start sets it from
    /// <see cref="ServerTlsComposition.IsTlsUpgradeAvailable"/>, true when a certificate is configured or TLS-SRP is served.
    /// </summary>
    public bool IsTlsUpgradeAvailable { get; } = isTlsUpgradeAvailable;

    /// <summary>Gets a value indicating whether <c>--ws-echo</c> is given.</summary>
    public bool EchoesWebSocketMessages { get; } = echoesWebSocketMessages;

    /// <summary>Gets the <c>--ws-subprotocol</c> names given, each once (ADR-0225 decision 3); none serves no subprotocol.</summary>
    public IReadOnlyList<string> WebSocketSubprotocols { get; init; } = [];

    /// <summary>Gets a value indicating whether <c>--ws-subprotocol-required</c> is given.</summary>
    public bool RequiresWebSocketSubprotocol { get; init; }

    /// <summary>Gets the <c>--ws-extended-connect</c> versions given, each once (ADR-0227 decision 3); none serves WebSocket by HTTP/1.1 only.</summary>
    public IReadOnlyList<string> WebSocketExtendedConnect { get; init; } = [];

    /// <summary>Gets a value indicating whether <c>--http3</c> is given, so the HTTP server adds <c>Alt-Svc</c> on https.</summary>
    public bool AdvertisesHttp3 { get; } = advertisesHttp3;

    /// <summary>
    /// Gets every <c>--set-cookie</c>, in command-line order, which the HTTP server, for <c>http</c> and
    /// <c>https</c>, adds to the replies each is scoped to (ADR-0189); none unless set.
    /// </summary>
    public IReadOnlyList<CookieDefinition> Cookies { get; init; } = [];

    /// <summary>
    /// Gets every <c>--add-header</c>, in command-line order, which the HTTP server and the HTTP/3 server add to the
    /// answers each pattern matches (ADR-0209); none unless set.
    /// </summary>
    public IReadOnlyList<ResponseHeaderDefinition> ResponseHeaders { get; init; } = [];

    /// <summary>
    /// Gets the <c>--accept-ch</c> and <c>--critical-ch</c> advertisements, which the HTTP server and the HTTP/3 server share
    /// (ADR-0226); <see langword="null"/>, the default, when neither was given.
    /// </summary>
    public Surl.Protocol.Http.ClientHintHeaderRules? ClientHintHeaders { get; init; }

    /// <summary>
    /// Gets the <c>--vary</c> rules, which the HTTP server and the HTTP/3 server share (ADR-0226); <see langword="null"/>,
    /// the default, when none was given.
    /// </summary>
    public Surl.Protocol.Http.ClientHintVariantRules? ClientHintVariants { get; init; }

    /// <summary>
    /// Gets the instance's one OpenID provider (ADR-0211), which the HTTP server and the HTTP/3 server share, as they share
    /// the scripted answers; <see langword="null"/>, the default, when no <c>--oauth2-client</c> was given.
    /// </summary>
    public OpenIdProviderHost? OpenIdProvider { get; init; }

    /// <summary>
    /// Gets the WebDAV answerer (ADR-0213), over the shared content store, which the HTTP server and the HTTP/3 server
    /// hand the WebDAV methods to; <see langword="null"/>, the default, when <c>--webdav</c> was not given.
    /// </summary>
    public Surl.WebDav.PropfindAnswerer? WebDav { get; init; }

    /// <summary>
    /// Gets the instance's one WebDAV state (ADR-0213 decision 7): the object the <c>webdav</c> store holds, the answerer lists
    /// locks and dead properties from, and the HTTP/1.x, HTTP/2 and HTTP/3 servers guard a <c>PUT</c> by, so a lock taken over one
    /// listener guards a <c>PUT</c> over another; <see langword="null"/>, the default, when <c>--webdav</c> was not given.
    /// </summary>
    public Surl.WebDav.WebDavState? WebDavState { get; init; }

    /// <summary>
    /// Gets what <c>--dpop-required</c> asks for (ADR-0223), which the HTTP server and the HTTP/3 server share, one replay set
    /// between them; <see langword="null"/>, the default, when it was not given, and then every answer is as it was.
    /// </summary>
    public Surl.Protocol.Http.DpopRequirement? Dpop { get; init; }

    /// <summary>
    /// Gets the Privacy Pass issuer (ADR-0224 decision 3) the HTTP server and the HTTP/3 server share; <see langword="null"/>, the default, without <c>--privacy-pass-issuer</c>.
    /// </summary>
    public Surl.Protocol.Http.PrivacyPassIssuerEndpoint? PrivacyPassIssuer { get; init; }

    /// <summary>
    /// Gets the Privacy Pass origin (ADR-0224 decision 4) the HTTP server and the HTTP/3 server share, one spent set between them; <see langword="null"/>, the default, without <c>--require-private-token</c>.
    /// </summary>
    public Surl.Protocol.Http.PrivacyPassOriginRequirement? PrivacyPassOrigin { get; init; }

    /// <summary>
    /// Gets the event streams (ADR-0220), read from the <c>--sse</c> files at start, which the HTTP server and the HTTP/3 server
    /// share; <see langword="null"/>, the default, when <c>--sse</c> was not given.
    /// </summary>
    public Surl.Protocol.Http.ServerSentEventStreams? EventStreams { get; init; }

    /// <summary>
    /// Gets the compression dictionary rules (ADR-0214), made from <c>--compression-dictionary</c> and shared by the HTTP server and
    /// the HTTP/3 server: empty without the option, so they serve no dictionary; <see langword="null"/> when the instance serves no
    /// <c>http</c> or <c>https</c> listen URL.
    /// </summary>
    public Surl.Protocol.Http.CompressionDictionaryRules? CompressionDictionaries { get; init; }

    /// <summary>
    /// Gets the telemetry the OTLP receiver's sink keeps (ADR-0212, BL-2645), which the <c>otlp</c> store reads, resets, snapshots and
    /// restores; <see langword="null"/>, the default, when the instance has no receiver: then there is no <c>otlp</c> store. The
    /// option that turns the receiver on (BL-2646) sets it and builds the <c>OtlpReceiver</c> over it.
    /// </summary>
    public OtlpTelemetryStore? Otlp { get; init; }

    /// <summary>
    /// Gets the one OTLP receiver (ADR-0212, BL-2646) every HTTP version on the instance shares, built over <see cref="Otlp"/> from
    /// <c>--otlp-receiver</c> and <c>--otlp-path-prefix</c>; <see langword="null"/>, the default, when the option is not given.
    /// </summary>
    public Surl.Otlp.OtlpReceiver? OtlpReceiver { get; init; }

    /// <summary>
    /// Gets the instance's one book of resumable uploads in progress (ADR-0221), which the HTTP server, the HTTP/3 server and the
    /// <c>uploads</c> store share (BL-2863); <see langword="null"/>, the default, when resumable uploads are not on: then no server
    /// accepts one and the <c>uploads</c> store has none of its operations. The option that turns them on sets it.
    /// </summary>
    public Surl.Protocol.Http.ResumableUploads? ResumableUploads { get; init; }

    /// <summary>
    /// Finds the server an earlier entry of a composition over these services built for
    /// <paramref name="scheme"/>, so a second registration (an implicit-TLS scheme) shares it.
    /// </summary>
    /// <param name="scheme">A scheme an earlier entry registered.</param>
    /// <returns>The server.</returns>
    /// <exception cref="InvalidOperationException">No earlier entry registered <paramref name="scheme"/>.</exception>
    public IProtocolServer ComposedServerFor(string scheme) =>
        composedServers.TryGetValue(scheme, out var server)
            ? server
            : throw new InvalidOperationException($"No protocol server registered before this entry answers {scheme}.");

    internal void RecordComposed(ProtocolServerRegistration registration, IProtocolServer server)
    {
        foreach (var scheme in registration.Schemes)
        {
            composedServers[scheme] = server;
        }
    }
}
