# Surl.Composition

The one place protocol servers are composed (ADR-0099 decision 1). It references every original
protocol server (`Surl.Protocol.*`), every extended server (`Surl.Extended.Protocol.*`),
`Surl.Cli`, `Surl.Control`, `Surl.Composition.Stores` (the shared stores; its CLAUDE.md holds the store notes) and the libraries `Surl.Authentication`, `Surl.Content`,
`Surl.Cookies`, `Surl.Core`, `Surl.Networking`, `Surl.Output`, `Surl.Protocol.Abstractions`,
`Surl.MessageBus`, `Surl.Kerberos` and `Surl.Dtls`. `Surl.Console` and `Surl.Api` reference
it, and `Surl.Mcp` reaches it through `Surl.Api`. It references no host, and no protocol server or
horizontal library may reference it (ADR-0099 decision 11, held by
`Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs`).

The ordered start is `SurlServerComposition`, one partial class split by concern (BL-2557), each file under about 200 lines
and none changing behaviour: `.Start.cs` (`ComposeAsync`, the option refusals, `ComposeAvailableAsync`), `.Authentication.cs`
(the start files read before the lock), `.Locks.cs` (the data directory's and writable shares' locks), `.UnderTheLock.cs`
(`ComposeUnderTheLockAsync`: the service state, the servers, the additional stores, the seeds), `.Stores.cs` (`ComposeStores` and
the controlled store registrations), `.Serving.cs` (the origin connector, server TLS and the HTTP/3 server) and `.BindFailures.cs`
(`FormatBindFailure`, `FormatMissingCertificate`), beside `SurlServerComposition.cs` (the protocol server list, the content store, the service state load and the other shared composers).
The notes on the stores themselves (`ComposedStores`, reset, snapshot, restore, reads, saving, adding a store) are in
`Surl.Composition.Stores.UnitLibrary/CLAUDE.md`; the notes below are the start-up ones.

- `SurlServerComposition.ComposeProtocolServers` builds every original server `surl` registers,
  in registration order, by iterating the explicit list `ProtocolServerRegistrations.Original`
  (ADR-0124 decision 2, BL-804): one `ProtocolServerRegistration(Schemes, Create)` per server,
  `Create` building it from the start's `ComposedProtocolServices` (content store, mail store,
  message bus, LDAP server, policy, `TimeProvider`, SSH host keys and algorithms, the TLS-upgrade,
  `--ws-echo` and `--http3` flags, and the `--set-cookie` list, `Cookies`, which the HTTP server
  for `http` and `https` sets (ADR-0189, BL-1673), as the HTTP/3 server does: the start gives it
  `SurlCommandLine.Cookies` too (BL-1679)). `ComposedProtocolServices.ResponseHeaders`, the `--add-header` list as
  `ResponseHeaderDefinition`s, reaches the HTTP server through its registration and the HTTP/3 server through
  `ComposeHttp3ProtocolServer` (ADR-0209, BL-2618). `ComposedProtocolServices.OpenIdProvider`, made once per instance by
  `OAuth2Composition.Compose` from `--oauth2-client`, `--oauth2-token-path` and `--oauth2-token-lifetime`, is handed to the HTTP
  server's registration and to `ComposeHttp3ProtocolServer`, so HTTP/1.x, HTTP/2 and HTTP/3 share one (ADR-0211, BL-2627). Without
  `--oauth2-client` there is no provider (`null`) and no decorator is added. `--oauth2-allow-http`'s warning is
  `OAuth2Composition.WriteLooseningWarnings`. `https`, `imaps`, `ldaps`, `pop3s`, `smtps` and `wss` are
  `ProtocolServerRegistration.ImplicitTls` entries, an `ImplicitTlsSchemeServer` over the server an
  earlier entry built (`ComposedProtocolServices.ComposedServerFor`). A new protocol server is one
  entry there, and in the same change gets its `--aihelp` facts in `Surl.Cli` (root `CLAUDE.md`,
  "`surl --aihelp`"). The overload `ComposeProtocolServers(registrations, services)` builds any list.
- OpenID Connect options (ADR-0211 decisions 4 and 8, BL-2637): `OAuth2Composition.ReadStartInputs` runs in `ComposeAuthentication` (via `ReadLastStartFiles`, before the lock) and reads `--oauth2-signing-key` through `ReadStartFile` (unreadable `(37) Could not read OAuth 2.0 signing key file <file>`; not a PKCS#8, RSA or EC key, an RSA key under 2048 bits or a curve other than P-256, `(58) OAuth 2.0 signing key file <file>: <reason>`, never the text) and refuses an `--oauth2-user` naming no account of `AccountNames` `(2)` (an account made later by `--seed` is not seen); the key rides on `ComposedAuthentication.OAuth2SigningKey`. `OAuth2Composition.Compose(commandLine, timeProvider, signingKey, accounts)` makes the provider when any client is given: with only client credentials options it is the client credentials endpoint as before; once any OpenID Connect option is given it also builds the `OAuth2CodeBook`, an `OAuth2JwtIssuer` (ID tokens always; access tokens only with `--oauth2-token-format jwt`), an `OAuth2RefreshTokenBook` of `--oauth2-refresh-lifetime` and the `OAuth2AuthorizationEndpoint` over `AccountBookOAuth2UserDirectory`, the `http` view of the account book, so an `--oauth2-user` logs in with the password its account has everywhere; it also builds one `OAuth2DeviceCodeBook` (on the same clock and the same `IProviderRandom`, so `--oauth2-seed` repeats user codes) and the `OAuth2DeviceAuthorizationEndpoint` over the client book (BL-2830): the book goes to the token endpoint's `devices:` and the endpoint to `OpenIdProvider`'s `device:`, so the provider claims `/oauth2/device`, discovery names `device_authorization_endpoint`, and the `oauth2` store gains `list_device_codes`, `approve_device` and `deny_device`. With only client credentials options none of that is composed. `--oauth2-seed` makes the `SeededProviderRandom` every book and the made key draw from. `WriteLooseningWarnings` also writes the `--oauth2-allow-plain-pkce` and `--oauth2-seed` warnings. Not done: ADR-0211's refusal of a wildcard listener with no issuer, since the issuer is the local endpoint a request arrived on, which is never a wildcard. Tests: `OAuth2OpenIdCompositionTests`, `SurlServerCompositionTests.OAuth2.cs`.
- `--webdav` (ADR-0213 decision 3, BL-2653): `WebDavComposition.Compose` makes one `PropfindAnswerer` over the shared content
  store when the option is given (`null` otherwise), set on `ComposedProtocolServices.WebDav`; the `http` registration (so `https` too)
  hands it to `HttpProtocolServer.WebDav` and `ComposeHttp3ProtocolServer` to `Http3ProtocolServer.WebDav`, so all three HTTP versions
  answer WebDAV methods with the option and none do without it (`501` for `PROPFIND`, as before). `WebDavComposition.WriteLooseningWarning`
  writes `surl: warning: --webdav lists folders to PROPFIND although --list-directories is not given` from info up when
  `--list-directories` is absent. BL-2857: `WebDavComposition.ComposeState` makes the instance's one `WebDavState` (the `webdav`
  identifier source, so `--random-seed` repeats lock tokens) before the services, set on `ComposedProtocolServices.WebDavState`; the
  `PropfindAnswerer`, `HttpProtocolServer.WebDavState` (so HTTP/1.x and HTTP/2), `Http3ProtocolServer.WebDavState` (`ComposeServing`
  passes it) and the `webdav` store (`RegisterWebDavState`) all hold that one object, so a lock over one listener guards a `PUT`
  over another and a reset of the store frees it; two instances share nothing. Tests: `WebDavCompositionTests`,
  `WebDavSharedStateCompositionTests`, `SurlServerCompositionTests.WebDav.cs`, `SurlServerCompositionTests.WebDavLocks.cs`.
- `--named-pipe` (ADR-0217 decisions 3, 4, 5 and 7, BL-2694 and BL-2839): the composition adds no code of its own for it. The listener factory binds `ListenUrl.NamedPipe` (`Surl.Networking`), `FormatBindFailure` words its 45 refusals (`.BindFailures.cs`: Windows only, the pipe exists already, name not valid), and the status line and the bound listen URL keep the listen URL's own host and port, so the pipe is named by `over npipe:////./pipe/<name>` (`ListenerStatusLine`). Tests: `ComposedServingNamedPipeTests` (fake listener factory), `FormatBindFailure_NamedPipe_*` in `SurlServerCompositionTests.Start.cs`.
- `--vm-socket` (ADR-0218 decisions 3, 5, 6 and 8, BL-2847): the listener factory binds `ListenUrl.VmSocket` (`Surl.Networking`), `FormatBindFailure` words its
  45 refusals (`.BindFailures.cs`), and `VmSocketComposition.WriteLooseningWarning` writes `surl: warning: --vm-socket <endpoint> accepts connections from every partition`
  from info up for the `any` forms, after the WebDAV one. The composition never touches the registry (`VmSocketNeverTouchesTheRegistryTests`). Tests: `VmSocketCompositionTests`, `VmSocketBindFailureTests`.
- `--sse` (ADR-0220 decision 11, BL-2718): `ServerSentEventComposition.Compose` runs in `ComposeUnderTheLockAsync`, reads each file
  through `ReadStartFile` (unreadable `(37) Could not read event stream file <file>`; a file `ServerSentEventFile.Parse` refuses
  `(2) option --sse: <file>: <reason>`) and adds a finite stream to one `ServerSentEventStreams`, set on
  `ComposedProtocolServices.EventStreams`, which the `http` registration (so `https` too) hands to `HttpProtocolServer.EventStreams`
  and `ComposeHttp3ProtocolServer` to `Http3ProtocolServer.EventStreams`. An instance that serves an `http` or `https` listen URL
  always holds one `ServerSentEventStreams` (empty without `--sse`, so every answer is as before), and `ComposeStores` registers
  `ServerSentEventStoreRegistration.For(streams, events)` as the `sse` store (BL-2719, ADR-0220 decisions 7 and 8; `new StoreName("sse")`, no
  `StoreKind` member): `add_stream`, `add_event` and `end_stream` (seed), `list_streams` (list), `read_connections` (read), reset
  (streams without `keep_on_reset` removed, kept ones back to their start items and not ended, readers finished, connections dropped),
  snapshot and restore. Change names are snake_case: `seeded`, `event_added`, `ended`, `reset`, `restored` (the store) and `connected`,
  `resumed`, `restarted`, `event_sent` (the HTTP answerer, with the exchange id). Tests: `SurlServerCompositionTests.EventStreams.cs`,
  and `ServerSentEventStoreOperationsTests` in `Surl.Composition.Stores.UnitTests`.
