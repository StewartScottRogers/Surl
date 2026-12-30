# Surl.Protocol.Ws.UnitLibrary

Phase 4, built.

The WebSocket server (RFC 6455) as
[ADR-0071](../../../Documentation/Planning/Decisions/ADR-0071-how-the-websocket-server-answers-upstream-curl.md)
decides it: it answers the HTTP/1.1 upgrade upstream curl sends, then sends the file or listing
at the request path, or echoes client messages under `--ws-echo`, and answers every client
frame, including `PING`, `PONG` and `CLOSE`. What it answers, and what pinned upstream curl has
proven against it, is in `Documentation/Product/Product-Overview.md`, "Built for Phase 4:
WebSocket"; the terms are in `Documentation/Wiki/Glossary.md`, section "WebSocket".

**URL schemes answered:** `ws`. `WsProtocolServer.Schemes` claims `ws` only; `wss` is the same
server registered in `Surl.Composition`'s `ComposeProtocolServers` behind `ImplicitTlsSchemeServer`,
over a connection already secured, and the server never tells the two apart by scheme.

What it holds, all in namespace `Surl.Protocol.Ws`:

- `WsProtocolServer` - the public type of the HTTP/1.1 and HTTP/2 server: the `IConnectionProtocolServer` that reads each
  upgrade head with `Surl.HttpMessage`'s `HttpConnectionReader`.
- The upgrade (ADR-0071 decisions 1 to 3): `WebSocketUpgradeResponder` (the checks in order,
  the login through `IHttpAuthenticationSession`, the `101` - built by `Surl.WebSocket`'s
  `WebSocketUpgradeAcceptance`, naming a subprotocol only when `Sec-WebSocket-Protocol`
  negotiation chose one (ADR-0225 decision 2, below) - and every refusal) and
  `WebSocketServedEntry`. `WebSocketUpgradeResponder.Faults.cs` answers a fault rule's chosen close
  (ADR-0134 decision 3): after the login and the field checks, the `101`, then a `CLOSE` with the
  rule's code and reason, asked through `Surl.HttpMessage`'s `HttpCommandFaults`.
- The exchange after the `101` (decisions 4 to 7): `WebSocketExchange`. A `CLOSE` 1009 has one
  second from the violation on the context's `TimeProvider` (ADR-0006 section 5 and amendment 3;
  BL-2215, BL-2216) for the data frame queued ahead of it, the `CLOSE` and the completion of writes;
  past it, or at the idle timeout or maximum duration if that comes first, the log notes it and the
  exchange ends with no `CLOSE` 1001, no linger and no abort. To see the violation while a write
  stalls, client frames are read while a file or listing frame is written, up to the first `PING`.
  While a `PONG` or an echo is written nothing is read. An exchange whose write stalls with a
  violation still unread is ended by its idle timeout or maximum duration.
  A subprotocol session sends through the exchange, which asks before every frame, holding the write gate, whether a
  close is decided or the server's half is ending, and answers `WebSocketSendOutcome.NotTakenWhole` if so (BL-2962).
  It answers the same when `IWebSocketTransport.WriteAsync` answers `false`, which is how a stream the client
  closed before the exchange saw it end is told apart (BL-2970): over HTTP/2 an `RST_STREAM`, after which no
  `DATA` is written even while the window is open (RFC 9113 section 5.1), and over HTTP/3 a `STOP_SENDING`
  (RFC 9000 section 3.5), after which the `CLOSE` and `FIN` are refused the same way and nothing faults.

  A session that is also `IAsyncDisposable` is disposed first and then awaited before `RunAsync` returns, so what its
  end changed is stored before the exchange is over (BL-2966); the HTTP/2 transport's write ends when its token is
  cancelled, so a delivery given up on does not hold that wait.

- Subprotocol negotiation (ADR-0225 decision 2, BL-2764): given a `WebSocketSubprotocolSet`, the
  responder reads the client's `Sec-WebSocket-Protocol` offer, answers `400` to a field that is not
  a comma-separated list of tokens (only when a subprotocol is served: a server with none answers as
  before), and, when `requiresSubprotocol` is set, to an offer naming none served. It chooses the
  first name in the client's order that the set serves, names exactly that one in the `101` (none
  when none is served), and the chosen `IWebSocketSubprotocol`'s session then answers every client
  message instead of the file or the echo (no path is looked up). `WebSocketSubprotocolEvent`
  (`Negotiated`) is published on every accepted upgrade, before the `101` is written. The
  subprotocols themselves are other libraries (BL-2765 to BL-2767); the option that configures them
  is BL-2768.

- WebSocket over HTTP/2 (RFC 8441; ADR-0227 decisions 1, 2 and 4; BL-2780): `WsProtocolServer`'s sixth
  constructor argument `servesHttp2` (the option and composition are BL-2881 and BL-2782; off by default, and
  then the server is byte for byte what it was). With it, `ServeAsync` reads the client preface within the
  first head's time (`Http2ConnectionPreface`): a complete preface, on `ws` (prior knowledge) or on a TLS
  connection whose ALPN is `h2`, goes to `Surl.Http2`'s `Http2ConnectionServer` with
  `WebSocketHttp2Connection` as its stream handler and its one extended-`CONNECT` handler (`websocket`), so the
  connection's `SETTINGS` carry `SETTINGS_ENABLE_CONNECT_PROTOCOL`; anything else is the HTTP/1.1 path with
  the bytes read put back (`PrefacedConnection`). `Upgrade: h2c` is not served. `WebSocketHttp2Connection`
  answers decision 2's table in order (the `:scheme` of the listener, else `RST_STREAM` `PROTOCOL_ERROR`; the
  login; the path; exactly one `sec-websocket-version` of `13`, else `426`; the subprotocol offer) with a
  status, `content-length: 0` and `END_STREAM`, ignores a `sec-websocket-key`, and answers `200` with no
  `sec-websocket-accept` and the one chosen `sec-websocket-protocol`. A request with no `:protocol` is
  answered as one with no `Upgrade` (`426` for `GET`, `405` otherwise). Fault rules: a drop is `RST_STREAM`
  `CANCEL`, a chosen close is `200`, the `CLOSE` and `END_STREAM`. A delay's hold ends when the client resets the
  stream; a failed login's delay ends only with the exchange.
