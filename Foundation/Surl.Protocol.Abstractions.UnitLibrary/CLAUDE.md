# Surl.Protocol.Abstractions.UnitLibrary

The contracts every other project depends on. ADR-0004 (the listener seam and the exchange
context) is their specification; where this file and the ADR disagree, the ADR wins.

What it holds:

- `SurlExitCode` - the exit codes the `surl` process returns.
- `ListenUrl` - what `surl` was asked to listen on, with `BoundPort` once a listener has bound,
  and `UnixSocket`, a `UnixSocketAddress` (a path, or a Linux abstract name, with its
  `unix://` form) to listen on instead of a TCP port (ADR-0094, decision 6). A connection from
  a Unix socket client that bound no name has `UnnamedUnixSocketPeer.Instance` (`unix peer`)
  as its remote endpoint. `NamedPipe`, a `NamedPipeAddress` (a validated pipe name, or `*` for
  a chosen one; `PipePath`, `NamedPipeUrl`), is the Windows named pipe to listen on instead
  (ADR-0217); a client's remote endpoint is then a `NamedPipePeer` (`npipe:<name>`), and the bind
  failures are `ListenerBindFailure.NamedPipeUnsupported` and `NamedPipeNameInvalid`. `VmSocket`, a `VmSocketAddress` (`hyperv:<vm>:<service>` or
  `vsock:<cid>:<port>`, validated, with the template-GUID arithmetic), is the Hyper-V socket or vsock to
  listen on instead (ADR-0218); a client's remote endpoint is then a `VmSocketPeer` (`vsock:<cid>:<port>`
  or `hyperv:<vm id>:<service id>`), and the bind failures are `ListenerBindFailure.VmSocketUnsupported`,
  `VmSocketFamilyUnavailable`, `VmSocketServiceNotRegistered` and `VmSocketEndpointInvalid`. `OnlyTransport` (a `ListenTransport?`: `Connections`, `Datagrams`,
  or `null` for every listener its scheme's servers take) names the one listener a listen URL
  binds, so one `dns` listen URL serves UDP alone beside another serving TCP (ADR-0092,
  Amendment 1; BL-1036). `OffersHttp2` (a `bool`, `false` by default) marks a `wss` listen URL that offers ALPN `h2` before `http/1.1` (`--ws-extended-connect h2`, ADR-0227 decision 3; BL-2782).

- The transports a protocol server receives: `IConnection` (stream-oriented) and
  `IDatagramFlow` (TFTP, and HTTP/3 over QUIC).
- The protocol server contracts: `IProtocolServer`, `IConnectionProtocolServer` and
  `IDatagramProtocolServer`.
- What a server is told about one exchange: `ExchangeContext`, and where its events go,
  `IExchangeLog` and `IExchangeLogFactory`.
- The hardening limits every server enforces (ADR-0006, section 6): `ExchangeLimits`, on
  `ExchangeContext.Limits`, and the optional refusal contracts a server implements to
  answer a connection or flow past a connection limit, `IConnectionRefusalWriter` and
  `IDatagramRefusalWriter` with `ConnectionRefusal`. The engine calls
  `IConnectionRefusalWriter`'s overload that also takes the listen URL's scheme, a default
  interface member that writes the scheme-blind refusal, so a server whose refusal differs by
  scheme (the Azure Storage server's XML on `az`, JSON on `abfs`; BL-758) overrides it.
- The first head clock's elapsed time (ADR-0006, Amendment 6; BL-2245):
  `ExchangeContext.FirstHeadClockStartTimestamp` (a `TimeProvider.GetTimestamp()` value, `null`
  by default) and `ExchangeContext.GetFirstHeadTimeLeft()`, the head timeout less the time elapsed
  since then, never below zero (the whole head timeout with no start; infinite when the head
  timeout is). On a new connection that one clock is to cover an implicit-TLS handshake and the
  first head (except as the amendment's decision 5 lists); an in-protocol TLS upgrade is to have a
  head timeout of its own (except one already inside a head clock, decision 4), and later heads keep
  the whole `ExchangeLimits.HeadTimeout`. `Surl.Core`'s `ServingEngine` sets the start on every
  connection exchange and on no datagram exchange (BL-2246). These servers time their first head
  with the method: the HTTP/1.x servers (`Surl.HttpMessage`'s `HttpConnectionReader.ReadNextRequestHeadAsync`),
  the HTTP server and proxy's HTTP/2 preface, gRPC, FTP, SMTP, IMAP, POP3 (`CrlfLineReader`), Gopher,
  LDAP, MQTT, SMB, Redis, AMQP 0-9-1, AMQP 1.0, Kafka, MQTT 5, STOMP, XMPP and `Surl.Composition`'s DNS
  connection router; a server not named times its first head as the amendment's decision 5 says or
  does not call it. A test clock used with the start overrides `GetTimestamp` and `TimestampFrequency` so
  they move with its timers (`ManuallyAdvancedTimestampTimeProvider` in the tests has no timers and
  throws on creating one).
- How a server tells a limit's cancellation from shutdown (ADR-0059):
  `ExchangeContext.ShutdownToken`, set by the engine, and `ExchangeContext.IsCancelledForALimit`.
- The listener seam `Surl.Networking` implements: `IListenerFactory`,
  `IConnectionListener`, `IDatagramListener`, `SharedPortListeners` (both bound on one port by
  `IListenerFactory.StartSharedPortListenersAsync`, whose default starts TCP then UDP on its port;
  ADR-0082 decision 6), and a failure to bind,
  `ListenerBindException` with `ListenerBindFailure`.
- Test doubles every protocol test project reaches through its reference to this library:
  `InMemoryConnection` (replays an inbound byte script, records every byte written) and
  `RecordingExchangeLog` (records every log call as an `ExchangeLogEntry`). They are
  production code and held to the same coverage gates.

- The server-side TLS contract (ADR-0010): `IConnection.TlsSession` and
  `IConnection.UpgradeToTlsAsync`, `TlsSession`, `TlsHandshakeException`, and
  `TlsSchemes.IsImplicitTls`, and the per-listen-URL answer the engine reads,
  `ListenUrl.IsImplicitTls`, init-only and defaulting to `TlsSchemes.IsImplicitTls(Scheme)`, so
  one `s3` listen URL can be plaintext beside another over TLS (BL-1020). `InMemoryConnection` stands in for implicit TLS (an initial
  session) and for an upgrade (`UpgradeRequested`, a configurable session, or a failure).
- The peek (ADR-0113, decision 6; BL-734): `IConnection.PeekByteAsync(wait, token)` returns the
  client's next byte without consuming it, or `null` when none came within `wait` or the peer
  half-closed, so a server can tell a TLS ClientHello (`0x16`) from plain text before
  `UpgradeToTlsAsync`. It is a default interface member that throws `NotSupportedException`, so
  the many test doubles that implement `IConnection` need not; a wrapper that forwards
  `ReadAsync` must forward it too. `InMemoryConnection` peeks the script; past its end it returns
  `null` at once when the client half-closes, and otherwise after `wait` on its `peekClock`.
- The authentication contract (ADR-0032, section 6): `IAuthenticationPolicy` (a password
  login, `PasswordLogin` judged as a `PasswordLoginVerdict`, one
  `IHttpAuthenticationSession` per HTTP connection, whose `CreateChallenges`, a default interface member
  returning an empty list, gives the `WWW-Authenticate` values the connection's own `401` would offer,
  judging no request (BL-1699), `NamesAccount`, a default interface member
  matching nothing, which says whether a name is a named account's: the path-style check is its
  question, asked by the Azure Storage server to read a target (ADR-0109 decision 2, BL-725), and
  `HonoursTokenIssuedTo`, a default interface member returning `NamesAccount`'s answer, so the
  token of a removed account is refused: the check of a token when it is used is its question,
  which ADR-0167 Amendment 3 gives to the OCI registry and MCP servers, and under which a policy
  may also honour a directory user's token; it judges no login, publishes no event and asks no
  fault rule (BL-2018)),
  `HttpAuthenticationRequest` and
  `HttpAuthenticationVerdict` with `HttpAuthenticationOutcome` (and, for a login that binds
  the body, `IHttpRequestBodyCheck`, asked with the body's SHA-256 once it is read,
  ADR-0045), a refused verdict's `HttpAuthenticationRefusal` and a request's
  `AwsSigV4Service`, which makes Signature Version 4 for that service its only method (the S3
  server's, ADR-0108 Amendment 1), and a request's `AzureStorage`, an `AzureStorageScope` (the
  account a shared access signature names, the decoded resource path, the permission letters
  that grant the operation and the peer's address), which makes Azure's bearer token, Shared Key
  and shared access signatures its only methods (the Azure Storage server's, ADR-0109 decision 3;
  BL-717, which added the refusals from `MissingRequestDate` to `PermissionNotGranted`; BL-711 added
  `ExpiryOutOfRange` and `ConflictingCredentials` for presigned URLs, which also use `SignatureExpired`),
  a `BadSignature` Signature Version 4 verdict's `SignatureMismatch`, an `AwsSigV4SignatureMismatch`
  holding the canonical request (with `****` for each value ADR-0182 withholds from the log) and the
  string to sign the server computed (BL-1701),
  an accepted verdict's `ChunkSignatures`, the `IHttpChunkSignatureChain` an `aws-chunked`
  `STREAMING-AWS4-HMAC-SHA256-PAYLOAD` body's chunks are checked against (ADR-0108 decision 4.5), and `CheckedLogin`, the
  credentials checked and the answer, whose `Note` a server writes to the verbose log
  (`Login accepted: <method> <user>`, ADR-0032 section 8). `Surl.Authentication`
  implements it; `AnonymousAuthenticationPolicy` accepts every login and lets every request
  proceed, and is the test double protocol tests share.
- The TLS-SRP and Kerberos login judging contracts (ADR-0165; BL-1221): `ITlsLoginJudge`
  (`ShouldRefuseAsync`, `Judged`), which `IConnection.UseTlsLoginJudge` hands a connection (a
  default member that does nothing), and `KerberosLogin`, which
  `IAuthenticationPolicy.JudgeKerberosLoginAsync` judges (default: returns `IsTokenAccepted`,
  publishes nothing). Every existing server and test double is unchanged.
- The SASL login contract (ADR-0049, section 6, made protocol-neutral by ADR-0072 decision
  4), beside `IAuthenticationPolicy`: `ISaslAuthenticationPolicy` (the mechanisms a
  connection offers, asked with a `SaslOfferRequest`, and one `ISaslExchange` per login
  started from a `SaslExchangeStart`), each step a `SaslLoginStep` with its
  `SaslLoginOutcome`, and an accepted step's `ISaslSecurityLayer` when the server said it
  `CanCarrySecurityLayer` and the mechanism negotiated one, with any data its success carries
  (`AdditionalSuccessData`, such as LDAP `DIGEST-MD5`'s `rspauth`), which a server asks for with
  `CanCarrySecurityLayer` or, to be offered no security layer, with
  `CanCarryAdditionalSuccessData` (BL-2015; ADR-0125's amendment). `IMailAuthenticationPolicy`
  extends it with the mail-only members: the `MailLoginOffer` a mail server advertises and
  POP3's `ApopLogin`. The server owns the framing (base64, and the security layer's 4-byte
  lengths); the policy owns every mechanism. `AnonymousAuthenticationPolicy` implements it
  too: it offers `PLAIN` and the clear-password login, and ends every exchange
  `AcceptedUnchecked`, with no security layer, in the fewest steps (the initial response, or
  one empty challenge).
- The SSH login contract (ADR-0051, section 7), beside `IAuthenticationPolicy`:
  `ISshAuthenticationPolicy` judges an `SshNoneLogin`, an `SshPasswordLogin` (`password` or
  `keyboard-interactive`) and an `SshPublicKeyLogin` (with its `SshPublicKeyProof`: a query,
  or a signature the server has already verified or not), each as an `SshLoginVerdict` with
  its `SshLoginOutcome`. The server owns the RFC 4252 framing and the signature check; the
  policy owns the accounts, keys, delay and note. `AnonymousAuthenticationPolicy` implements
  it too: every login `AcceptedUnchecked` and every public-key query `KeyAcceptable`.
- The SMB login contract (ADR-0073, decision 3), beside `IAuthenticationPolicy`:
  `ISmbAuthenticationPolicy` judges an `SmbNtlmV1Login` (the user and domain as sent, the
  server challenge, the LM and NT responses and the TLS session; its `ToString` shows only
  the user and domain) as an `SmbLoginVerdict` with its `SmbLoginOutcome`. The server owns
  the SMB framing and the challenge; the policy owns the accounts, the NTLMv1 check, the
  delay and the note. `AnonymousAuthenticationPolicy` implements it too: every login
  `AcceptedUnchecked`.

- The FTP data-connection seam (ADR-0052, decision 9): `IDataConnectionOpener` (a passive
  listener, `IPassiveDataListener`, or an active connection, each an `IConnection`), a failure
  as `DataConnectionException` with its `DataConnectionFailure`, and
  `ExchangeContext.DataConnections`, whose default `RefusingDataConnectionOpener` refuses every
  request with `Unavailable`. `Surl.Networking` implements it over sockets. Its test double is
  `InMemoryDataConnections`: a script of passive listeners (each an
  `InMemoryPassiveDataListener` handing out one scripted `InMemoryConnection`, or none so the
  accept times out) and active connections or failures, with every request recorded as a
  `PassiveListenerRequest` or `ActiveConnectionRequest`.

- The proxies' origin seam (ADR-0088, decision 2; BL-551): `IOriginConnector` opens a
  connection to an origin named by host (DNS name or IP literal without brackets) and port,
  each failure an `OriginConnectionException` with its `OriginConnectionFailure`
  (`HostNotFound`, `NotAllowed`, `Refused`, `Unreachable`, `TimedOut`). `AllowedOriginRule`
  is the value the composition root builds and hands to `Surl.Networking`'s implementation:
  `LoopbackOnly` (the default) or `EveryAddress`, widened by `WithRange(network, prefix)` and
  narrowed by `WithProxyEndPoint` (the proxy's own listening end point, an unspecified address
  refusing its port on every address), IPv4-mapped compared as IPv4. Its test double is
  `InMemoryOriginConnector`: per-origin scripts (host compared without regard to case) of
  connections or failures, an unscripted origin `Refused`, every request recorded as an
  `OriginConnectionRequest`; it applies no rule, so a refused origin is scripted `NotAllowed`.

- The outbound UDP seam (ADR-0216, decision 4; BL-2685): `IUdpOriginConnector.ConnectAsync` opens an `IUdpOriginFlow`
  (connected: `SendAsync`, and `ReceiveAsync` returning the datagram length, or -1 once disposed), failing with the same
  `OriginConnectionException` (never `Refused`). Its test double is `InMemoryUdpOriginConnector` (every request recorded,
  `Refuse(host, port, failure)`) handing out `InMemoryUdpOriginFlow`s (`SentDatagrams`, `DeliverFromOrigin`; datagrams at most
  65507 bytes, at most 1024 queued, a delivery past that returns `false`). `Surl.Networking`'s implementation is BL-2686.

- The outbound TLS seam (ADR-0222, decision 4; BL-2805): `IOriginTlsConnector.ConnectAsync(host, port, serverName, verifyCertificate, timeout, token)` returns an `IConnection` already secured (ALPN `http/1.1`), failing with `OriginConnectionException`: the `IOriginConnector` failures plus `OriginConnectionFailure.TlsHandshakeFailed` (appended last). Its test double is `InMemoryOriginTlsConnector` (`ScriptConnection`, `ScriptFailure`; an unscripted origin is `Refused`; every call recorded as an `OriginTlsConnectionRequest` with its server name and verify choice). `Surl.Networking`'s implementation is `SocketOriginTlsConnector`.

- The stand-in contracts (ADR-0124, decisions 1, 4 and 5; BL-823). The event stream:
  `ISurlEventPublisher` (`IsPublishingBytes`, `Publish`), the abstract record `SurlEvent`
  (`Sequence` and `At`, stamped by the stream, not the publisher) and its records
  `ExchangeStartedEvent`, `ExchangeBytesEvent` (with `ExchangeDirection`), `ExchangeEndedEvent`,
  `LoginJudgedEvent`, `StoreChangedEvent` (its `Store` is a `StoreName` and its `Change` a `StoreChangeName`, ADR-0200
  decisions 1 and 6; the frozen enums `StoreKind` (13 members) and `StoreChange` (19) name the built-in ones and convert implicitly; a `Renamed`
  change carries its old name in `PreviousName`, ADR-0129; a mail delivery may carry `DeliveredFor`, the envelope addresses that resolved to the copy's owner, ADR-0053 Amendment 1; a `Committed` change names
  `$group/<group id, % and / percent-encoded>/<canonical topic>`, ADR-0145 decision 10),
  `FaultAppliedEvent` (its init-only `Close`, written last and only when set, is set only on the engine's
  `Accept`-stage drop: `FaultClose.Reset` or `Graceful`, a datagram flow's drop `Reset` except the graceful cut below; BL-1794),
  `HookFailedEvent` (with `HookFailure`), `ConsumerGroupChangedEvent` (with
  `ConsumerGroupChange`, ADR-0145 decision 10; BL-946) and `ObliviousDnsEvent` (an Oblivious DoH query answered or refused:
  `Role` `target` or `proxy`, the name, type and code a target opened, the host and path a proxy relayed to, and the
  outer `Status`; ADR-0222 decision 5; BL-2732) and `ObliviousRequestEvent` (an Oblivious HTTP gateway answered the request sealed in an encapsulated request: outer `Scheme`, `InnerScheme`, `Method`, `Authority`, `Path` without its query and `Status`; ADR-0215 decision 6; BL-2679) and `ClientHintRuleAppliedEvent` (which `--vary` rule chose the served file: `Path`, `RuleNumber` (0 when none), `Field`, `Value` cut to 256 bytes, `File`; ADR-0226 decision 10; BL-2878, published by BL-2773) and `PeerRefusedEvent` (a listener closed a connection unanswered for its peer, kind `peer_refused`: `ListenUrl`, `Scheme`, `Client`, `Reason` `wrong-virtual-machine` or `peer-unreadable`; a listener reports it through the default member `IConnectionListener.ReportRefusedPeersTo`, which the serving engine hands a report that publishes it; ADR-0218 amendment 1; BL-2865); no event carries a password,
  key or token. The fault plan: `IFaultPlan.FindAsync(FaultPoint, CancellationToken)` returning
  `ValueTask<FaultRule?>`, with `FaultPoint`, `FaultRule`, `FaultKind` and `FaultStage`. Both reach
  a server through `ExchangeContext.Events` and `ExchangeContext.Faults`, whose defaults
  `DiscardingSurlEventPublisher` (publishes nothing, asks for no bytes) and `EmptyFaultPlan`
  (finds nothing) keep every server as it was. Test doubles: `RecordingSurlEventPublisher`
  (keeps every event in order, stamps nothing, safe under concurrent publishes) and
  `ScriptedFaultPlan` (the first given rule whose stage and set scope attributes equal the
  point's, ordinally; never spends `Times`; records every point asked). `Surl.Core`'s
  `SurlEventStream` and `FaultPlan` implement them (BL-787, BL-792).

- The graceful cut of a datagram flow (ADR-0188, amendments 5 and 6; BL-1801, BL-1815): a datagram server whose
  connections have a graceful close of their own implements `IGracefulCutDatagramProtocolServer` (today HTTP/3's, DNS
  over QUIC's, WebTransport's and `Surl.Composition`'s `dns` datagram router). Its default member
  `ClosesCutFlowsGracefully(ListenUrl)` answers `true`; one that also serves a protocol with no close answers `false`
  for that listen URL (the router, for plain UDP DNS). Under a `close=graceful` drop with `after-bytes` on a listen URL
  it answers `true` for, the engine hands it an `IGracefullyCutDatagramFlow`: once `IsCut`,
  `SendAsync` discards, and the server closes its connection. Every datagram that closes a connection, and each repeat,
  goes through `SendClosingDatagramAsync`, which counts and discards nothing. `Surl.Quic`'s `QuicApplicationConnection` does this for any protocol over QUIC.

- Command-stage delay and drop (ADR-0141; BL-901): `IIdleClock` (`Pause`, `Restart`) reaches a
  server as `ExchangeContext.IdleClock`, default `NoIdleClock.Instance` (does nothing); the engine
  sets the exchange's own. `CommandStageFaults.FindAndApplyAsync(context, connection, point, target)`
  asks the plan and applies a `Delay` (hold `ms` on the context's clock with the idle clock paused)
  or a `Drop` (`IConnection.Abort()`), each noted and published once as a `FaultAppliedEvent`, and
  hands any other kind back. An overload without a connection (ADR-0141 amendment 1) leaves ending a dropped exchange to the caller, as the HTTP servers do. `RecordingIdleClock` is its test double. `ReportedListenUrl.Format` is
  the listen URL as the instance reports it, for events and a rule's `listener`.
- The hold's watch for the client leaving (ADR-0141 amendment 2; BL-1529): `IConnection.WatchForPeerCloseAsync(maxBufferedBytes, token)` reads ahead into a bounded buffer and returns a `PeerWatchOutcome` (`NotWatched`, `PeerClosed`, `PeerReset`, `BufferFull`); read-ahead bytes come back first from the next `ReadAsync`. The default member returns `NotWatched` at once, so a connection that cannot watch holds its full delay. The connection overload of `CommandStageFaults.FindAndApplyAsync` races a `Delay` against it and ends the hold at `PeerClosed` or `PeerReset` (noting `Exchange <id>: the client closed|reset the connection during the hold by fault rule <id>.`), restarting the idle clock either way. `InMemoryConnection` watches its script (`peerResetsWhenExhausted` scripts a reset; a script that half-closes, the default, ends a hold at once, so a test of a full-length hold passes `peerHalfClosesWhenExhausted: false`).

- The seedable identifier source (ADR-0124, decision 6; BL-851): `IIdentifierRandom.NextBytes`,
  for non-secret generated identifiers only - never keys, nonces, challenges, salts or tokens. It
  reaches a server through `ExchangeContext.Identifiers`, whose default, the internal
  `RandomNumberGeneratorIdentifierRandom`, draws from `RandomNumberGenerator`, so every server
  behaves as before. `Surl.Core` holds the public sources: `CryptographicIdentifierRandom` and
  `SeededIdentifierRandom`.

- The datagram flow's test double (ADR-0082, decision 5): `InMemoryDatagramFlow` hands a
  server its first datagram and then the client's datagrams one per receive (given up front,
  or delivered with `DeliverFromClient` while the server runs), records every datagram sent
  in `SentDatagrams`, and waits past the end until cancelled or disposed. The HTTP/3 server's
  tests use it; TFTP's tests keep their own `ScriptedDatagramFlow` (BL-037, in
  `Surl.Protocol.Tftp.UnitTests`), whose silences advance a fake clock.

This library references nothing. Never construct a `Socket`, `TcpListener`, `UdpClient` or
`SslStream` here. `SurlExitCode` reuses upstream curl's `CURLE_*` number wherever a
server-side meaning carries over; add values, never renumber one. Every contract lands
with an ADR, and a change to one touches every protocol server, so contracts land first
and the protocols fan out after.

- The decrypted-bytes contract (ADR-0169, decisions 2 and 3; BL-1266): `ExchangeBytesLayer` (`Wire` = 0,
  `Decrypted`, `Decoded`), `ExchangeBytesEvent.Layer` (default `Wire`) and `StreamId` (default `null`), and
  `IDecryptedBytesSink` (`Received`, `ReceivedFramePayload`, `Sent`) on `ExchangeContext.DecryptedBytes`, default
  `DiscardingDecryptedBytesSink.Instance`. `ReceivedFramePayload` (BL-1762; default: calls `Received`) takes a frame
  payload read out of a stream whose bytes are also reported through `Received`, so it is not the stream's next bytes.
  `Surl.Core`'s `ServingEngine` sets its own sink, which notes each chunk in
  the exchange log (received bytes redacted when the server redacts) and, while the publisher wants bytes, publishes
  it unredacted as an `ExchangeBytesEvent` with its layer and stream. The sink is called by `Surl.Dtls`'s
  `DtlsServerSession` (application-data plaintext), `Surl.Quic`'s `QuicServerConnection` (`DATAGRAM` payloads) and
  `QuicStream` (`STREAM` data), and `Surl.Http3`'s `Http3RequestStreamServer` (the decoded request header list) and
  `Http3RequestStream` (the decoded response header list, and `DATA` payloads both ways). The `coaps`, `webtransport`,
  DNS-over-QUIC and `Surl.Protocol.Http` HTTP/3 servers (`Http3ProtocolServer`, `Http3GatewayUpstreamTestCaseServer`)
  hand the context's sink to their DTLS or QUIC options; the HTTP/3 request stream classes get it from the context.

- What an event says about itself (ADR-0171; BL-1283): `SurlEvent.ExchangeId`, `Scheme` and `Account` (virtual, `null` on
  the base; a record overrides what it has, so `ExchangeStartedEvent`, `ExchangeEndedEvent` and `ExchangeBytesEvent` take a
  `long?` exchange ID), `KindName` (type name without `Event`, snake_case) and `WriteMembers(ISurlEventMemberWriter)`
  (`Text`, `Number`, `Flag`, `Choice`, `Bytes`, named by property name). `SurlEventMemberTests` fails when a record leaves
  a public property unwritten or shadows a fact instead of overriding it.

- `HttpWithheldHeaderNames` (BL-1712): the one list of the HTTP header fields whose values surl withholds
  (ADR-0182): `Credentials` (`Authorization`, `Proxy-Authorization`), `ApiKeysAndSessionTokens` (five) and
  `All`. `Surl.HttpMessage`'s request head redactor, `Surl.HttpServing`'s `HttpExchangeRedaction` and
  `Surl.Authentication`'s withheld Signature Version 4 canonical request read it, and so does `Surl.Http2`'s
  `Http2RequestBytesRedactor` (`Credentials`, plus `ApiKeysAndSessionTokens` for gRPC, DNS over HTTPS, the
  HTTP proxy and the SOCKS tunnel; BL-1717, BL-1759, BL-1760) and `Surl.Http3`'s `Http3RequestBytesRedactor`
  (`Credentials`, plus `ApiKeysAndSessionTokens` for WebTransport; BL-1718). The HTTP proxy also masks all
  seven in its tunnelled text lines (and the API keys and session tokens in its HTTP/1.x request heads), and
  the SOCKS tunnel masks them in its text lines too (BL-1760); both use `Surl.LineProtocol`'s
  `TunnelPasswordAndCredentialHeaderLineRule`, which reads `Credentials` and `ApiKeysAndSessionTokens` from here
  (BL-1767).
- The received-bytes redaction contract (ADR-0182, decision 6; BL-1418): `IExchangeBytesRedactingServer.CreateRedactor(ExchangeRedactionContext)`
  returns an `IReceivedBytesRedactor` (`Redact`, `ObserveSent`, `Flush`), and `LineBytesRedactor` serves line protocols through an
  `ILineRedactionRule`, holding at most 64 KiB. It ends a line at CR LF; created with `endsLineAtBareLineFeed` (the FTP and
  NATS servers, whose readers do), it ends one at a bare line feed too, and writes each line end as it arrived (ADR-0182,
  amendment 31; BL-1761). Many protocol servers implement `IExchangeBytesRedactingServer`: the FTP,
  SMTP, IMAP, POP3 and NATS servers return a `LineBytesRedactor` with their own rule, others an `IReceivedBytesRedactor`
  of their own or of a shared library (gRPC's is `Surl.Http2`'s `Http2RequestBytesRedactor`), and `Surl.Composition`'s
  wrapping servers hand on a redactor too. `Surl.Core`'s `ServingEngine` writes the redacted bytes to the exchange log
  and feeds the event stream the bytes as received; a server that does not implement it is logged byte for byte.
  `IStreamReceivedBytesRedactor` (ADR-0182, amendment 21; BL-1762) adds `RedactStream(streamId, received, output)`,
  which holds nothing back: the engine keeps one per exchange for the decrypted bytes of its streams.
  `IDecodedTextReceivedBytesRedactor` (ADR-0182, amendment 22; BL-1773) adds `RedactDecodedText(decodedText, output)`,
  which holds nothing back: the engine calls it for received `Decoded` text, so a redactor never guesses from the first
  bytes which it was given. `IStreamlessAndFramePayloadReceivedBytesRedactor` (ADR-0182, amendment 37; BL-1788) adds
  `RedactStreamlessBytes(received, output)` and `RedactFramePayload(payload, output)`, which hold nothing back: the
  engine calls them for received `Decrypted` bytes with no stream ID and for `ReceivedFramePayload` pieces. `Surl.Http3`'s
  `Http3RequestBytesRedactor` implements all three.
- The shared-store contract (ADR-0200, decision 2; BL-2467): `ISurlStore` (name, `Dependencies`, `LoadsAfter`, `Agreements`,
  `FolderName`, reset, snapshot, load, save, and `Instance`, which defaults to the store itself), `StoreSnapshot` (the bytes
  held and its own restore), `StoreLoadContext` (the store's `IStoreFolder` and the read-only `.surl` root), `StoreAgreement`
  and `StoreLoadException`. `IStoreFolder` is the seam a store persists through (relative `/`-separated paths that cannot
  leave the folder, `ArgumentException` otherwise); `InMemoryStoreFolder` is its test double. `Operations` (BL-2477, default: none)
  describes the store's seed, read and list operations as data: `StoreOperation` (name, `StoreOperationKind`, description,
  `StoreArgument`s of a `StoreArgumentType`, and `RunAsync`, which writes its result through an `IStoreResultWriter`;
  `JsonStoreResultWriter` is the one JSON writer, BL-2499; the optional init-only `CheckArguments`, BL-2528, refuses
  arguments that can be judged without running, so `--seed` refuses before any seed runs). A host checks the arguments it was given with
  `StoreArgumentValues.Check` (typed `StoreArgumentValue`s) or `.Parse` (command-line text), which refuse with
  `StoreArgumentException`; `StoreNotFoundException` and `StoreOperationRefusedException` are the other two refusals a
  host raises, so every host refuses alike. A store is keyed by a `StoreName` (snake_case ASCII, 1 to 32 characters; the
  thirteen `StoreKind` names are well-known and `StoreKind` never grows, so a new store never needs a member here) and
  publishes its changes under a `StoreChangeName` (`StoreChange` converts to it). A new store implements `ISurlStore` in
  its own project and is registered in `Surl.Composition`'s `StoreRegistry`; nothing here lists the stores.
- The sent-bytes redaction contract (ADR-0182, amendment 38; BL-2787): `ISentBytesRedactor.RedactSent(sent, output)` (a connection's sent bytes, called by `Surl.Core`'s `RedactingExchangeLog` after `ObserveSent`), `IStreamSentBytesRedactor` (`RedactSentStream`, `RedactSentFramePayload`, for a stream's sent bytes through `EventPublishingDecryptedBytesSink`), `IDecryptedBytesSink.SentFramePayload` (default: `Sent`) and the stream ID on `IStreamlessAndFramePayloadReceivedBytesRedactor.RedactFramePayload`. A redactor that is none of these is logged as before. Used so the log holds no body of a path the OpenID provider claims.

- The stream upgrade seam (ADR-0219 decision 5; BL-2792): `ITlsStreamUpgrader.UpgradeAsync(transport, listenUrl, token)` runs the server TLS handshake over a duplex `Stream` that is not a socket and returns a `TlsUpgradeResult` (secured stream, `TlsSession`, a `SendCloseNotifyAsync` delegate). `Surl.Networking`'s `TlsStreamUpgrader` implements it; `Surl.TunnelIp` calls it for a connection inside a WireGuard tunnel.

- `PrivacyPassEvent` (ADR-0224 decision 6; BL-2810): a Privacy Pass issuer or origin sent a challenge, issued a token, refused a request, or accepted or refused a token. `ExchangeId`, `Action` (`PrivacyPassAction`), `Path`, `KeyId` (public, upper-case hexadecimal) and `Reason`; no nonce, token, signature or private key. Kind `privacy_pass`; `SurlEventKind.PrivacyPass` in `Surl.Api`.

- `WebSocketSubprotocolEvent` (ADR-0225 decision 5; BL-2876): a WebSocket upgrade chose a subprotocol, or a subprotocol session received or sent a message. `ExchangeId`, `Scheme` and `Account` (overridden), `Phase` (`WebSocketSubprotocolPhase`: `Negotiated`, `ReceivedMessage`, `SentMessage`; named `Phase`, not `Kind`, because the control JSON's `Choice("Kind")` is the fault kind), `Subprotocol` (empty when none chosen), `Offered` (`Negotiated` only, else `null`), `MessageType`, `MessageId` and `Text` (redacted by the publisher); no frame bytes. Kind `web_socket_subprotocol`; `SurlEventKind.WebSocketSubprotocol` in `Surl.Api`. BL-2764 publishes it.

- `DpopEvent` (ADR-0223 decision 7; BL-2823): the HTTP server judged a DPoP proof or the token presented with it, or sent a nonce. `ExchangeId` (overridden), `Action` (a string, in snake_case: `DpopEvent.ProofAccepted`, `ProofRefused`, `TokenRefused`, `NonceIssued`, `TokenBound`; written with `Name`, so the control JSON's `action` member carries it), `Path`, `Thumbprint` (the proof key's RFC 7638 thumbprint, public; empty before a proof has a key) and `Reason` (ADR-0223 decision 3's names, or `bearer-not-allowed`, `token-unknown`, `token-key-mismatch`); no proof, token, nonce, `jti` or signature. Kind `dpop`; `SurlEventKind.Dpop` in `Surl.Api`. `TokenBound` is published by the provider (BL-2822); `token-expired` waits for a session that can tell expiry from an unknown token.

- `WebSocketOpenedEvent` (ADR-0227 decision 4; BL-2880): a WebSocket was opened, on HTTP/1.1, HTTP/2 or HTTP/3. `ExchangeId`, `Scheme` and `Account` (overridden), `HttpVersion` (`1.1`, `2` or `3`), `Path` and `Subprotocol` (empty when none chosen). Kind `web_socket_opened`; `SurlEventKind.WebSocketOpened` in `Surl.Api`. BL-2780 and BL-2781 publish it.