- `--mqtt-hold-subscription` (ADR-0014 Amendment 1, BL-1721): the start sets
  `ComposedProtocolServices.MqttHoldSubscriptionCount` to `SurlCommandLine.MqttHoldSubscriptionCount`, which the
  one `MqttProtocolServer` for `mqtt` and `mqtts` is built with; `null`, the default, holds no subscription. Tests:
  `SurlServerCompositionTests.MqttHoldSubscription.cs`.
- Per-scheme accounts (ADR-0102 decision 4.3 and its 2026-11-06 amendment, BL-881): every
  registration with a login builds its server with `ComposedProtocolServices.AuthenticationPolicyFor(<its
  plain scheme>)`, which the start sets to `SchemeAuthenticationPolicies.For` (carried on
  `ComposedAuthentication.SchemePolicies`): one cached policy per scheme over
  `AuthenticationSettings.ForScheme`, so an account whose `protocols=` leaves a scheme out is refused
  there as no such account. Unset, as for listing schemes, every server gets the one policy. The SSH
  server is two entries, `scp` and `sftp`, each a `SingleSchemeServer`; the LDAP server is loaded
  with `For("ldap")`, the HTTP/3 server composed with `For("https")`, the S3 server with
  `AuthenticationPolicyFor("s3")` (`ExtendedProtocolServerServices` forwards both members).
- The HTTP and HTTPS proxies (ADR-0088 Amendment 6, BL-1003): `ComposeAsync` appends `SurlCommandLine.ProxyListenUrls`
  to the listen URLs, and `ProxyComposition.RouteProxyListeners` wraps each server answering `http` or `https` in a
  `ProxyRoutingProtocolServer`, which serves a listen URL with `IsProxy` by one `HttpProxyProtocolServer` and any other by
  the wrapped server. For the exchange log the router returns the proxy server's redactor on every listen URL it
  routes, origin ones included, since `ExchangeRedactionContext` does not say which kind it is (ADR-0182 Amendment 8;
  `ProxyRedactionCompositionTests`). The proxy reaches origins through `ComposedProtocolServices.OriginConnector` (a `SocketOriginConnector`
  over `ProxyComposition.ComposeAllowedOriginRule`, or `SurlServerCompositionSeams.CreateOriginConnector`), opens outbound UDP flows through `ComposedProtocolServices.UdpOriginConnector`
  (a `SocketUdpOriginConnector` over that same rule object, so it also refuses the instance's own end points; ADR-0216, BL-2686; `null`
  in the two scheme-only compositions), and judges
  `Proxy-Authorization` by `ComposedProtocolServices.ProxyAuthenticationPolicy`
  (`AuthenticationComposition.ComposeProxyPolicy`, over `-U` and `--proxy-user-file` alone, with
  `AuthenticationSettings.RequiresLoginWithoutAccounts` set, so an empty `--proxy-user-file` or the removal of the last
  proxy account never lets in a client that had to name one: without `--allow-anonymous` a `GET` without credentials is
  then challenged as a `CONNECT` is, and `ComposedControlTarget` warns on that removal (ADR-0132 amendment 4, BL-1851;
  `ProxyCompositionTests`, `ComposedControlTargetAccountRemovalTests`); with neither option, a
  `NoAccountProxyAuthenticationPolicy`, which asks for no login but has an `AuthenticationPolicy` with no accounts and
  `AllowAnonymous` judge each SOCKS5 GSS-API login, so any principal the keytab's keys accept stands, the login is
  published and `refuse-login` applies, ADR-0165 decisions 7 to 9, BL-1826; `NoAccountProxyAuthenticationPolicyTests`);
  `--proxy-allow-origin '*'` warns.
  The rule refuses each proxy's and SOCKS listener's own end point, one on port 0 included: the start's one
  `BoundProxyEndPoints`, which `ListenerStartReporter.ListenUrlBound` fills as each such listener binds, is read by the
  rule on every check (ADR-0088 Amendment 11). Tests: `ProxyCompositionTests`, `BoundProxyEndPointsTests`.
- SOCKS (ADR-0121 decision 5, BL-560): one `ProtocolServerRegistrations.Original` entry for `socks4`, `socks4a`,
  `socks5` and `socks5h`, a `SocksProtocolServer` over the same `ComposedProtocolServices.OriginConnector` and
  `ProxyAuthenticationPolicy` as the HTTP proxy (so `-U`, `--proxy-user-file` and `--proxy-allow-origin` apply).
  A SOCKS listen URL, positional or from `--proxy`, is listened on like any other, and
  `ProxyComposition.ComposeAllowedOriginRule` refuses its own end point too. The unserved services and the
  long `ComposeProtocolServers` overload give it an `InMemoryOriginConnector`, since nothing is served through them.
- SSH TCP forwarding (ADR-0051 Amendment 3, BL-2665): `TcpForwardingComposition.Compose` turns `--allow-tcp-forwarding` and
  each `--tcp-forwarding-destination` into an `SshTcpForwarding` (an `SshForwardingRule` and its own `IOriginConnector`, made
  by the same `SurlServerCompositionSeams.CreateOriginConnector` seam or a `SocketOriginConnector`, over an `AllowedOriginRule`
  of loopback widened by every listed range, or every address for `*`; a listed name widens nothing), set on
  `ComposedProtocolServices.SshTcpForwarding`, which the `scp` and `sftp` registrations hand to `SshProtocolServer`; `null`
  without the switch. Unlike the proxy's rule it never refuses a listener's own end point. `WriteLooseningWarnings` writes one
  warning for the switch and one per destination from info up, after the `--proxy-allow-origin` one. Tests: `TcpForwardingCompositionTests`.
- PROXY protocol (ADR-0239 decision 1, BL-3098): `ProxyProtocolComposition` sets the protocol engine's
  `ReadsProxyProtocolHeader` from `--haproxy-protocol` and writes its warning from info up, after the `--proxy-allow-origin` one.
  The control listener's engine never reads a header. Tests: `ProxyProtocolCompositionTests`.
- `SurlServerCompositionSeams.AdditionalProtocolServers` (`AdditionalProtocolServer`: a registration
  and its already-parsed `ListenUrl`s) are composed after the extended servers and served on their
  listen URLs after the command line's: how `Surl.Api` serves a test's own server (BL-813).
- `SurlServerCompositionSeams.AdditionalStores` (`AdditionalStore(StoreName Name, Func<IAdditionalStoreServices, ISurlStore> Create)` (in `Surl.Composition.Stores`; `ComposedProtocolServices` implements `IAdditionalStoreServices`),
  ADR-0200 decision 4, BL-2475): after the built-ins load, `ComposeUnderTheLockAsync` creates each in list order (before any
  additional protocol server, so its `Create` can call `GetStore<T>()`), adds it with `StoreRegistry.Add`; they are loaded by the one registry walk that runs after the servers are composed and the
  AMQP 0-9-1 exchanges registered (BL-2527), so a store depending on `exchanges` loads after them. A store whose load throws an
  `IOException` or `UnauthorizedAccessException` is `(37) Could not read <store folder>: <reason>`. A built-in name (`served_content` included), a name given twice, a folder that is not a store name or is a built-in's (`StoreFolderNames`, BL-2526), a dependency no store registers (`served_content` included), or a store made with another name than
  declared is `(2)` with `StoreRegistrationException`'s text and binds nothing. `ComposedStores` takes them last, in
  `StoreOrdering.DeriveResetOrder`'s order, so a store with no dependency follows every built-in. Whether a store on disk refuses
  reset, snapshot and restore is the store's own. Tests: `SurlServerCompositionTests.AdditionalStores.cs`.
- `--http3` (ADR-0082 decision 6, BL-384): `ServerTlsComposition.QuicCertificate` is the served
  certificate as a `QuicServerCertificate` (DER chain and private key), and the start adds an
  `Http3ProtocolServer` for `https` after server TLS, beside the HTTP server's `https`
  registration, so the serving engine binds TCP and UDP on one port; the HTTP server then adds
  `Alt-Svc`. `ListenerStartReporter` counts such a pair as its connection listener alone (one
  status line) and `ComposedServing` writes `* Serving HTTP/3 over QUIC on UDP port <port>` from
  verbose up. With `--cacert` it gives the HTTP/3 server a `QuicClientCertificateTrust` over the
  same anchors, so every QUIC handshake requires a client certificate as TCP does (BL-741,
  ADR-0082 Amendment 5).