- One session body over two transports: `WebSocketExchange` reads and writes an `IWebSocketTransport`
  (`ConnectionWebSocketTransport` for the HTTP/1.1 connection after the `101`, with the lingering close;
  `Http2StreamWebSocketTransport` for the stream's `DATA`, no linger: its server half ends with `END_STREAM`,
  a client `RST_STREAM` ends the session with no `CLOSE`, and a session given up on is reset `CANCEL`).
  `WebSocketHandshakePolicy` and `WebSocketLoginJudge` are what the upgrade and the extended `CONNECT` decide
  the same way. `WebSocketOpenedEvent` (BL-2880) is published on every accepted open: `HttpVersion` `1.1`, `2` or `3`.
  `WebSocketConnectionBytesRedactor` moves a connection to `Http2RequestBytesRedactor` on the preface.
- WebSocket over HTTP/3 (RFC 9220; ADR-0227 decisions 1, 2 and 4; BL-2781): the public
  `WebSocketHttp3ExtendedConnectHandler` is an `IHttp3ExtendedConnectHandler` for `:protocol` `websocket`, built
  per HTTP/3 connection from its `ExchangeContext`, content store, `IHttpAuthenticationSession` and the
  `--ws-echo` and subprotocol settings. Composition registers it in `Http3ServerOptions.ExtendedConnectHandlers`
  (BL-2782), which is what makes the connection's `SETTINGS` carry `SETTINGS_ENABLE_CONNECT_PROTOCOL`; a request
  with no `:protocol` never reaches it, an unregistered `:protocol` is `501` and the malformed rows of decision 2
  (a missing `:scheme`, `:path` or `:authority`, a `connection` or `upgrade` field) are `H3_MESSAGE_ERROR` before
  it, in `Surl.Http3`. The handler judges a `:scheme` that is not `https` (`H3_MESSAGE_ERROR`), then answers as
  `WebSocketHttp2Connection` does, in `QpackFieldLine`s, over `Http3StreamWebSocketTransport` (the request
  stream's `DATA`; its server half ends with `FIN`; a client reset ends the session with no `CLOSE`; a session
  given up on or a fault rule's drop is reset `H3_REQUEST_CANCELLED`, 0x10c, which `Http3ErrorCode` does not name).
  A fault rule's delay ends when the client resets or stops the stream; a login being judged ends only with the
  exchange (BL-3123).
  `WebSocketOpenedEvent.HttpVersion` is `3`. `WebSocketHandshakePolicy` also holds what the two extended
  `CONNECT` versions share: the version check, the path, the offer's head and the `date`.

Every type but `WsProtocolServer` and `WebSocketHttp3ExtendedConnectHandler` is `internal`, visible to `Surl.Protocol.Ws.UnitTests` only.
The handshake checks, the frame codec, reassembly, close codes and the lingering close are in
`Protocols/Http/Surl.WebSocket.UnitLibrary`
([ADR-0084](../../../Documentation/Planning/Decisions/ADR-0084-the-libraries-the-extended-servers-share-for-http-1-1-websocket-and-dtls.md)
decision 2), which the extended servers share.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.Http2.UnitLibrary` and `Surl.Http3.UnitLibrary` (extended `CONNECT`, ADR-0227), `Surl.Content.UnitLibrary`
(the content store a request path is looked up and read in), `Surl.HttpMessage.UnitLibrary`
(the upgrade head read and the response heads written,
[ADR-0070](../../../Documentation/Planning/Decisions/ADR-0070-the-http-message-library-the-http-websocket-and-rtsp-servers-share.md))
and `Surl.WebSocket.UnitLibrary` (RFC 6455 itself, ADR-0084), all of them horizontal libraries of
ADR-0002 decision 3's table as later ADRs amend it, and may reference no other project. Referencing another protocol server - `Surl.Protocol.Http`
included - is a build break, and `Surl.Protocol.Abstractions.UnitTests` fails if one appears.

Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener`
here. The server receives its transport from the listener seam in
`Surl.Protocol.Abstractions`, so the tests in the matching `.UnitTests` project can drive
it with request bytes measured from pinned upstream curl, with no network.

Expected bytes come from a build pinned in `UpstreamCurlBuilds.json`, measured with
`Record-CurlExchange.ps1`, and never from the Curl port (ADR-0003). This project's fixtures
were recorded from the reference `curl.exe`, and how each was recorded is in
`Protocols/Http/Surl.Protocol.Ws.UnitTests/Fixtures/README.md`; the frames only libcurl's API sends were
measured through the pinned `libcurl-4.dll` (ADR-0071 decision 10 and Amendment 1), and
`Surl.Conformance.UnitTests` holds what it proves against `surl`.
