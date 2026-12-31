# Surl.Networking.UnitLibrary

The production transports behind the seams in `Surl.Protocol.Abstractions`: accepting TCP
and Unix domain socket connections and UDP datagrams on the addresses a listen URL names;
server-side TLS on those connections (certificates and keys, client-certificate
verification for upstream curl's `--cert`, ALPN) through `SslStream`, or through
`Surl.TlsSrp` or `Surl.Tls13Stream` in the cases below; FTP data connections; and a
proxy's connections to origins. No proxy protocol server is here: the HTTP `CONNECT` and
HTTPS proxy is `Surl.Protocol.HttpProxy`, and the SOCKS4, SOCKS4a, SOCKS5 and SOCKS5h
proxy is `Surl.Protocol.Socks`.

This is the only project that constructs `Socket`, `TcpListener`, `UdpClient` or
`SslStream`. Keep that code as thin as it can be, so that everything above it stays
testable without a network. It references `Surl.Protocol.Abstractions.UnitLibrary` and no
protocol server.

## What is here

- `TcpConnectionListener` (public) - `StartAsync(ListenUrl, CancellationToken)` binds every
  address a listen URL names on one port and implements `IConnectionListener`. Bind and
  resolution failures are thrown as `ListenerBindException` carrying a
  `ListenerBindFailure`; this project never picks a `SurlExitCode` (ADR-0004, section 6).
- The decisions behind it, fast-tested with no socket (ADR-0004, section 8):
  `ListenAddressResolver` (IP literal or every resolved address), `ListenerBinder` (one
  port across every address, all-or-nothing, port 0 retried when a later address finds it
  taken), `BindFailureClassifier` (`SocketError` to `ListenerBindFailure`),
  `AcceptRace<TAccepted>` (accept from several listening sockets, lose nothing on cancel or
  stop), `AcceptFailureClassifier` (which accept failures belong to one client) and
  `StreamConnection` (the `IConnection` state rules over any `Stream`).
- Accept failures (ADR-0022, BL-057). `AcceptRace` absorbs an accept that failed for one
  client - `ConnectionReset`, `ConnectionAborted`, `HostDown`, `HostUnreachable`,
  `NetworkUnreachable`, or an `AcceptedSocketLostException` (accepted, but gone before
  `NoDelay` and its endpoints could be read; the socket is already released) - and accepts
  again. Any other `SocketException` is `IOException`, so `TcpConnectionListener.AcceptAsync`
  throws only when the listening socket itself failed, on cancellation, or after disposal.
  Every connection dropped this way, or accepted as the listener stopped, is reported through
  `ReportDroppedConnectionsTo` and the engine notes it (ADR-0022 Amendment 1, BL-2984).
- The members of `TcpConnectionListener` and `SocketTransportControl`, which touch a socket, are fast-tested
  on `127.0.0.1` (and `[::1]` where the machine has it), port 0. The `SocketException` arms of a client that reset after accept
  (`DescribeAccepted`, `TransportOfAccepted`, `RefuseToLinger`, the Unix and VM `RemoteEndPointOf`) go through
  `AcceptedSocketReading`, which takes the socket call as a delegate; `AcceptedSocketReadingTests` make it throw,
  on every platform (BL-2947). Only `NativeSocketCall` stays excluded: it is the Linux C library call.
- An IPv6 listening socket is IPv6-only on every platform, so `[::]` never also claims IPv4.
- Lingering close (ADR-0021, BL-056). `StreamConnection.DisposeAsync`, after FIN, reads and
  discards what the client still sends - from the raw transport, below any TLS - until it
  half-closes or resets or `StreamConnection.LingeringCloseTime` (2 s, on the injected
  `TimeProvider`) passes, so bytes the server never read do not turn the close into a
  reset. A close_notify or flush that fails within `GracefulCloseTime` still has FIN sent after
  it, and the discarding follows (BL-3014). `CompleteWritesAsync` still throws to its caller. Not after `Abort`, a
  handshake that did not finish or a close that ran out of `GracefulCloseTime`, and not when
  FIN could not be sent.
- `UdpDatagramListener` (public) - `StartAsync(ListenUrl, CancellationToken)` binds every
  address a listen URL names on one UDP port, the same way, and implements
  `IDatagramListener`. `DatagramDemultiplexer` reads the listen sockets and sorts datagrams
  by (listen socket, remote endpoint): a known peer's datagram goes to its flow, a new
  peer's opens a `DemultiplexedDatagramFlow`. A flow's `MoveToNewLocalPortAsync` binds a
  fresh ephemeral port on the listen address (RFC 1350's new transfer identifier); from then
  on the flow reads that socket itself, drops other endpoints' datagrams, and what its peer
  still sends to the listen port is dropped without opening a new flow. At most 64 opened
  flows wait for `AcceptFlowAsync` and 64 datagrams wait in a flow's listen-port inbox;
  beyond that datagrams are dropped, as a full socket buffer drops them. Disposing the
  listener stops new flows, but the listen sockets close only once no flow handed out still
  sends from them. `ConnectionReset` on a receive (Windows' report of an ICMP
  port-unreachable) is skipped; any other receive failure on a listen socket ends
  `AcceptFlowAsync` with `IOException`.
- QUIC over UDP (ADR-0082, decisions 5 and 6; BL-381). A QUIC connection rides one
  `UdpDatagramListener` flow, one per remote endpoint (curl never migrates and the server
  disables migration), so the listener needs nothing QUIC-specific; a flow counts as one
  connection against `--max-connections` and `--max-connections-per-address`, which
  `Surl.Core`'s serving engine enforces, refusing through the server's
  `IDatagramRefusalWriter` and noting the refusal outside any exchange (ADR-0028).
  `UdpDatagramListenerConnectionLimitTests` drive the engine over this listener on fake sockets
  to show it, which is why `Surl.Networking.UnitTests` references `Surl.Core.UnitLibrary`.
  `SharedPortListenerPair` (public) - `StartAsync(ListenUrl, ServerTlsSettings?, CancellationToken)`
  binds a `TcpConnectionListener` and then a `UdpDatagramListener` on the same addresses and the
  port the TCP one got (an `https` listen URL serving HTTP/3). With port 0 a taken UDP port
  releases both and the pair is tried again, up to `MaxBindAttempts` (2048, enough to cross Windows' adjacent excluded UDP blocks, since rebinding walks consecutive TCP ports; BL-1088) times in all; any other
  UDP failure, or a taken UDP port with a fixed port, releases the TCP listener and is thrown as
  the `ListenerBindException` it was. The UDP listener's listen URL names the shared port as its
  port. Fast-tested over fake starts; `SharedPortListenerPairLoopbackTests` bind `127.0.0.1:0`.
- Unix domain sockets (ADR-0094, decisions 3, 5 and 6; BL-547). `UnixSocketConnectionListener`
  (public) - `StartAsync(ListenUrl, ServerTlsSettings?, CancellationToken)` listens on the
  listen URL's `UnixSocket`: a socket file, or on Linux an abstract name. Refused before any
  socket is made, by `UnixSocketBindRules` (fast-tested on every platform's arm): an abstract
  name off Linux (`AbstractUnixSocketUnsupported`), a path or name past `sun_path` in UTF-8
  bytes - 107 on Linux and Windows, 103 on macOS (`UnixSocketPathTooLong`), anything already at
  the path, never deleted (`AddressInUse`), and a directory that is not there
  (`AddressNotAvailable`). The file is made `0600` between bind and listen off Windows, and
  deleted at stop only while its write time is still the one the bind gave it. The bind goes
  through `UnixSocketFileEndPoint`, because `Socket.Dispose` deletes the file of a socket bound
  to a `UnixDomainSocketEndPoint` whatever stands there by then. Each connection's local
  endpoint is the listener's `UnixDomainSocketEndPoint`; a client that bound no name (curl) is
  `UnnamedUnixSocketPeer.Instance`. No `NoDelay` (it does not exist on `AF_UNIX`). The members
  touching the socket or file are covered by
  `UnixSocketConnectionListenerTests`, fast tests on a socket file under `Path.GetTempPath()`; `MakeOwnerOnly` (seams `isWindows` and `setMode`) and `AcceptOrDropClient` (seam `accept`) are reached on every platform by `AcceptedSocketReadingTests` (BL-2947).
- Windows named pipes (ADR-0217, decisions 4 to 6 and 8; BL-2693). `NamedPipeConnectionListener`
  (public) - `StartAsync(ListenUrl, ServerTlsSettings?, CancellationToken, TimeProvider?, Random?)`
  listens on the listen URL's `NamedPipe`. `NamedPipeBindRules` (fast-tested on every platform) decides
  that every platform but Windows is refused `NamedPipeUnsupported` before any pipe is made (an
  internal overload takes `isWindows`, so the arm is tested everywhere), names `*` as `surl-` and 32
  hex digits from the instance's `Random` (retried up to 5 times when the name is taken), and maps a
  refused first instance to `AddressInUse` (`UnauthorizedAccessException` or `IOException`, which is what
  `FILE_FLAG_FIRST_PIPE_INSTANCE` yields) or `NamedPipeNameInvalid` (`ArgumentException`). Every instance is
  `PipeOptions.Asynchronous | CurrentUserOnly` (first also `FirstPipeInstance`; `CurrentUserOnly` grants the
  process token's owner, which is `BUILTIN\Administrators` rather than the user when the process is elevated), `MaxAllowedServerInstances`,
  64 KiB buffers (with none a write waits for the other end to read). One instance waits; the next
  is created before an accepted one is handed out, and when the system refuses one the next
  `AcceptAsync` retries every 50 ms on the `TimeProvider`. `ListenUrl` carries the resolved name and
  `BoundEndPoints` and each connection's remote and local end point are a `NamedPipePeer`. A pipe has no
  half-close, so `NamedPipeTransportControl.ShutdownSend` does nothing and the client sees the end of the
  stream when the connection is disposed (after the lingering read, at most 2 s). `NamedPipeConnectionListenerTests`:
  the refusals are fast tests everywhere, the real-pipe tests are `[OSCondition(OperatingSystems.Windows)]`. No read
  of an accepted instance is ever cancelled (BL-3012): .NET's conformance tests declare a `PipeStream`
  unusable after a cancelled read, so `ConnectionOver` reads it through `UncancelledReadStream`; a
  close with a read unfinished still ends the client's stream (`NamedPipeCancelledReadTests`).
- Hyper-V sockets and vsocks (ADR-0218, decisions 3 to 6 and 8; BL-2698). `VmSocketConnectionListener`
  (public) - `StartAsync(ListenUrl, ServerTlsSettings?, CancellationToken, TimeProvider?)` listens on the
  listen URL's `VmSocket`. It makes `new Socket((AddressFamily)34, Stream, (ProtocolType)1)` for Hyper-V and
  a vsock made by `VsockSocketFactory` instead (the .NET constructor refuses `AF_VSOCK` 40; the C library's `socket(2)` makes the descriptor through `NativeSocketCall`'s `LibraryImport`, and `new Socket(SafeSocketHandle)` wraps it; ADR-0218 amendment 2; BL-2867) - the numbers are constants of `VmSocketBindRules` - and
  binds through `VmSocketEndPoint`, which writes and reads `SOCKADDR_HV` (36 bytes) and `sockaddr_vm` (16 bytes)
  itself, the family passed as a value so the fast tests pin the bytes on every platform. `VmSocketBindRules`
  (fast-tested everywhere) refuses a Hyper-V socket off Windows and a vsock off Linux (`VmSocketUnsupported`; an
  internal overload takes `isWindows`, `isLinux` and the socket factory), maps a failed create or bind to
  `VmSocketFamilyUnavailable`, `AddressInUse`, or, for Hyper-V, `VmSocketServiceNotRegistered` whatever the exact error,
  and closes unanswered the connection of any peer but the VM an endpoint names by GUID (or of a peer it cannot read),
  reporting each through `IConnectionListener.ReportRefusedPeersTo`, which the serving engine turns into a `PeerRefusedEvent`
  (`wrong-virtual-machine` or `peer-unreadable`; ADR-0218 amendment 1; BL-2865); the internal `ReadPeersWith` lets the fast tests give it a peer.
  `VmSocketBindRules.ResolveBound` gives the listener's `ListenUrl` a vsock `*` port as the system chose it (BL-2847).
  Each remote end point is a `VmSocketPeer`. The connection limits are the serving engine's. Only the real Hyper-V
  tests are Windows-only and are Inconclusive where the family or service is unavailable; the vsock tests on Linux (`VmSocketConnectionListenerTests`, `[OSCondition(OperatingSystems.Linux)]`, `Integration`) are Inconclusive when the bind is refused `VmSocketFamilyUnavailable` (no vsock in the kernel) or `AddressNotAvailable` (no `vsock_loopback` module, so the local CID cannot be assigned). A vsock endpoint hides its family from the socket (`VmSocketEndPoint` `hidesFamilyFromSocket`), so `LocalEndPoint` and `RemoteEndPoint` do not throw for a family the shim cannot convert.
- `SocketListenerFactory` (public) - implements `IListenerFactory` by delegating
  to `TcpConnectionListener.StartAsync` (or `UnixSocketConnectionListener.StartAsync` when the
  listen URL's `UnixSocket` is set, `NamedPipeConnectionListener.StartAsync` when its `NamedPipe` is, `VmSocketConnectionListener.StartAsync` when its `VmSocket` is) and `UdpDatagramListener.StartAsync`; it is what the
  composition root hands the serving engine. It holds only the optional `ServerTlsSettings`
  it passes to every connection listener and a `TimeProvider`. Its members are
  covered by `SocketListenerFactoryTests`, fast tests on loopback. Its `StartSharedPortListenersAsync`
  (an `https` listen URL with `--http3`) binds through `SharedPortListenerPair`, so a port-0 pair
  whose UDP port is taken is retried; `SharedPortListenerPairLoopbackTests` cover that too.
- Server-side TLS (ADR-0010). `ServerTlsSettings` (public; `Surl.Composition` makes at most
  one for each server start, so a process running several servers can hold several) holds the
  certificate every listener given it serves - re-imported through PKCS#12 by
  `ServerCertificateImport` so Schannel can serve it, so its key must be exportable - its
  intermediates, and the `--cacert` trust anchors; with anchors, every handshake requires a
  client certificate that `ClientCertificateVerifier` chains to exactly those anchors, with
  no revocation check and the time from the `TimeProvider`. A failed handshake's
  `TlsHandshakeException.Message` is fixed; why it failed is its `OperatorReason`, for the
  operator's log alone, and a refused client certificate is named by the handshake's own
  `ClientCertificateCheck` (ADR-0207 Amendment 5). `ThrowawayServerCertificate`
  (public) makes the certificate served without `--cert`. `TcpConnectionListener.StartAsync`
  takes the settings and gives each connection a `ServerTlsHandshake` with the ALPN IDs
  `TlsApplicationProtocols.ForListener` names for the listen URL (`h2` then `http/1.1` for
  `https`, `h2` then `http/1.1` for the extended `grpcs` (BL-2871), `http/1.1` for `wss`, or `h2` then `http/1.1` for a `wss` listen URL with `ListenUrl.OffersHttp2` (`--ws-extended-connect h2`, ADR-0227 decision 3), none otherwise; ADR-0081 decision 2), and an `https`
  listen URL with `ListenUrl.IsProxy` - the HTTPS proxy - offers `h2` then `http/1.1` too
  (ADR-0088 Amendment 9, which supersedes Amendment 2's `http/1.1`-only offer). `ServerTlsHandshakeHttpsProxyTests` shake hands as curl does with such a
  listener and serve one request through `Surl.Protocol.HttpProxy`, which is why
  `Surl.Networking.UnitTests` references that library. `StreamConnection.UpgradeToTlsAsync` runs it: a failed handshake is
  `TlsHandshakeException`, and a failed or cancelled one leaves the connection unusable, so
  disposing it writes nothing; `CompleteWritesAsync` on a secured connection sends
  close_notify before FIN.
- TLS over a stream that is not a socket (ADR-0219 decision 5; BL-2792). `TlsStreamUpgrader` (public, constructed with a listener's `ServerTlsSettings`) implements `ITlsStreamUpgrader` over `ServerTlsHandshake.ForListener`, so the certificate (`--cert` or the throwaway `--self-signed` one), ALPN IDs for the listen URL's scheme, TLS versions, client certificates and TLS-SRP are those of a socket listener. It returns the secured stream, the session and close_notify through `TlsCloseNotify` (also used by `StreamConnection`). `TlsStreamUpgraderTests` shake hands over `InMemoryDuplexStream`.
- TLS-SRP (ADR-0122 decision 5; BL-567). `ServerTlsSettings.ForTlsSrp(accounts, random, certificate)`
  makes settings whose `TlsSrpAccounts` is set. `certificate`, a `TlsSrpServerCertificate`, is
  optional (`null` by default): it signs the SRP key exchange, so without it only the unsigned
  suites are served and with it the certificate-signed ones too (ADR-0122 decision 2).
  `ServerTlsComposition.ComposeTlsSrp` in `Surl.Composition` passes one when `--cert` or
  `--self-signed` gives a certificate. Under these settings `ServerTlsHandshake` runs
  `Surl.TlsSrp`'s `TlsSrpServer` over the transport instead of `SslStream`, on every listener and
  every `UpgradeToTlsAsync`. The session is TLS 1.2, the agreed SRP suite (IANA numbers, as
  `TlsCipherSuite` has them), ALPN `http/1.1` or none, SNI, no client certificate, and
  `TlsSession.SrpUserName`. A `TlsAlertException` or an `IOException` (a client alert, the client
  closing) is `TlsHandshakeException`. `CompleteWritesAsync` sends close_notify through
  `TlsSrpStream.ShutdownAsync`. `StreamConnectionTlsSrpTests` replay upstream curl's recorded
  bytes, linked from `Cryptography/Surl.TlsSrp.UnitTests/Fixtures`. This is why the project
  references `Surl.TlsSrp.UnitLibrary`.
- The login judge (ADR-0165, decision 2; BL-1223). `StreamConnection.UseTlsLoginJudge` keeps an
  `ITlsLoginJudge`; `UpgradeToTlsAsync` passes it to `ServerTlsHandshake.AuthenticateAsync`, which
  wraps it in `TlsSrpLoginJudgeAdapter` for `TlsSrpServer`. An `SslStream` or TLS 1.3 handshake never
  calls it. `StreamConnectionTlsLoginJudgeTests` cover it.
- The peek and the read-ahead buffer (ADR-0113, decision 6; BL-734; ADR-0141 amendment 2, decision 2;
  BL-1530). `StreamConnection` keeps one transport read in flight, never cancelled, and the bytes it
  has read ahead in order. `PeekByteAsync` starts a one-byte read and waits for it up to `wait` on the
  injected `TimeProvider`; a byte arriving after the wait is kept for the next peek or read.
  `WatchForPeerCloseAsync(maxBufferedBytes, token)` reads ahead until the peer half-closes
  (`PeerClosed`), the read throws `IOException` (`PeerReset`; the faulted read stays, so the next
  `ReadAsync` throws it too, after the bytes read ahead) or `maxBufferedBytes` are held
  (`BufferFull`); cancelling the token throws `OperationCanceledException` and loses nothing. The
  next `ReadAsync` returns the read-ahead bytes first, in order.
- Which waiting reads a TLS upgrade accepts (ADR-0141 amendment 4; BL-2260). `UpgradeToTlsAsync`
  refuses (`InvalidOperationException`) while any `ReadAsync`, `PeekByteAsync`,
  `WatchForPeerCloseAsync` or `WriteAsync` call has not completed. It accepts the transport read
  left by an ended (cancelled or `BufferFull`) watch, or by a timed-out or cancelled peek (also
  after a cancelled `ReadAsync` that waited on it), whether that read is still waiting or has
  finished. The handshake then gets a `ReadAheadPrefixStream`: the read-ahead bytes, then that
  read's bytes, then the transport, which is not read while that read is outstanding, so the
  ClientHello arrives whole. If that read ends at a half-close or fails (a reset, an abort), the
  handshake is `TlsHandshakeException`; cancelling the handshake while it waits for that read is
  `OperationCanceledException`; either way the connection is unusable. The internal
  `ReadAheadCompletion` completes when an untaken read has finished, without taking its bytes, so a
  test can wait until a timed-out peek's read has finished (BL-2203). `DisposeAsync` waits for an
  untaken read (within the lingering time) before discarding, unless a handshake took it over.
  `StreamConnectionPeekTests` and `StreamConnectionWatchTests` (a scripted stream: bytes then FIN,
  bytes then reset; real handshakes over `InMemoryDuplexStream`) cover it.
- Cancelled reads of an `SslStream` (BL-3011). .NET does not say an `SslStream` may be read again
  after a cancelled read, and its own stream conformance tests declare that it may not, so no
  `SslStream` this library hands out is ever cancelled: `UncancelledReadStream` ends the caller's
  wait, lets the read go on and gives its bytes to the next call. `StreamConnection` puts it around
  the stream its upgrade returns, `TlsStreamUpgrader` around the stream it returns, and
  `SocketOriginTlsConnector` around its own; `DisposeAsync` waits for an unfinished read, within the lingering time, before it
  discards below TLS; however that read ends, only the transport's own end stops the discarding
  (BL-3014: on macOS a read still pending when close_notify is sent can end with 0 bytes). `TlsClientConnection` hands out its `SslStream` bare: the LDAP client on it
  disposes it rather than read again. `UncancelledReadStreamTests` and `CancelledSecuredReadTests`
  cover it.
- TLS minimums (ADR-0006, section 4; BL-048). `ServerTlsSettings.AcceptedVersions` is a
  `TlsVersionRange` (public): a lowest and a highest of TLS 1.0, 1.1, 1.2, 1.3, TLS 1.2 to
  1.3 by default; a lowest above the highest is `ArgumentException`.
  For `SslStream` only (`ServerTlsSettings.CreateAuthenticationOptions`): the handshake enables
  the range's `AcceptedProtocols`, refuses renegotiation (`AllowRenegotiation = false`) and never
  sets `CipherSuitesPolicy`, so its cipher suites are the operating system's. TLS-SRP ignores
  `AcceptedVersions`: it is TLS 1.2 only, with `Surl.TlsSrp`'s SRP suites, and `TlsSrpStream`
  answers a renegotiation attempt (a handshake record after the handshake) with a
  `no_renegotiation` warning. The hand-built `Tls13ServerStream` is TLS 1.3, which has no
  renegotiation, with `Surl.Tls13`'s cipher suites; it serves only when the range includes
  TLS 1.3, and the range's `Lowest` decides which ClientHellos it takes (the TLS 1.3 bullet
  below). The head timeout is the caller's: `Surl.Core` passes `UpgradeToTlsAsync` a token
  cancelled at `ExchangeLimits.HeadTimeout` and writes the log note.
  `Foundation/Surl.Networking.UnitTests/Fixtures` holds the upstream curl recordings showing its
  defaults complete with renegotiation off.
- The user's intermediate store on Windows (ADR-0208, ADR-0238). `SslStreamCertificateContext.Create` keeps a served
  chain's intermediates in `Cert:\CurrentUser\CA`, and Schannel sends them only from a store. `IntermediateStoreLeases`
  (public) adds the missing ones itself, before that call, with a friendly name (`ServedIntermediateMark`) naming who
  serves them (`ServedIntermediateOwner`: process id, start time, leases id); the last owner to stop removes the entry,
  and after a forced end the next start of a server with a chain does. An entry without that name is the user's.
  `CurrentUserIntermediateStore` is the real store, under a named mutex; `IUserIntermediateStore` is the seam.
- Reading the TLS option files (ADR-0010, sections 3 and 5), at startup before any listener
  binds. `ServerCertificateFileLoader.Load` reads `--cert` as `ServerCertificateFormat`
  `Pem`, `Der` or `P12` and `--key` as `ServerKeyFormat` `Pem` or `Der`, with `--pass`, into a
  `LoadedServerCertificate` (certificate with an exportable key, intermediates in file
  order) for `ServerTlsSettings`; `ServerPrivateKeyImport` joins the key (PKCS#8, encrypted
  PKCS#8, PKCS#1, SEC1) and refuses any key but RSA 2048+ and ECDSA P-256/384/521.
  `ClientTrustAnchorFileLoader.Load` reads `--cacert` (PEM blocks or one DER certificate).
  Every failure is `TlsFileLoadException` carrying a `TlsFileLoadFailure` -
  `ServerCertificateUnusable`, `CaCertificateNotFound`, `CaCertificateUnreadable` - which
  `Surl.Composition`'s `ServerTlsComposition.DescribeTlsFileFailure` maps to
  `CertificateProblem` (58), `FailedInit` (2) and `CaCertificateBadFile` (77); `EchKeyUnusable` (below) has no case there
  yet, so it would take the server certificate's message with 58 (BL-3106). Parsing the
  `--cert-type`/`--key-type` words and refusing `--key` with `P12` is the command line's job;
  the loader takes the enums. Tests write generated certificates and keys under
  `Path.GetTempPath()` (`TemporaryTlsFiles`).
- Encrypted Client Hello (ADR-0240; BL-3104). `EchKeyFileLoader.Load` (public) reads an `--ech-key` file (RFC 9934: one
  PKCS #8 `PRIVATE KEY` block holding an X25519, X448, P-256, P-384 or P-521 key, then one `ECHCONFIG` block whose suites use any RFC 9180 KDF and sealing AEAD) into the `EchServerKey`s it serves; every failure is a
  `TlsFileLoadException` with `EchKeyUnusable`, and no message holds key material. `ThrowawayEchKey.Create` (public) makes
  one for a public name from an injected `RandomNumberGenerator`. `ServerTlsSettings.EchKeys` holds them (empty unless
  set). With any, and settings that can serve the hand-built stream (below), `ServerTlsHandshake` gives, on every
  platform, a ClientHello that carries `encrypted_client_hello` and offers TLS 1.3 to
  `Tls13ServerStream`; every other hello takes the path it takes without keys. `ServerTlsHandshakeEchTests` shake hands
  with a scripted ECH client (`UnitTestEchClient`).
  Except on a TLS-SRP listener, `ServerTlsHandshake` reads the first record (`ClientHelloPeek`) of every handshake, so
  `TlsSession.EchOutcome` (ADR-0240 decision 9) is true on either stream: `Accepted`, with `EchOuterServerName` the
  outer SNI, when the hand-built stream went on with the ClientHelloInner; `Rejected` for any other offer, GREASE and
  an offer to a listener without keys included; `NotOffered` when no offer was seen (TLS-SRP, or a ClientHello split
  over several records). QUIC and DTLS sessions do not set it. This is why the project references `Surl.Cryptography.Hpke`.
  On 2026-12-30 no command-line option sets `EchKeys` (BL-3105 and BL-3106), and QUIC does not take them (BL-3136).
- The TLS tests run real `SslStream` handshakes over `InMemoryDuplexStream` (test project)
  with certificates made by `CertificateRequest`, so they are fast tests on every platform;
  `TcpConnectionListenerTlsTests` (Integration) repeats one over a loopback socket.
- FTP data connections (ADR-0052, decisions 5, 6 and 9; BL-175). `SocketDataConnectionOpener`
  (public, constructed with the control listener's `ServerTlsSettings` and an optional
  `TimeProvider`) implements `IDataConnectionOpener`. `StartPassiveListenerAsync` binds the
  control connection's local address (as IPv4 when IPv4-mapped) on an ephemeral port and
  returns a `SocketPassiveDataListener`: its `AcceptAsync` hands out the first connection whose
  address is the control connection's peer (`DataConnectionPeer`, IPv4-mapped compared as IPv4),
  resets every other connection unseen and goes on waiting, is `TimedOut` at the timeout (on the
  `TimeProvider`), `Unreachable` when the listening socket fails, absorbs one client's accept
  failure through `AcceptRace` (ADR-0022), and stops listening once it has handed its
  connection out (a second `AcceptAsync` is `InvalidOperationException`). `ConnectActiveAsync`
  refuses (`Refused`) any target but the peer's address on port 1024 or above without
  connecting, is `TimedOut` at the timeout and `Unreachable` on a `SocketException`. Every data
  connection is a `StreamConnection` (lingering close included) whose `UpgradeToTlsAsync` uses
  the server's settings with no ALPN. A bind failure or a non-IP control end point is
  `Unreachable`. Only `SocketDataConnectionSockets` (behind `IDataConnectionSockets` and
  `IPassiveDataSocket`) touches a socket, covered by
  `SocketDataConnectionOpenerLoopbackTests` (fast, on loopback) and `AcceptedSocketReadingTests` (`TransportOfAccepted`'s reset arm); the rules are fast-tested over
  `FakeDataConnectionSockets`.
- All of that runs over `IDatagramSocket`, so the fast tests drive it with a fake; `UdpDatagramSocket`
  and the public `StartAsync` touch a socket and are covered by `UdpDatagramListenerTests`, fast tests on loopback.
- Proxy origin connections (ADR-0088, decision 2; BL-551). `SocketOriginConnector` (public,
  constructed with the `AllowedOriginRule` and an optional `TimeProvider`) implements
  `IOriginConnector`: it resolves the host with `Dns` (`HostNotFound` on failure or no
  address), keeps only the addresses the rule admits - resolving before checking, so DNS
  rebinding cannot pass the rule (`NotAllowed` when none is left, without connecting) - and
  connects to them in the resolver's order until one accepts; when all fail the last failure
  is reported, `Refused` for a refused connect and `Unreachable` for any other socket error.
  The timeout covers resolution and every connect (`TimedOut`); the caller's cancellation is
  `OperationCanceledException`. Each origin connection is a `StreamConnection` with no TLS of
  its own. `SocketOriginSockets` (behind `IOriginSockets`) makes the calls, reusing
  `SocketDataConnectionSockets.ConnectAsync`; the rules are fast-tested over
  `FakeOriginSockets`, and `SocketOriginConnectorLoopbackTests` are fast tests on real
  loopback sockets (a listener reached by `127.0.0.1` and `localhost`, a closed port, a
  `.invalid` name, a refused origin), which BL-551 asked for outside `Integration`.
- Outbound UDP flows (ADR-0216, decision 4; BL-2686). `SocketUdpOriginConnector` (public, constructed with the same
  `AllowedOriginRule` object as `SocketOriginConnector`, so it refuses the instance's own bound end points too, and an
  optional `TimeProvider`) implements `IUdpOriginConnector`: it resolves (`HostNotFound`), keeps the admitted addresses
  (`NotAllowed`; `OriginResolution` is the resolve-then-check both connectors share), and connects a UDP socket to the first
  that accepts (`Unreachable` when none does; never `Refused`, as connecting sends nothing). The timeout covers resolution
  (`TimedOut`). `SocketUdpOriginFlow` is the flow over that connected socket: it receives only the destination's datagrams,
  skips an ICMP error reported on a receive (`ConnectionReset` or `ConnectionRefused`), cuts a long datagram to the buffer,
  refuses a send over 65507 bytes, throws `ObjectDisposedException` on a send after disposal and returns -1 from a receive.
  `SocketUdpOriginConnectorTests` are fast tests on loopback port 0 over a fake resolver where the rule alone is tested.
- Outbound TLS connections to origins (ADR-0222, decision 4; BL-2805). `SocketOriginTlsConnector` (public, constructed with the same `AllowedOriginRule` object as `SocketOriginConnector`, optional extra trust-anchor certificates and an optional `TimeProvider`) implements `IOriginTlsConnector`: it resolves, admits and connects as `SocketOriginConnector` does (`OriginResolution` and `OriginTransportConnection.ConnectFirstAsync`, which both connectors share), then runs an `SslStream` client handshake (TLS 1.2 and 1.3, ALPN `http/1.1`, SNI `serverName`, no client certificate, no renegotiation, no revocation check) and returns a `StreamConnection` over it. `verifyCertificate: true` judges the certificate with `TlsServerIdentityCheck` (system roots or the given certificates, and it must name `serverName`); `false` accepts any. A refused certificate or failed handshake is `OriginConnectionFailure.TlsHandshakeFailed` (the message names the refusal, never bytes) and drops the transport; the timeout covers resolution, connects and the handshake. `SocketOriginTlsConnectorTests` run over in-memory pipes, with two loopback-socket cases.
- TLS client connections to an operator-named host (ADR-0149 decisions 5 and 11; BL-1068).
  `TlsClientConnector` (public, constructed with the extra trust-anchor certificates and an
  optional `TimeProvider`) resolves and connects as `SocketOriginConnector` does but with **no
  allowed-origin rule**, then returns a `TlsClientConnection` (`Stream`, `IsSecured`,
  `StartTlsAsync`): handshake at once (`ldaps`) or later on the open stream (StartTLS). TLS 1.2
  and 1.3 only, no client certificate, no renegotiation, no revocation check. `TlsServerIdentityCheck`
  accepts a certificate only when its chain builds to a system root or one of the given
  certificates (`X509ChainTrustMode.CustomRootTrust`) and it names the host; no option skips
  either. Failures are `TlsClientException` with a `TlsClientFailure` (`HostNotFound`, `Refused`,
  `Unreachable`, `TimedOut`, `UntrustedCertificate`, `CertificateNameMismatch`,
  `HandshakeFailed`); messages name host, port and reason, never bytes the caller sent. A failed
  or cancelled handshake drops the transport. Tests: `TlsClientConnectorTests`, over in-memory
  pipes with one loopback-socket case.
- TLS 1.3 where `SslStream` cannot serve it (ADR-0157 decisions 1 to 3 and amendment 1;
  BL-1147; for ECH offers see the Encrypted Client Hello bullet above).
  `ServerTlsHandshake` looks for TLS-SRP first: settings with `TlsSrpAccounts` go to
  `TlsSrpServer` and none of this applies. Otherwise, when `ITls13Support`
  (`PlatformTls13Support`: macOS only) says `SslStream` has no TLS 1.3 server, the settings serve
  a certificate and `AcceptedVersions` includes TLS 1.3, it chooses by the first record
  (`ClientHelloPeek`):
  - A parsed ClientHello whose `supported_versions` lists TLS 1.3 and nothing from SSL 3.0 to
    TLS 1.2 goes to `Surl.Tls13Stream`'s `Tls13ServerStream`.
  - On a listener limited to TLS 1.3 (`AcceptedVersions.Lowest` is TLS 1.3), every parsed
    ClientHello that lists TLS 1.3 goes to `Tls13ServerStream`, whatever else it lists. A parsed
    one that does not (one with no `supported_versions` included) gets a fatal
    `protocol_version` alert and the handshake is `TlsHandshakeException`.
  - Everything else goes to `SslStream` with the bytes read replayed by `ReplayedPrefixStream`,
    whose zero-length read returns at once while bytes remain (SslStream starts with one).
    Whether or not the listener is limited to TLS 1.3, that includes whatever `ClientHelloPeek`
    cannot parse, with no alert from this project first: another record type, a record over 16384
    bytes, a record cut short, or a fragment `Surl.Tls13`'s `ClientHello.Read` refuses (such as
    a ClientHello split across records, a `legacy_version` other than `0x0303`, or compression
    other than null).

  `Tls13ServerStream` gets the bytes read through its `alreadyRead`; `TlsSession` is filled from
  the stream, its client certificate the verified leaf; with `--cacert` the stream requests a
  client certificate and `ClientCertificateVerifier.IsChainTrusted` (asked through the handshake's `ClientCertificateCheck`) verifies it, the chain's
  intermediates as extra store only (BL-1470). Without TLS-SRP and ECH keys, where any of those three
  conditions is false, the handshake is `SslStream`'s, given the first record replayed. On a `Tls13ServerStream`
  connection `CompleteWritesAsync` sends close_notify through
  `Tls13ServerStream.ShutdownAsync` before FIN (BL-1887; `StreamConnectionTls13Tests`). This is
  why the project references `Surl.Tls13Stream.UnitLibrary`; tests use
  `ClientHelloBytes` and fake `ITls13Support`.