- `ExtendedProtocolServers.Compose` builds the extended servers (`Surl.Extended.Protocol.*`: today
  the AMQP 1.0 container for `amqp1` and `amqp1s` (BL-514) - one `Amqp1Container` over the one
  `MessageBus`, `AuthenticationPolicyFor("amqp1")`, an `Amqp1ContainerOptions` of `IdleTimeout` and an
  `Amqp1SecurityNegotiationOptions` of the policy's `AllowAnonymous` and `IsTlsUpgradeAvailable`, and
  `IdentifiersForServer("amqp1")`, which its `container-id` is drawn from (BL-2036);
  `amqp1s` is in `TlsSchemes` as `mqtts` is, and `amqp1` is one of `ServerTlsComposition`'s
  upgradable schemes for its TLS header (ADR-0107 decisions 1 and 7) -
  the DNS server for `dns` (BL-1032), two entries - `DnsUdpProtocolServer` and `DnsTcpProtocolServer` -
  so the engine binds UDP and TCP on one port, both over the one `DnsZoneSet` (`GetStore<DnsZoneSet>()`) and
  `AllowsZoneTransfer` (`--allow-zone-transfer`, ADR-0092 decision 4),
  the gRPC server for `grpc` and `grpcs`, BL-1093 (one registration over `AuthenticationPolicyFor("grpc")`, stateless; `grpcs` is TLS from the first byte through `TlsSchemes`, ALPN `h2`),
  the Kafka broker for `kafka` and `kafkas`, BL-973 (one registration claiming both schemes; `kafkas` is TLS from the first byte through `TlsSchemes`, ADR-0105 decision 7; every answerer over the one `MessageBus` the MQTT server shares, the policy `AuthenticationPolicyFor("kafka")`, Produce and InitProducerId over one `KafkaProducerStates`, Fetch in the codec `--kafka-fetch-compression` names, BL-974, uncompressed by default), the AMQP 0-9-1 broker for `amqp` and `amqps`, BL-507 (one registration claiming both schemes over the one `MessageBus` the MQTT server shares, `AuthenticationPolicyFor("amqp")`, `--idle-timeout` and the policy's `AllowAnonymous` as `OffersAnonymous`; `amqps` is TLS through `TlsSchemes`), the NATS server for `nats` and `natss`, BL-528, the STOMP broker for `stomp` and `stomps` over the one `MessageBus` (`stomps` is TLS through `TlsSchemes`, BL-533), the Google Cloud Storage server for `gs`, BL-1026 (one registration over the shared content store, object metadata index and `AuthenticationPolicyFor("gs")`; `gs` is TLS from the first byte through `TlsSchemes`, ADR-0110 decision 5, ALPN `http/1.1`, so no `ImplicitTls` entry is needed and a `gs` listen URL without `--cert` or `--self-signed` is `(58)`, except under TLS-SRP (ADR-0122 decision 5) or with `--gs-plaintext`), the OCI registry server for `oci`, BL-1028 (one registration over the shared content store and `AuthenticationPolicyFor("oci")`; `oci` is TLS from the first byte through `TlsSchemes`, ADR-0115 decision 6, ALPN `http/1.1`, so a `oci` listen URL without `--cert` or `--self-signed` is `(58)`, except under TLS-SRP, or unless `--oci-plaintext` (BL-971) marks it plain through `OciPlaintextComposition.MarkOciListenUrlsPlain`, as `--s3-plaintext` does for `s3`; `--az-plaintext` (BL-1025) does the same for `az` through `AzPlaintextComposition.MarkAzListenUrlsPlain`, and `--gs-plaintext` (BL-1027) for `gs` through `GsPlaintextComposition.MarkGsListenUrlsPlain`), the S3 server for `s3`, BL-421, and the Socket.IO server for `socketio` and `socketios`, BL-455, one server over one `SocketIoSessions`; `socketios` is TLS through `TlsSchemes`) from
  `ExtendedProtocolServers.Registrations`, the same
  `ProtocolServerRegistration` record, each joining with one entry; its `ExtendedProtocolServerServices`
  wraps the start's `ComposedProtocolServices` (the S3 server reads its content store, policy, object
  metadata index and clock); `s3` is TLS from the first byte through `TlsSchemes` (ADR-0108 decision 5),
  so it needs no `ImplicitTls` entry; under `--s3-plaintext` `S3PlaintextComposition.MarkS3ListenUrlsPlain` sets
  each `s3` listen URL's `ListenUrl.IsImplicitTls` to `false` at the start of `ComposeAsync`, and
  `ServerTlsComposition` reads that per-listen-URL answer, so a plain `s3` needs no certificate (ADR-0108 Amendment 5). The NATS server is built over the one `MessageBus` the MQTT
  server shares, `AuthenticationPolicyFor("nats")`, and a `NatsServerOptions` of
  `ComposedProtocolServices.IdleTimeout` (the start sets it to `ComposeConnectionLimits`' idle timeout)
  and the policy's `AllowAnonymous`. `natss` starts in plain text and upgrades (ADR-0113 decision 6),
  so it is not in `TlsSchemes`; `ServerTlsComposition` lists it as requiring a certificate, so a
  `natss` listen URL without `--cert` or `--self-signed` is refused `(58)` like an implicit-TLS one, and like one
  is not refused under TLS-SRP (ADR-0122 decision 5); `ComposeUnservedExtendedServices` wraps
  `ComposeUnservedProtocolServices` for listing schemes. `ExtendedProtocolServers.AreTurnedOn` reads `SURL_EXTENSIONS`
  through an `IEnvironmentVariableReader` (`ProcessEnvironmentVariableReader` in `surl`); `0`
  turns them off (ADR-0083 decisions 6 to 8). `SurlServerComposition.ComposeExtendedProtocolServers`
  never calls the composer while they are off.
- The MQTT 5.0 broker (ADR-0093 decision 2, BL-1903, BL-1911): two `Mqtt5Broker`s over the instance's one
  `ComposedProtocolServices.Mqtt5BrokerState`, so connected clients, sessions and Wills are shared - one for `mqtt5` and
  `mqtt5s` with `AuthenticationPolicyFor("mqtt5")`, and one behind the `Mqtt5WebSocketServer` for `mqtt5+ws` with
  `AuthenticationPolicyFor("mqtt5+ws")`, so an account's `protocols=` admits `mqtt5+ws` only by that name and
  `mqtt5` does not admit it (ADR-0102 decision 4.3, amendment of 2026-11-27). Each broker gets its policy as both its
  password policy and its SASL policy, so a `CONNECT` with Authentication Method `SCRAM-SHA-256` or `SCRAM-SHA-1` logs
  in when `--auth` names it; without `--auth` SCRAM is not accepted and every method is `0x8C`. Only the `mqtt5` broker
  is a registered server, so the sessions store resets the shared state once. Tests:
  `Mqtt5EnhancedAuthenticationCompositionTests`, `Mqtt5WebSocketAccountSchemeCompositionTests`.
- `mcp+stdio:` (ADR-0111 decision 5, BL-979): `ExtendedProtocolServers.Registrations` has an entry for the scheme whose
  `McpStdioListenUrlServer` only claims it, so the parser accepts it (the listen URL has an empty host and port 0;
  `ListenUrlParser` reads it apart). It is never served through the engine: the host calls `McpStdioComposition.IsAsked`,
  `FindRefusal` (another or proxy listen URL beside it, `--trace`/`--trace-ascii`/`--log-file` to `-`, `--fault` or `--control` (BL-1191, ADR-0162), each `FailedInit`)
  and `ServeAsync`, which serves `McpStdioSession` over the content store on the streams it is given, writing the
  `Listening on mcp+stdio:` line (info up) to the log only. `ServeAsync` also takes an optional `ISurlEventPublisher` (ADR-0162 amendment 1, BL-2538): given one, the session is one exchange published as a connection is (started, bytes through `EventPublishingExchangeLog` over an `ExchangeLoggingStream`, the tools' store changes carrying the exchange ID, ended); `surl` gives none (tests: `McpStdioExchangeEventsTests`). The session's message limit is `--max-message`, with 0
  (no limit) and anything over `int.MaxValue` given as `int.MaxValue` (BL-2155). `SURL_EXTENSIONS=0` leaves the scheme
  unregistered. With `--directory`, `ServeAsync` probes the directory (37), takes its `.surl/lock` (124, 23) and holds it until the session ends, however it ends (ADR-0031 decisions 3, 4 and 7, BL-3218; optional `canOpenDataDirectory` and `takeDataDirectoryLock` seams, the disk's by default; `McpStdioDirectoryLockTests`), then loads the owner and link records into its content store through
  `LoadContentRecordsAsync`, the call the other modes make (BL-3206): a file that cannot be loaded is returned as the
  `(37)` `SurlStartFailure` with nothing served or logged. Its tools rename and delete nothing. Tests:
  `McpStdioContentRecordsTests`.
- DNS over HTTPS (ADR-0092 Amendment 4, BL-1018): `--dns-transport https` expands a `dns` listen URL to a connection-only one with `IsImplicitTls` and `IsDnsOverHttps` on 443; the `dns` connection registration is a `DnsConnectionRoutingProtocolServer` sending it to `Http2ConnectionServer` (ALPN `h2`) or `Http1ConnectionServer`, both over a `DnsOverHttpsHandler`, and every other listen URL to `DnsTcpProtocolServer`. Refused beside `tcp` or `tls` on one explicit port (2); needs `--cert` or `--self-signed` (58), except under TLS-SRP. On HTTP/2 the router reads the connection preface within what the first head clock has left (`ExchangeContext.GetFirstHeadTimeLeft`, ADR-0006 Amendment 6, BL-2251): past it the connection closes with no bytes and an exchange log note; the clock ends with the preface, and a time left longer than a timer can wait is none. On HTTP/1.1 the head clock is `Surl.HttpMessage`'s. Tests: `DnsConnectionRoutingProtocolServerTests` (`.FirstHeadClock.cs`, over `ManualTimeProvider`).
- Oblivious DoH (ADR-0222, BL-2734): `ObliviousDohComposition.ReadKey` reads `--odoh-key` through `ReadStartFile` in `ReadLastStartFiles` before the lock (unreadable `(37) Could not read Oblivious DoH key file <file>`; not 64 hexadecimal digits `(37) Oblivious DoH key file <file> must hold one private key as 64 hexadecimal digits`, never the content) onto `ComposedAuthentication.ObliviousDohPrivateKey`. `ComposeTarget` makes the one `ObliviousDohTarget` of the instance (key from the file, else from `--odoh-seed`'s `SeededObliviousDohRandom`, else the cryptographic source) and `ComposeProxy` the `ObliviousDohProxy` over `IOriginTlsConnector` (a `SocketOriginTlsConnector` under the same `AllowedOriginRule` as `OriginConnector`, so loopback unless `--proxy-allow-origin`, or `SurlServerCompositionSeams.CreateOriginTlsConnector`), both set on `ComposedProtocolServices` and handed by the `dns` connection registration to `DnsConnectionRoutingProtocolServer`, which gives them to its `DnsOverHttpsHandler` (DoH listeners only). `WriteLooseningWarnings` writes the `--odoh-seed` and `--odoh-proxy-insecure` warnings from info up. Tests: `SurlServerCompositionTests.ObliviousDoh.cs`.
- Syslog (ADR-0232, BL-3026): `ExtendedProtocolServers` registers `SyslogDatagramProtocolServer` for `syslog` and
  `SyslogConnectionProtocolServer` for `syslog` and `syslogs` (`MakesLogin` false), each over the one `MessageBus`.
  `SyslogTransportComposition.ExpandSyslogListenUrls` sets each `syslog` listen URL's `OnlyTransport` from
  `--syslog-transport`, and its `FindRefusal`, asked after the certificate (58) and host key checks, refuses (2) a
  `syslog` listen URL without `--allow-anonymous` and a `syslogs` one without it or `--cacert`.
- Memcached (ADR-0234, BL-3047): `ExtendedProtocolServers` registers one `MemcachedServer` for `memcached` and
  `memcacheds` over the one `MemcachedItems`, with the scheme's authentication policy and a second one for the login
  under the key `auth` (anonymous use off, plain-text logins allowed, no fault plan). The `memcached` store is
  registered after the Redis keyspace when either scheme is served.
- DNS over QUIC (ADR-0092 decision 5, BL-1019): `--dns-transport quic` expands a `dns` listen URL to a datagram-only one with `IsImplicitTls` on 853 (`DnsTransportComposition`; refused beside `udp` on one explicit port and on port 53, exit 2); the `dns` datagram registration is a `DnsDatagramRoutingProtocolServer` sending that listen URL to a `DnsOverQuicProtocolServer` (built on its first flow from `QuicCertificate`) and every other to `DnsUdpProtocolServer`. It needs `--cert` or `--self-signed` (58), under TLS-SRP too (ADR-0122 Amendment 5). The router is an `IGracefulCutDatagramProtocolServer` that closes a cut flow gracefully only on that listen URL, so a `close=graceful` drop closes a DNS over QUIC connection with `CONNECTION_CLOSE` `NO_ERROR` and only silences a plain UDP flow, whose event says `Reset` (ADR-0188 amendment 6, BL-1815; `SurlServerCompositionTests.DnsGracefulCut.cs`).
- `ComposeRegisteredSchemes` and `ComposeExtendedSchemes` list the registered schemes, built over
  `ComposeUnservedProtocolServers` with a policy of no accounts and no HTTP method
  (`ComposePolicyWithoutAccounts`), since nothing is served through them: `--version`'s
  `Protocols:` and `Extended:` lines and the `--aihelp` completeness tests read them.
- `ComposeContentFileSystem` and `ComposeContentStore` build the one content store
  (`DiskContentFileSystem` with `--directory`, a new `InMemoryContentFileSystem` without it,
  ADR-0031); `ComposeConnectionLimits` the serving engine's limits (ADR-0006).
- `--allow-peer-links` (ADR-0242, BL-3117): `MapExposureOptions` sets the store's `AllowPeerLinks`, the start gives the
  store the instance's `TimeProvider` as `LinkClock`, and `WritePeerLinksWarning` writes `PeerLinksWarning` from the info
  level up, both for listeners (`ComposedServing`) and for `mcp+stdio:` (`McpStdioComposition`).
- BL-2473, BL-2512, BL-2527: loading is two walks of the start's `StoreRegistry`, and `StoreLoadWalk` names no store: it
  calls only each store's `LoadAsync`, in `StoreOrdering.DeriveLoadOrder`'s order, stopping at the first failure
  (`StoreRegistrationException` is `(2)`, `StoreLoadException` `(37)`, a `MailRouteException` `(2)`). The first walk is
  `LoadServiceStateAsync`, after the data-directory lock: it registers the five stores it loads as `LoadedServiceStore<T>`s
  (bus; mail after bus; directory after mail; content after directory; zones after content) and returns a `ServiceState`,
  the registry plus the one `ObjectMetadataIndex` of the served root. Each `LoadedServiceStore`'s load calls its registration's
  own load over the store's `IStoreFolder` (`<data directory>/.surl/<bus|mail|ldap|objects|dns>`):
  `MessageBusStoreRegistration.LoadAsync`, `MailStoreRegistration.LoadAsync`, `LdapDirectoryStoreRegistration.LoadAsync`,
  `ContentStoreRegistration.LoadAsync` (the object metadata index) and `DnsZoneStoreRegistration.ForFolder`'s `LoadAsync`.
  The loaded stores are the one `MessageBus` (one message bounded by `--max-filesize`), which the MQTT server for `mqtt` and
  `mqtts` keeps its retained messages on (BL-635), the one mail store, the LDAP server over its directory, the object metadata
  index (kept in `<path>/.surl/objects/index` with `--directory`) and the DNS zones (`<path>/.surl/dns/*.zone` with
  `--directory`, none without it). The mail store and the bus load over a `ContentFileSystemStoreFolder`'s own file system and
  path (its internal `FileSystem` and `RootPath`), so they keep saving to `--directory` after the start, and read nothing when
  the folder is not durable; any other `IStoreFolder` is copied into memory first. The first load that fails returns its
  `(37)` message, which the host writes after `surl: `. `ComposedProtocolServices.GetStore<T>()` reads the same registry
  (`Stores`).
- Owners on disk (ADR-0241 decision 2, BL-3131): after the first walk, `ContentStoreRegistration.LoadOwnersAsync` has the
  content store load `<path>/.surl/owners` and keep it from then on, with `--directory` only; a file it cannot load is
  `(37) Could not read <file>: <reason>`. Tests: `OwnerPersistenceCompositionTests`.
- Peer links on disk (ADR-0242 decision 9, BL-3187): `ContentStoreRegistration.LoadLinksAsync` does the same for
  `<path>/.surl/links`, right after the owners. Tests: `LinkPersistenceCompositionTests`.
- AMQP 0-9-1 exchanges on disk (BL-966, BL-2527): the exchanges exist only once the servers are composed, so they load in the
  second walk, not the first. `RegisterAmqp0Exchanges` registers a `LoadedServiceStore` named `exchanges` (loading after
  `zones`) after the servers are composed, and the one walk `ComposeUnderTheLockAsync` runs before any listener binds loads it
  together with the additional stores, so a store depending on `exchanges` loads after it. Its load calls
  `LoadAmqp0ExchangesAsync`, which with `--directory` hands each `Amqp0Broker` an `Amqp0ExchangeFiles` over `<path>/.surl`
  (`.surl/amqp0/exchanges`); a malformed file is `(37) Could not read <file>: <reason>`. Without `--directory` nothing is
  loaded. Tests: `SurlServerCompositionTests.Amqp0Exchanges.cs`.

- One event stream and one fault plan per start (ADR-0124 decisions 1 and 4, BL-803):
  `ComposeAsync` creates a `SurlEventStream` and, through `FaultPlanComposition.Compose`, a
  `FaultPlan` holding `SurlCommandLine.Faults` in order (`f1`, `f2` ...), never static, carried as
  the internal `EventStreamAndFaultPlan`. Both go to the content store (`ComposeContentStore`'s
  four-argument overload), the message bus, the mail store and the object metadata index
  (`LoadServiceStateAsync`), the policy (`AuthenticationComposition.Compose`'s `events`/`faults`),
  `ComposedProtocolServices.Events`/`Faults` and so `ExtendedProtocolServerServices`, and the
  `ServingEngine`, which hands them to every server through `ExchangeContext`.
  `ComposedServing.Events` (subscribe there) and `ComposedServing.Faults` expose them to the host.
  `ComposeUnservedProtocolServices` keeps the null objects (`DiscardingSurlEventPublisher`,
  `EmptyFaultPlan`). With any rule, `ServeAsync` writes `FaultPlanComposition.WriteWarning`'s
  `surl: warning: --fault: <n> fault rule(s) make this server misbehave on purpose` once, from info
  up, right after the other loosening warnings.

- The control endpoint's target (ADR-0124 decision 7, BL-1022): the internal `ComposedControlTarget` is
  `Surl.Control`'s `IControlTarget` over a start's `Events`, `Faults` and `Stores`, and `ComposedSnapshot` is its
  `IControlSnapshot`. `AddFault` reads one item as `--fault` does (a bad item `BadRequest` with the reader's text, a
  full plan `Conflict`); `ListFaults` writes each rule back in that grammar through `FaultItemText`. Seeding mail
  refuses an invalid address `BadRequest`, no such account or a recipient outside the mail domains `NotFound`, a
  failed delivery `Conflict`; a file path a request may not name is `BadRequest`; a bus refusal maps by
  `RefusalKindOf`; a store on disk refused reset, snapshot or restore is `Conflict`, as is a named store the
  instance or the snapshot does not hold (BL-2287). `ReadEventsAsync` reads its own
  subscription, bytes included, and ends without throwing when cancelled. A removal that leaves no account writes
  `surl: warning: no local account left; the server still asks for a login wherever it did` to the log, with or
  without `--user-ldap`; one that leaves an account writes nothing. `ComposedStores.HasAccounts` `false` means no
  account is held: removing the last one does not open the server (ADR-0132 amendment 5, BL-1865).
  Tests: `ComposedControlTargetTests`, `ComposedControlTargetAccountRemovalTests`, `FaultItemTextTests`.
- Serving the control endpoint (ADR-0124 decision 7, BL-977): with `--control`, `ControlComposition.ReadToken` has read
  the token (`ComposedAuthentication.ControlToken`), and `ComposedServing.ServeAsync` first binds the control listener
  through the same `IListenerFactory`, on its own `ServingEngine` over a `ControlProtocolServer` (a `ControlEndpoint`
  over `ComposedControlTarget`): at most `ControlComposition.MaxConnections` (8) connections of its own, outside
  `--max-connections`, no fault plan, nothing published or logged. Its bound URL is `ControlListenUrl`; the start-up
  warnings then follow, with `ControlComposition.WriteWarning` after the `--fault` one, and
  `Control endpoint listening on <bound URL>` is written after the `Listening on` lines (info up). A bind failure
  ends the start with its exit code (45) before any other line; a stop before it binds ends `Ok` with no line. The
  control engine stops with the instance. Tests: `SurlServerCompositionTests.Control.cs`.

- Identifier sources per instance (ADR-0124 decision 6, BL-997): `ComposedServing` builds a
  `SeededIdentifierRandom` from `SurlCommandLine.RandomSeed` when present (none otherwise) and hands the
  `ServingEngine` `IdentifiersForExchange`, which stamps `ExchangeContext.Identifiers` with
  `ForExchange(exchangeId)` (the cryptographic source unseeded). `IdentifiersForServer(name)` is the
  server-life source for per-server fixes (BL-850); no static state, so instances never share one.
  BL-1001: the start also sets `ComposedProtocolServices.IdentifiersForServer` (the same derivation), which the
  Kafka `KafkaMetadataAnswerer` (`ComposeKafkaMetadataAnswerer`, name `kafka`) and the `NatsServer` (name `nats`) draw
  their cluster ID and `server_id` from, so a seeded instance repeats them. The `Amqp1Container` (name `amqp1`)
  draws its `container-id` the same way (BL-2036). BL-2537: the RTSP session id and the Socket.IO namespace `sid` are drawn from each exchange's identifiers in their own libraries, and `MessageBusStoreRegistration` stamps its load's in-memory copy from the start's `TimeProvider`; the Engine.IO `sid`, SignalR token and POP3 banner stay cryptographic (ADR-0124 amendment 2026-12-10). Tests: `ServerLifeIdentifiersCompositionTests`.

- CoAP access rules (ADR-0097 decision 6, ADR-0149 amendment 2, BL-1669):
  `ExtendedProtocolServers.CoapAccessRulesFor` counts `coap` private when
  `AuthenticationSettings.IsLoginRequiredToRead("coap")` is true on the `coap` policy: an account allowed there is
  held or has been held, or a `--user-ldap` directory serves `coap` or `coaps`. The rules ask it at each read, so an
  account added while the server runs counts at once (ADR-0132, BL-1683), and removing the last one leaves reads
  refused until a reset or restore returns the accounts to a state in which there never was one (ADR-0132
  amendment 5, BL-1863).
- `coaps` pre-shared keys (ADR-0170 and its amendment 1, BL-1688): `DeferredCoapsProtocolServer` builds the server at
  the first flow and always gives it the live account lookup, so the PSK suites are offered while no account exists
  (every identity then ends in `decrypt_error`) and an account added later logs in. Tests: `CoapsCompositionTests`.

The types are `public` because more than one host calls them, but they are not a supported
programming interface and may change in any release.

The ordered start lives here (ADR-0099 decision 2, BL-614); which project runs each step:

| Step | Run by |
| --- | --- |
| Parse the command line, answer help and version, read `SURL_EXTENSIONS` | the host (`Surl.Console`'s `CommandLineRunner`) |
| With `--control`: read the token file (37, 2), the last start file read before the data-directory lock. With or without `--control`, these are read after the lock, only when a listen URL needs TLS, each only when given: the server TLS files `--cacert`, `--cert` and `--key`, or under TLS-SRP `--srp-groups`, `--srp-verifiers`, `--cert` and `--key` | `SurlServerComposition.ComposeAsync` through `ControlComposition.ReadToken` |
| `--auth gssapi` without `--keytab` and the `--ssh-ciphers`/`--ssh-macs` refusal (2), the data directory probe (37), the content file system (`ContentWithoutDataDirectory` or a new `InMemoryContentFileSystem` without `--directory`), the first listen URL that requires a certificate and has none (58: with neither `--cert` nor `--self-signed`, one TLS from the first byte, `natss`, `webtransport`, `masque`, `coaps` with neither `--user` nor `--user-file`, or `xmpp` with neither `--allow-plaintext-auth` nor `--allow-anonymous`; under TLS-SRP only `webtransport`, `masque`, such a `coaps` one or DNS over QUIC) and the `scp`/`sftp` one without a host key (2), authentication, groups and host keys, the shares and buckets (2, 37) and the content store, the lock (124, 23), the service state (37), the protocol servers, server TLS (58, 2, 77, and 37 for an `--srp-groups` or `--srp-verifiers` file) | `SurlServerComposition.ComposeAsync`, from a `SurlCommandLine` and a `SurlServerCompositionSeams`, returning a `SurlServerStart`: a `SurlStartFailure` (exit code and lines after `surl: `; a start cancelled while loading the service state is `Ok` with no lines) or a `ComposedServing` |
| Open the log streams (`--log-file`, trace file) | the host, which disposes the `ComposedServing` on failure to release the lock |
| With `--control`: bind the control listener first (45, 6 before any other line), then the start-up warnings (the control one after the `--fault` one), the protocol listeners, and the control status line after the `Listening on` lines | `ComposedServing.ServeAsync` |
| Start-up warnings and notes, the status lines, the `ServingEngine`, the bound listen URLs, bind failures (45, 6) and `(125)` | `ComposedServing.ServeAsync`, given `SurlServingOutputs`; `ListenerStartReporter` calls `AllListenersBound` once with every bound `ListenUrl`, never after a bind failure; it returns a `SurlServingOutcome` |
| Write each `surl: ` line and return the exit code | the host |

Disposing a `ComposedServing` releases the TLS certificates and then the data-directory lock; a
start refused or failed after the lock was taken releases it before `ComposeAsync` returns or
throws. `FormatBindFailure` and `FormatMissingCertificate` format the `(45)`/`(6)` and `(58)`
texts.

The compositions that read and check what a host is given at start live here too (ADR-0099
decision 1, BL-613); each returns a refusal as a `SurlExitCode` and the text after `surl: `
rather than writing it, and the warning writers take the log `TextWriter` they write to:

- `AuthenticationComposition` - the accounts (`--user`, `--user-file`), `--authorized-keys`, the
  `--auth` methods and the `AuthenticationPolicy` (ADR-0032); `WriteLooseningWarnings`.
- `ReadableByOthersWarning` - `surl: warning: <file> is readable by other users and may hold
  passwords` (ADR-0101 decision 5, BL-684, BL-780), written by `ComposedServing` through
  `WriteForFilesThatMayHoldPasswords` for each `SurlCommandLine.ConfigFiles` file in the order read
  (never `-`, standard input) and then the `--user-file`, after the loosening, `--fault`,
  `--control`, share and topic `@everyone` and `--mail-catch-all` warnings and before the
  `--keytab` lines (`ComposedServing.WriteStartUpLines`), from
  info up, when the mode read through `SurlServerCompositionSeams.ReadStartFileUnixMode`
  (`ReadDiskMode` by default: `null` on Windows or when unreadable) grants group or other read.
- `MailboxComposition` - the mail domains and mailboxes (ADR-0102 decisions 1.1, 1.2, 1.4 and 5,
  BL-882): every `SurlCommandLine.Mailboxes` then each `MailboxFiles` record (read through
  `ReadStartFile` with `Surl.Cli`'s `MailboxFileReader`; unreadable `(37) Could not read mailbox
  file <file>`, malformed `(2) Mailbox file <file>, line <n>: ...`), each an `Account` named by its
  address and restricted to its `protocols=` (the mail schemes when absent), and the
  `MailDomainConfiguration` handed to `LoadServiceStateAsync`. It is composed
  before `AuthenticationComposition.Compose`, which adds its accounts after the `--user-file` ones
  and refuses one named like a `--user-file` account `(2)`; it rides on `ComposedAuthentication.Mailboxes`,
  and `WriteStartLines` writes the `-v` notes after the groups'. With no `MailDomains` it composes
  nothing and the start is as before. BL-994: the configuration also carries `MailAliases`,
  `MailCatchAlls` and each mailbox's `QuotaBytes`/`Folders`; `ComposeSharedFolders` adds the
  `--shared-folder`s after the groups are expanded (`@group` members become account names, `@everyone`
  is `(2)`); `WriteWarnings` writes the `--mail-catch-all` warning from info up; `DescribeRouteFailure`
  gives a `MailRouteException`'s `(2)` text, which the mail load's entry returns and the start maps to exit 2.
- `LdapAccountSourceComposition` - `--user-ldap` (ADR-0149 decisions 7 and 9, BL-673): `Compose` checks the URL's
  structure with `Surl.Authentication`'s `LdapDirectoryUrl` (`(2) --user-ldap: <what is wrong>`, never echoing the
  URL), `plaintext` against `--allow-plaintext-auth`, reads the `bind-password-file` (first line, 64 KiB; `(37)`, `(2)`)
  and the `ca-file` (`(77)`) through `ReadStartFile`, and builds the `LdapAccountSource` over
  `SurlServerCompositionSeams.LdapDirectoryConnector` or the internal `TlsClientLdapDirectoryConnector` (an adapter
  over `Surl.Networking`'s `TlsClientConnector`, tested over loopback sockets in fast tests). `AuthenticationComposition.Compose`
  sets it on `AuthenticationSettings.LdapAccountSource`; `DirectoryNoteSink` carries its per-login notes to the log once
  `ComposedServing` attaches it; `WriteWarning` and `WriteStartLine` write the `;plaintext` warning and the `Account source:`
  note. The directory is never contacted at start.
- `AccountGroupExpansion` (in `Surl.Composition.Stores`; `CommandLineAccountGroups` here maps the command line's `ConfiguredGroup` and `ConfiguredMember` to it) - every `--group` expanded to account names once the accounts are read
  (ADR-0102 decision 4.1), refusing `everyone` and `@everyone` (4.2), a member naming no account or
  group and a group that includes itself (ADR-0101 decision 5 row 18), each `(2)`; `Expand` turns a
  later option's member list into account names, and `WriteStartLines` writes each group's `-v`
  note after the other start lines. It rides on the start's `ComposedAuthentication`.
- `ContentShareComposition` - every `--share`, `--share-access` and `--bucket` composed into the one
  `ContentStore`'s shares and buckets (ADR-0102 decisions 2, 4 and 5, BL-988), after the groups:
  a `--share-access` member naming nothing `(2)`, then per share a name that is not one path segment
  or is `.surl` `(2) option --share: share <name> is not a valid folder name`, a path that does not
  open through `SurlServerCompositionSeams.CanOpenShareDirectory` (`DataDirectoryProbe.CanOpen` by
  default) `(37) Could not open directory <path> for share <name>`, and a path overlapping
  `--directory` or an earlier share, compared ignoring case, `(2) option --share: share <name> overlaps
  <other>`; then a bucket's name or content path `(2)`. Shares are read through
  `SurlServerCompositionSeams.ShareFileSystem` (a `DiskContentFileSystem` by default); `protocols=`
  gains each TLS twin (`WithTlsTwins`); groups expand to account names, `@everyone` stays its marker,
  and a member granted twice keeps the wider access. `ComposedServing` writes `WriteWarnings`' `@everyone`
  warning after the `--fault` one and `WriteStartLines`' `-v` notes after the mailboxes'.
  Bucket folders are checked at start by `PrepareBucketFolders` (ADR-0102 decision 2.4, BL-1058), after the content
  store is composed: a content path whose first segment names a share, or any path with `--directory`, must be an
  existing folder (`(37) Could not open directory <path> for bucket <name>`); one in the in-memory root is created
  empty through `ContentStore.SeedFolder` (the store's configured state already holds it, so a reset restores it).
- `MessageBusComposition` - every `--topic`, `--queue`, `--topic-map` and `--topic-access` composed into the
  one bus's `MessageBusConfiguration` (ADR-0102 decisions 3, 3.6 and 5, BL-991), after the shares and before the
  lock: a filter that is not canonical, more than 1000 queues, a map scheme `TopicNameLookup` does not know, a
  name not valid on its scheme or aliased twice on one scheme family (a scheme and its TLS twin), and a member
  naming nothing, each `(2)`. Groups expand to account names, `@everyone` becomes `TopicAccessGrant.Everyone`,
  and a member reached twice in a row keeps the union of its rights. `ComposeAsync` hands the configuration
  to `LoadServiceStateAsync`, which takes it as an optional last parameter
  (`None` without one). `ComposedServing` writes `WriteWarnings`' `@everyone` warning after the share one and
  `WriteStartLines`' `-v` notes after the shares', both read from `Stores.Bus.Configuration`.
- `KeytabComposition` - the `--keytab` file and its `KerberosAcceptor` (ADR-0057 decision 1),
  with `RandomKerberosRandomSource`; `WriteStartLines`. A start reads the file once, in
  `AuthenticationComposition.Compose`, and the SOCKS5 GSS-API login is built over that policy's
  acceptor, so each instance has one replay cache (ADR-0057 amendment 5, BL-1827). Tests:
  `SocksGssApiLoginCompositionTests`.
- `SshHostKeyComposition` - the `--hostkey`, `--throwaway-hostkey` and `--hostcert` host keys
  (ADR-0051 decision 4); `WriteStartLines`.
- `SshAlgorithmComposition` - the SSH algorithm offer and the `--ssh-ciphers`/`--ssh-macs`
  refusal (ADR-0066).
- `ServerTlsComposition` - the server TLS settings (`--cert`, `--self-signed`, `--cacert`), and
  `DescribeTlsFileFailure`, the exit code and lines for a TLS file that cannot be loaded (ADR-0020).
  Under TLS-SRP (`SurlCommandLine.ServesTlsSrp`, ADR-0122 decisions 4 and 5, BL-567) it builds
  `ServerTlsSettings.ForTlsSrp` instead, over the accounts `TlsSrpAccountsComposition` reads (the
  `--srp-groups` then `--srp-verifiers` files through `ReadStartFile`, then the `--tlsuser` account,
  its salt drawn again while its first byte is zero) and one `RandomNumberGenerator` it owns; a file
  that cannot be read is `TlsSrpAccountsException` `(37)`, a user given twice `(2)`. Each
  `--srp-groups` group outside RFC 5054 Appendix A lands in `SrpGroupIndexesOutsideRfc5054`, and
  `WriteStartLines` notes it once from `-v` up, after the `--self-signed` lines (ADR-0122 Amendment 3). With `--cert` or `--self-signed` (BL-1098) the certificate and its RSA key go to `ForTlsSrp` for the certificate-signed suites, a non-RSA key being `TlsFileLoadException` (58). No certificate is
  needed then except for what TLS-SRP does not secure (ADR-0122 Amendment 5, BL-1880): `webtransport`, `masque` (BL-2690),
  DNS over QUIC (`--dns-transport quic`), and `coaps` with no account; without one each is
  `(58)`. With one, `QuicCertificate` holds it for those listeners as without TLS-SRP, its key disposed with
  the composition, and `CoapsDtlsCertificate`'s refusal is asked as ever (it is never reached: TLS-SRP
  already refuses a non-RSA key, `(58)`, and the loader an RSA key under 2048 bits). `IsTlsUpgradeAvailable` (a certificate, or
  TLS-SRP) is what makes the STARTTLS-style servers offer their upgrade.
  ECH (ADR-0240, BL-3106): `EchKeyComposition` reads every `--ech-key` file through `ReadStartFile` (`EchKeyFileLoader`;
  one that cannot serve is `(58) Could not load the ECH key: <why>`) or makes the `--throwaway-ech-key` one
  (`ThrowawayEchKey`), only when a listen URL needs TLS, and the keys go to `ServerTlsSettings.EchKeys`, so every TCP
  TLS listener serves ECH, and `QuicServerCertificate.EchKeys` carries them to every QUIC server
  (HTTP/3, WebTransport, MASQUE, DNS over QUIC; BL-3136, `EchQuicCompositionTests`); DTLS does not. `EchConfigListBase64`, carried on
  `ComposedServing`, is the served list, and `WriteStartLines` writes
  `surl: ECH configuration list (public name <name>): <base64>` from info up. Tests: `EchCompositionTests`.- `DataDirectoryProbe`, `DataDirectoryLock` and `DataDirectoryLockOutcome` (in `Surl.Composition.Stores` since BL-2556) - the `--directory`
  probe and its `.surl/lock` (ADR-0031 decision 7). The start takes the same lock, through the same
  seam, on every writable (not `;readonly`) `--share` path too, in command-line order after the
  `--directory` one (ADR-0031 amendment, BL-1380): the first refusal releases the locks taken before
  it, and one holder releases them all when the `ComposedServing` is disposed.

Tests: `Application/Surl.Composition.UnitTests` (`ServerTlsCompositionTests`,
`DataDirectoryLockComposeTests` (`DataDirectoryLockTests` and `DataDirectoryProbeTests` are in `Surl.Composition.Stores.UnitTests`), `ListenerStartReporterTests`,
`ComposedServingTests` and the start tests in `SurlServerCompositionTests.Start.cs`, which run
over `FakeListenerFactory` and `StartTestSeams` with no network, among them); the loading, the content store and
the start compositions are also exercised through `CommandLineRunner` in
`Application/Surl.Console.UnitTests`, and the coverage measure merges both.

- `--seed` at start (ADR-0200 decision 5, BL-2489): `ComposeUnderTheLockAsync` hands `SurlCommandLine.Seeds` to the internal
  `CommandLineStoreSeeds.ApplyAsync` once `ComposeServing` has joined every store (TLS-SRP accounts included) and before
  `ServeAsync` binds anything. Every item is first checked (store and operation held, a `Seed`, arguments typed) and none runs if any fails (BL-2523); then each runs, in order, through `ComposedStores.RunOperationAsync` (text typed by
  `StoreArgumentValues.Parse`, a repeated argument refused, then the operation's own `StoreOperation.CheckArguments` when it has one (BL-2528: the content store's four path operations refuse a `request_path` the store will not map, in `The path is not one a request may name (<reason>).`), only `Seed` operations accepted, the fault plan never asked), and a
  seed whose result reports `recipient` other than `deliverable`, `delivery` other than `succeeded` or `outcome` other than
  `written`, `done` or `exists` is refused too; an `IOException` or `UnauthorizedAccessException` from any operation, and a
  `DnsZoneFileException` from `add_zone`, is a `StoreOperationRefusedException`, and any other exception disposes the serving and
  propagates. The first refusal disposes the serving (releasing the lock) and the start returns exit 2
  (`FailedInit`) with `--seed <store>:<operation>: <reason>`. There is no `keepOnReset`: a whole-instance reset drops what a seed made
  unless the operation's own `keep_on_reset` argument was given. Tests: `SurlServerCompositionTests.Seeds.cs`, `SurlServerCompositionTests.SeedChecks.cs`.

- The `oauth2` store (ADR-0211 decision 6, BL-2628): `ComposeStores` registers `OAuth2StoreRegistration.For(services.OpenIdProvider, events)` only when the instance has a provider and serves `http` or `https`; `OAuth2Composition.Compose` calls `OAuth2ClientBook.KeepAsStarted` after adding the option clients, so a reset keeps them. Tests: `OAuth2StoreCompositionTests`.
- The resumable uploads book (ADR-0221 decision 8, BL-2863): `ComposedProtocolServices.ResumableUploads` is the instance's one `ResumableUploads` (`null` by default: nothing changes, no server accepts a resumable upload and the `uploads` store has none of its operations). Given a book, the `http` registration (so `https`), the HTTP/3 server (`ComposeServing` passes it to `ComposeHttp3ProtocolServer`) and `ControlledUploads` all use that one book; `ControlledUploads` joins `ResumableUploadStoreRegistration.For(book, TimeProvider, IdentifiersForServer("uploads"), events)` after the S3, Azure, GCS and OCI entries with `SameNameStores.Combine`, which keeps its operations on the one joined store (BL-2987), also when no extended server is composed. The `--resumable-uploads` option that creates the book and sets this property is BL-2726's (below). Tests: `ResumableUploadsCompositionTests`.
- The `otlp` store (ADR-0212 decisions 5 to 7, BL-2645): `ComposedProtocolServices.Otlp` is an `OtlpTelemetryStore` (in `Surl.Composition.Stores`; the `IOtlpExportSink` the instance's `OtlpReceiver` is built over), `null` by default, and set only by an instance with a receiver (the option that turns it on is --otlp-receiver, below). `ControlledOtlp(services, events)` joins `OtlpStoreRegistration.For(telemetry, events)` to the registry only then, so an instance with no receiver holds no `otlp` store (`new StoreName("otlp")`, no `StoreKind` member). Operations (every host's generic ones): `read_spans`, `read_metrics`, `read_logs` and `list_exports` (reads; `after`, `limit` 1 to 1000 default 100, the filters of ADR-0212 decision 6, and `dropped` and `has_more` in the result), `add_export` (seed; `signal`, `content_type`, `body` or `body_base64`; decoded by `OtlpReceiver`, refused with its fixed reason) and `clear`. Each signal holds at most 10,000 records and 10,000 export summaries in memory only (even with `--directory`); past it the oldest are dropped and counted. Changes: `written` named `<signal>/<sequence>/<record count>` with the body size per accepted export, `seeded` (`add_export`), `reset` (`clear` or a reset) and `restored`, each of the last three named `otlp`; no attribute value or log body is in an event. A reset sets the sequence back to 1. Tests: `OtlpStoreCompositionTests`, and `OtlpStoreOperationsTests` in `Surl.Composition.Stores.UnitTests`.

- `--dpop-required` (ADR-0223 decision 2, BL-2741): `DpopComposition.Compose` makes one `DpopRequirement` (the algorithms of `--dpop-alg`, else ES256, PS256 and RS256; the `iat` window of `--dpop-iat-window`, else 300 seconds; one replay set; the thumbprints of `--dpop-bind`; with `--dpop-nonce` a `DpopNonceSource` of `--dpop-nonce-lifetime` seconds, else 300, over `SeededDpopRandom` with `--dpop-seed` or `CryptographicDpopRandom`; BL-2885) when the option is given and `null` otherwise, set on `ComposedProtocolServices.Dpop` in `ComposeUnderTheLockAsync`; the `http` registration (so `https`) hands it to `HttpProtocolServer.Dpop` and `ComposeHttp3ProtocolServer` to `Http3ProtocolServer.Dpop`, so all three HTTP versions share one replay set and take a token only as `Authorization: DPoP` with a valid proof. Without the option nothing changes: no wrapper is added and every answer is byte for byte as before. No warning (it only tightens), except `--dpop-seed`, which `DpopComposition.WriteLooseningWarning` words `surl: warning: --dpop-seed makes the DPoP nonces predictable` from info up. Tests: `SurlServerCompositionTests.DpopRequired.cs`, `SurlServerCompositionTests.DpopOptions.cs`. BL-2889: an instance with the requirement also holds a `dpop` store (`DpopComposition.ComposeStore`, joined by `ControlledDpop`; `new StoreName("dpop")`, no `StoreKind` member) whose reset and restore forget every remembered `jti` (`DpopReplaySet.Clear`) and publish `Reset` or `Restored`; its snapshot holds 0 bytes, and its operations and events are BL-2823's. Tests: `DpopStoreCompositionTests`, `SurlServerTests.DpopReset.cs` in `Surl.Api.UnitTests`.

- The Privacy Pass issuer and origin (ADR-0224, BL-2750): `PrivacyPassComposition.ReadKeys` runs in `ReadLastStartFiles` (before the lock) and reads `--privacy-pass-key` (a PEM `PRIVATE KEY` or `RSA PRIVATE KEY` of a 2048-bit modulus and exponent 65537) and `--privacy-pass-token-key` (a PEM `PUBLIC KEY`, either the RSASSA-PSS token key encoding or a plain RSA key, or base64url of the DER) through `ReadStartFile`; unreadable `(37) Could not read Privacy Pass key file <file>`, not such a key `(37) Privacy Pass key file <file> must hold ...`, never the content, onto `ComposedAuthentication.PrivacyPassKeys`. `Compose` (in `ComposeUnderTheLockAsync`) makes the `PrivacyPassIssuerEndpoint` when `--privacy-pass-issuer` is given (the key from the file, else from `--privacy-pass-seed`'s `SeededPrivacyPassRandom` over `BlindRsaKeyGenerator`, else `RSA.Create(2048)`) and the `PrivacyPassOriginRequirement` when any `--require-private-token` is given (trusting the issuer's key, else the token key file's), set on `ComposedProtocolServices.PrivacyPassIssuer` and `PrivacyPassOrigin`; the `http` registration (so `https`) and `ComposeHttp3ProtocolServer` hand the same two objects to the HTTP and HTTP/3 servers, so all three versions share one spent set. Without the options both are `null`, no handler is added and every answer is as before. When the issuer's key was not read from a file, `ComposedServing` writes the status line `privacy pass issuer key id <64 upper-case hexadecimal digits>` after the `Listening on` lines (info up). `WriteLooseningWarning` writes the `--privacy-pass-seed` warning from info up. BL-2812 (token type 1): `ReadKeys` also reads `--privacy-pass-voprf-key` (96 hexadecimal digits, trimmed; a refusal names the file, never its content, exit 37) onto `PrivacyPassStartKeys.VoprfKey`; `Compose` makes a type 2 `TokenIssuer` unless `--privacy-pass-type` leaves 2 out and a `VoprfTokenIssuer` when type 1 is named (key from the file, else `SeededPrivacyPassRandom(seed, "voprf-key")`, else random; proof randomness `voprf-proof` under the seed), and the origin takes both keys. A made type 1 key writes `privacy pass issuer type 1 key id <hex>` after the type 2 line. The store's `read_key` also reports `voprf_*` and `mint_token` takes an optional `type`. Tests: `SurlServerCompositionTests.PrivacyPass.cs`, `PrivacyPassVoprfCompositionTests`.

- The `privacy_pass` store (ADR-0224 decision 6, BL-2810): `PrivacyPassComposition.ComposeStore(composed, seed, events)` makes it for an instance that is a Privacy Pass issuer or origin (`null` otherwise); `SurlServerComposition.ControlledPrivacyPass` joins it in `ComposeStores`. `PrivacyPassStore` holds the origin's `PrivacyPassSpentTokens` (a fresh set for an issuer-only instance). Operations: `read_key`, `list_spent`, `forget_spent` (`nonce`), `mint_token` (`path`, `host`, optional `nonce`; issuer only; spends nothing) and `clear`. Reset and `clear` empty the set (`Reset`), snapshot keeps it, restore brings it back (`Restored`), none touches the key. Tests: `PrivacyPassStoreCompositionTests`.
- The compression dictionaries store (ADR-0214 decision 8 and Amendment 3, BL-2834): `CompressionDictionaryStoreRegistration.For(rules, events)` in `Surl.Composition.Stores` is the `compression_dictionaries` store (`new StoreName("compression_dictionaries")`, no `StoreKind` member) over the HTTP library's `CompressionDictionaryRules`: `add_dictionary` and `remove_dictionary` (seed), `list_dictionaries` (with `sha256_hex` of each file now) and `read_uses`; changes `seeded`, `removed`, `used`, `missed` (name: page path, a space, the reason), `reset` and `restored`. BL-2893: `ComposeStores` registers it through `ControlledHttpServerState` (beside the `sse` store, after it) whenever `ComposedProtocolServices.CompressionDictionaries` is set, that is for an instance serving `http` or `https`; the rules from `--compression-dictionary` survive a reset, an added rule without `keep_on_reset` does not. Tests: `CompressionDictionaryStoreCompositionTests`, `CompressionDictionaryStoreOperationsTests` in `Surl.Composition.Stores.UnitTests`.

- The MASQUE CONNECT-IP tunnel's listen URLs (ADR-0216 decision 5, BL-2883): an instance with a `masque` listen URL has one `MasqueTunnelComposition` (`ComposedProtocolServices.MasqueTunnel`, `null` otherwise): `MasqueIpSettings.Default` with `--masque-address` and `--masque-client-address` (defaults `10.78.0.1` and `10.78.0.2`), one `MasqueTunnelListeners` over the instance's clock, the `masque` server-life identifiers and a `DeferredTlsStreamUpgrader` (given the server TLS settings once `ComposeServing` has made them; none means an upgrade throws `NotSupportedException`). The `masque` registration hands the settings and the listeners to `MasqueHttp3ProtocolServer`, and `ComposedServing.ServeProtocolsAsync` wraps the listener factory in a `TunnelRoutingListenerFactory` that starts a listen URL for which `IsTunnelHost` is true (connection, datagram and shared-port starts alike) through the tunnel and every other through the socket factory. The protocol servers are the instance's one each, so a tunnel listen URL and a loopback one serve the same stores. The control endpoint's listener is not routed. The tunnel's allowed ranges (CONNECT-IP's routes) are loopback plus every `--proxy-allow-origin` range (`*` is `0.0.0.0/0` and `::/0`; BL-2895), and CONNECT-UDP follows the same option through the shared `AllowedOriginRule`; `MasqueTunnelComposition.WriteLooseningWarning` writes `surl: warning: --proxy-allow-origin: the MASQUE tunnel relays to <ranges> as well as loopback` from info up. Tests: `MasqueTunnelCompositionTests`.
- The Oblivious HTTP gateway and relays (ADR-0215, BL-2681): `ObliviousHttpComposition.ReadKey` runs in `ReadLastStartFiles` (before the lock) and reads `--ohttp-key` (64 hexadecimal digits; a refusal names the file and never its content, exit 37). Under the lock `ComposeGateway` makes the one `ObliviousGatewayEndpoint` (key from the file, else the `--ohttp-seed` stream, else the operating system; key id 1) and `ComposeRelays` one `ObliviousRelayEndpoint` per `--ohttp-relay`, an http gateway over the allowed-origin `IOriginConnector` and an https gateway over the `IOriginTlsConnector` seam, verifying the certificate unless `--ohttp-relay-insecure`. `ComposedProtocolServices.ObliviousGateway` and `ObliviousRelays` go to `HttpProtocolServer` and, through `ComposeHttp3ProtocolServer`, to `Http3ProtocolServer`. Without any `--ohttp-*` option both are `null`, the HTTP servers get neither handler and every answer is as before. `WriteLooseningWarnings` writes `--ohttp-seed`'s and `--ohttp-relay-insecure`'s constant warnings from the info level up.

- The compression dictionary rules (ADR-0214 decision 2, BL-2671): `CompressionDictionaryComposition.Compose` (called under the lock beside `ServerSentEventComposition`) makes each `--compression-dictionary` item a `CompressionDictionaryRule` with the rule's own `TryCreate` (a refusal is `(2) option --compression-dictionary: <reason>`, exit 2, the reason being the rule's: `path: ...`, `match: ...`, `match-dest: ...`, `id: ...`) and builds the one `CompressionDictionaryRules` over the content store, `ComposedProtocolServices.CompressionDictionaries`, which `HttpProtocolServer` and `Http3ProtocolServer` share. An instance serving `http` or `https` always has it, empty without the option, so the servers hold no dictionary and every answer is as before; one serving neither has `null`. `ComposeStores` registers it as the `compression_dictionaries` store (BL-2893, `SurlServerComposition.Stores.cs`).
- `--otlp-receiver` and `--otlp-path-prefix` (ADR-0212 decision 2, BL-2646): `OtlpComposition.Compose` (under the lock, beside the `--dpop-required` composer) makes one `OtlpTelemetryStore` (the `otlp` store's data and the receiver's `IOtlpExportSink`) and one `OtlpReceiver` over it with the prefix (empty by default), set on `ComposedProtocolServices.Otlp` and `ComposedProtocolServices.OtlpReceiver`; both `null` without the option. The `http` registration (so `https`) hands the receiver to `HttpProtocolServer.OtlpReceiver` and `ComposeHttp3ProtocolServer` (through `ComposeServing`) to `Http3ProtocolServer.OtlpReceiver`, so one receiver serves HTTP/1.x, HTTP/2 and HTTP/3, and `ControlledOtlp` then holds the `otlp` store. Without the option no store and no receiver exist and every answer is as before. No warning is written. Tests: `SurlServerCompositionTests.OtlpReceiver.cs`.
- `--resumable-uploads` and `--resumable-upload-lifetime` (ADR-0221 decision 2, BL-2726): `ResumableUploadsComposition.Compose` (under the lock) makes the one `ResumableUploads` book (lifetime the option's seconds, else `ResumableUploads.DefaultLifetime`) and sets it on `ComposedProtocolServices.ResumableUploads`, which the `http` registration, `ComposeHttp3ProtocolServer` and `ControlledUploads` (the `uploads` store) share, so HTTP/1.x, HTTP/2 and HTTP/3 accept tus and draft resumable uploads. Without `--resumable-uploads` the book is `null`, there is no `uploads` store from it and every answer is as before. No warning is written (`--allow-uploads` writes its own). Tests: `SurlServerCompositionTests.ResumableUploads.cs`.

- `--ws-subprotocol` and `--ws-subprotocol-required` (ADR-0225 decision 3, BL-2768): `ComposedProtocolServices.WebSocketSubprotocols` and `RequiresWebSocketSubprotocol` carry them, and the `ws` row of `ProtocolServerRegistrations.Original` has `WebSocketSubprotocolComposition.Compose` build the `WebSocketSubprotocolSet` for `WsProtocolServer` (`wss` shares the row), each handler over the instance's one `MessageBus` store and `IdentifiersForServer("ws")` (so `--random-seed` seeds the WAMP session and STOMP message ids). `WebSocketSubprotocolComposition.Registrations` is the one table from a name to its handler (`GraphqlTransportWsSubprotocol`, `WampSubprotocol`, `StompSubprotocol`); a new subprotocol is a row there and a name in `Surl.Cli`'s `WebSocketSubprotocolOptionReader.Names`, and a test pins the two lists equal. No option serves no subprotocol and the WebSocket server is byte for byte as before. This library references the three `Surl.WebSocketSubprotocol.*` libraries, as ADR-0002's table says it will. The `websocket` `--aihelp` prose is BL-2770's, `Surl.Api` BL-2769's.

- The WireGuard peer (ADR-0219, BL-2713): `WireGuardTunnelComposition.ReadKeys` runs in `ReadLastStartFiles` (before the lock) and reads `--wireguard-private-key` and each `--wireguard-preshared-key` file through `ReadStartFile` (one key as 44 base64 characters; unreadable `(37) --wireguard-private-key: could not read the key file`, not a key `(2) ...`, a message that names the option and never the file or its content) onto `ComposedAuthentication.WireGuardKeys`; `--wireguard-accept-any-peer` (BL-2905) goes to the tunnel, whose server then lets an unlisted client handshake (no preshared key) and whose routing learns its inner address from the source of its packets. An instance with a `wireguard` listen URL has one `WireGuardTunnelComposition` (`ComposedProtocolServices.WireGuard`, `null` otherwise): the `WireGuardTunnel` over the options' clients (preshared keys by public key), `--wireguard-address` (default `10.77.0.1`), `--wireguard-mtu` (default 1420), a `SeededWireGuardRandom` for `--wireguard-seed` else a cryptographic one, the `wireguard` server-life identifiers and a `DeferredTlsStreamUpgrader`. A private key not read from a file is drawn from the random source's `Static` stream, and `ComposedServing` then writes `wireguard public key: <base64>` after the `Listening on` lines. The `wireguard` registration hands the tunnel's `WireGuardProtocolServer` out (a keyless-client peer when only schemes are wanted), and `TunnelRoutingListenerFactory.Over` routes a listen URL whose host is the tunnel address (or the MASQUE one) inside its tunnel and every other through sockets. Disposing the `ComposedServing` disposes the tunnel (ends sessions, resets inner connections). `WriteLooseningWarning` writes the `--wireguard-seed` and `--wireguard-accept-any-peer` warnings from info up. Tests: `WireGuardTunnelCompositionTests` (with `WireGuardTestClient`, a test initiator that fetches a file through the tunnel).

- `--accept-ch`, `--critical-ch` and `--vary` (ADR-0226, BL-2774): `SurlServerComposition.ComposeClientHintHeaders` and `ComposeClientHintVariants` turn `SurlCommandLine.AcceptClientHints`/`CriticalClientHints` and `ClientHintVariants` into one `ClientHintHeaderRules` and one `ClientHintVariantRules`, set on `ComposedProtocolServices.ClientHintHeaders` and `ClientHintVariants`, which the `http` registration (so `https`) hands to `HttpProtocolServer` and `ComposeHttp3ProtocolServer` hands to `Http3ProtocolServer`, so HTTP/1.x, HTTP/2 and HTTP/3 answer by the same rules. Without any of the three options both are `null`, no handler is added and every answer is byte for byte as before. No warning is written (nothing is widened). Tests: `SurlServerCompositionTests.ClientHints.cs`.
- `--ws-extended-connect` (ADR-0227 decision 3, BL-2881): `ComposedProtocolServices.WebSocketExtendedConnect` carries the versions, and the `ws` row of `ProtocolServerRegistrations.Original` passes `servesHttp2` when `h2` is among them, so a `ws` listener detects the HTTP/2 client preface and advertises `SETTINGS_ENABLE_CONNECT_PROTOCOL`. Without the option the server is byte for byte as before. Routing (BL-2782): `WebSocketExtendedConnectComposition.MarkWssListenUrlsToOfferHttp2` runs in `ComposeAsync` and, under `h2`, sets `ListenUrl.OffersHttp2` on every `wss` listen URL, which `Surl.Networking`'s `TlsApplicationProtocols.ForListener` turns into ALPN `h2` then `http/1.1` (`ws` detects the preface instead; `Upgrade` on the same listen URL still works, as the preface check hands HTTP/1.1 bytes back). Under `h3`, `WebSocketExtendedConnectComposition.ComposeHttp3HandlerFactory` makes one `Func<ExchangeContext, IHttpAuthenticationSession, IHttp3ExtendedConnectHandler>` over the content store, `--ws-echo`, the subprotocol set (its own `WebSocketSubprotocolSet` over the one message bus) and `--ws-subprotocol-required`; `ComposeServing` hands it to `ComposeHttp3ProtocolServer`, which sets `Http3ProtocolServer.ExtendedConnectHandlerFactories`, so each QUIC connection of the `--http3` `https` listener gets its own `WebSocketHttp3ExtendedConnectHandler` and `SETTINGS_ENABLE_CONNECT_PROTOCOL` (the HTTP server sees only `IHttp3ExtendedConnectHandler`; no server references another). The handler judges logins with the connection's own authentication session (the `https` view of the accounts, as every HTTP/3 request is), so an account whose `protocols=` admits `ws` and not `https` is refused over HTTP/3. Without the option nothing is marked or registered. Tests: `SurlServerCompositionTests.WebSocketExtendedConnect.cs`, `WebSocketExtendedConnectCompositionTests`, `SurlServerTests.WebSocketExtendedConnect.cs` in `Surl.Api.UnitTests` and `StartServerToolTests` in `Surl.Mcp.UnitTests`.

- The MASQUE HTTP/1.1 Upgrade (ADR-0216 amendment 1, BL-2914): `ExtendedProtocolServers.Registrations` has a second `masque` entry, a `MasqueUpgradeProtocolServer` (an `IConnectionProtocolServer`) over the same proxy policy, UDP origin seam and tunnel settings as `MasqueHttp3ProtocolServer`, so the engine binds TCP and UDP on one `masque` listen URL's port. `masque` is in `TlsSchemes`, so TCP is TLS from the first byte. Tests: `MasqueUpgradeProtocolServerTests` in `Surl.Extended.Protocol.Masque.UnitTests`.
