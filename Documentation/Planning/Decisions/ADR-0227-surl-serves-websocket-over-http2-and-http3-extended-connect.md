# ADR-0227 — surl serves WebSocket over HTTP/2 and HTTP/3 extended CONNECT (RFC 8441, RFC 9220)

- **Status:** Accepted
- **Date:** 2026-12-12
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-12, in BL-2778, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7, recipe
  `ws-extended-connect-open-a-websocket-over-http2`).
- **Builds on:** [ADR-0071](ADR-0071-how-the-websocket-server-answers-upstream-curl.md) (the upgrade and its refusal table),
  [ADR-0081](ADR-0081-how-surl-serves-http-2.md) (HTTP/2; this ADR amends its decision 9 only when the opt-in below is given),
  [ADR-0082](ADR-0082-how-surl-serves-http-3-over-quic.md) and [ADR-0086](ADR-0086-how-the-extended-servers-share-http-2-http-3-and-quic.md)
  (HTTP/3 and its extended-CONNECT registrations), [ADR-0225](ADR-0225-the-websocket-server-speaks-a-subprotocol.md) (the
  subprotocol seam), [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3, [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md), [ADR-0134](ADR-0134-how-the-http-rtsp-and-websocket-servers-answer-a-chosen-error.md),
  [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md) and
  [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (specification as oracle).
- **Amends:** ADR-0081 decision 9 ("WebSocket over HTTP/2: no") for a server started with `--ws-extended-connect`; ADR-0002
  decision 3 (two permitted references for `Surl.Protocol.Ws`, decision 1).
- **Acted on by:** BL-2779 (`Surl.Http2` seam), BL-2780 (HTTP/2 in `Surl.Protocol.Ws`), BL-2781 (HTTP/3), BL-2782 (composition
  routing), BL-2783 (`--aihelp`) and the two tasks this ADR files: BL-2881 (the option) and BL-2880 (the event).
- **Oracle:** specification (ADR-0210), because pinned upstream curl cannot ask. RFC 8441 sections 3 to 5, RFC 9220 section 3
  and RFC 6455 section 5 were fetched and read on 2026-12-12 **through a summarising fetch tool**, not as raw text, so each
  rule below is as the summary quoted it; BL-2779 to BL-2781 re-read the section they build before pinning bytes.
  **Measured upstream curl** (the pinned `win-x64` reference build, SHA-256 `0E773709...8778`, and the pinned static build
  `589C8E4D...2648`, the only pinned builds with `HTTP2` and `HTTP3`, with `Record-CurlExchange.ps1`, 2026-12-12): see Context.
  The Curl port is never a client of these tests, and `ws` is an original scheme, so it is no live client either.

## Context

Read from source on 2026-12-12:

- `Surl.Protocol.Ws` speaks HTTP/1.1 only; it references Abstractions, Content, HttpMessage and WebSocket. `wss` is the same server
  behind `ImplicitTlsSchemeServer`, and its TLS offers ALPN `http/1.1` only (ADR-0081 decision 9).
- `Surl.Http2` has no extended CONNECT: a `CONNECT` with `:protocol` is `RST_STREAM` `PROTOCOL_ERROR`, and its `SETTINGS` never
  carry `SETTINGS_ENABLE_CONNECT_PROTOCOL`. It detects the client preface (`Http2ConnectionPreface`) and takes an
  `IHttp2StreamHandler` per request stream.
- `Surl.Http3` already has `IHttp3ExtendedConnectHandler` (a `Protocol` string, `ServeSessionAsync`), registered through
  `Http3ServerOptions.ExtendedConnectHandlers` (ADR-0086 decision 3); WebTransport uses it. An unregistered `:protocol` is `501`
  (RFC 9220 section 3). Its `SETTINGS` carry `SETTINGS_ENABLE_CONNECT_PROTOCOL` and `SETTINGS_H3_DATAGRAM` whenever any handler is
  registered. The HTTP/3 listener is `Http3ProtocolServer` on `https` with `--http3` (ADR-0082).
- `ProtocolIsolationTests` allows each protocol server only the horizontal libraries it names; `Surl.Protocol.Ws` is not allowed
  `Surl.Http2` or `Surl.Http3` today.

**Measured: pinned upstream curl 8.21.0 opens WebSocket over HTTP/1.1 `Upgrade` only.** With the static build (which has `HTTP2`,
`HTTP3`), against a loopback listener that records the bytes:

| Command | Bytes curl sent | Exit |
|---|---|---|
| `curl -sS -m 3 --http2 -H "Sec-WebSocket-Protocol: v12.stomp" ws://127.0.0.1:P/chat` | `GET /chat HTTP/1.1`, `Upgrade: websocket`, `Sec-WebSocket-Version: 13`, `Sec-WebSocket-Key`, `Sec-WebSocket-Protocol: v12.stomp`, `Connection: Upgrade`; no `HTTP2-Settings`, no `Upgrade: h2c` | 52 (empty canned reply) |
| `curl -sS -m 3 --http2-prior-knowledge ws://127.0.0.1:P/chat`, canned reply an empty HTTP/2 `SETTINGS` | the same HTTP/1.1 `GET` with `Upgrade: websocket` (no HTTP/2 preface) | 1, `Received HTTP/0.9 when not allowed` |

ADR-0081 measured the same for `wss` (no ALPN extension at all). libcurl's `curl_ws_*` API is the same transport. The reference
build has no `HTTP2` feature; its `curl -V` lists `ws wss` and no `HTTP2`/`HTTP3`. So **no upstream curl run can open WebSocket by
extended CONNECT, today**, and none can prove or refute any byte of it. The upstream source and docs (the libcurl-ws page, read
2026-12-11) say the same. If a later upstream release adds it, a task pins it then (nothing here is repurposed).

## Decision

### 1. References: `Surl.Protocol.Ws` references `Surl.Http2` and `Surl.Http3`

- `Surl.Protocol.Ws.UnitLibrary` gains project references to `Surl.Http2.UnitLibrary` and `Surl.Http3.UnitLibrary` (and through them
  Hpack, Qpack and Quic; it adds no direct reference to those three, and a test project references what it needs to write bytes).
  **ADR-0002 decision 3's table** lists horizontal libraries only, and its rows for `Surl.Http2` and `Surl.Http3` are unchanged, so
  there is no new row; the change is the allowance in `ProtocolIsolationTests` (a rows-added line in ADR-0002's "Amended" list,
  written with this ADR), made by BL-2780 (HTTP/2) and BL-2781 (HTTP/3) in the diff that adds each reference. No protocol server
  references `Surl.Protocol.Ws` and it references none.
- The `Surl.Http2` seam is new (BL-2779): `IHttp2ExtendedConnectHandler`, shaped like `IHttp3ExtendedConnectHandler` (a `Protocol`
  string and a `ServeSessionAsync` that receives the head, a `Stream`-like reader and writer over `DATA` with flow control, and a
  way to answer a status). `Http2ConnectionServer` advertises `SETTINGS_ENABLE_CONNECT_PROTOCOL` = 1 (0x8, a client may treat the
  value as 0 or 1 only; RFC 8441 section 3) **only when** a handler is registered, and the setting is then sent once and never
  lowered (section 3).
- **How a connection reaches the code.** `Surl.Protocol.Ws` serves the connection it is given, so:
  - **`ws://` HTTP/2** (cleartext): the server reads the first bytes; the RFC 9113 client preface means prior knowledge, and the
    connection goes to `Http2ConnectionServer` with the WebSocket handler. `Upgrade: h2c` is **not** served on `ws` (RFC 9113 removed
    it and curl does not use it with `ws`); that request keeps ADR-0071's answer.
  - **`wss://` HTTP/2:** composition offers ALPN `h2` then `http/1.1` for a `wss` listener, and `WsProtocolServer` reads the agreed
    protocol from the `TlsSession` (`ApplicationProtocol`) the seam already carries: `h2` goes to `Http2ConnectionServer`, anything
    else to today's HTTP/1.1 path.
  - **HTTP/3:** a WebSocket is reached by the instance's existing HTTP/3 listener (`https` with `--http3`, ADR-0082). Composition
    registers `Surl.Protocol.Ws`'s public `WebSocketHttp3ExtendedConnectHandler` (`Protocol` = `websocket`) in that listener's
    `Http3ServerOptions.ExtendedConnectHandlers`; `Surl.Protocol.Http` sees only the interface, so no server references another.
    There is no `ws+h3` scheme: the content store, accounts and WebSocket settings are the same objects the `ws` listener uses
    (decision 3). `ws`/`wss` listeners are TCP and never QUIC.
- The echo, served-entry and subprotocol logic (ADR-0071 decisions 4 to 7, ADR-0225 decision 2) is the session body that runs after
  the stream is open, written once over a transport-neutral duplex stream (BL-2780); HTTP/1.1 uses the socket as that stream.

### 2. The handshake (RFC 8441 section 5, RFC 9220 section 3)

A request is an extended CONNECT when its method is `CONNECT` and it carries `:protocol`. The server checks, in this order, and the
first failure answers; every refusal is an HTTP status with `content-length: 0` and END_STREAM (FIN on HTTP/3), never a body:

| # | Check | Answer |
|---|---|---|
| 1 | `:protocol` is `websocket` | any other value: `501` (RFC 9220 section 3, applied to HTTP/2 as well, since RFC 8441 defines no status) |
| 2 | `:scheme`, `:path` and `:authority` are present (RFC 8441 section 4) | missing: a stream error, `PROTOCOL_ERROR` (HTTP/2) or `H3_MESSAGE_ERROR` (HTTP/3), RFC 9113 section 8.1.1 / RFC 9114 section 4.1.2 (malformed) |
| 3 | `:scheme` is `http` on a `ws` listener, `https` on `wss` and on HTTP/3 (RFC 8441 section 5) | otherwise the same malformed stream error |
| 4 | No `connection`, `upgrade` field (RFC 8441 section 5 says they MUST NOT be included; RFC 9113 section 8.2.2 makes them malformed) | the same malformed stream error |
| 5 | The login (`IHttpAuthenticationSession`) judges it as an HTTP `GET` of the path, and the path is served (ADR-0071 decisions 1 to 3) | ADR-0071's `401`, `403`, `404`, with the HTTP/2 field case |
| 6 | Exactly one `sec-websocket-version` field, `13` | `426` with `sec-websocket-version: 13` (RFC 6455 section 4.4, ADR-0071) |
| 7 | `sec-websocket-protocol`, `sec-websocket-extensions`, `origin` | as ADR-0225 decision 2 and ADR-0071; `400` for a malformed offer |

`sec-websocket-key` is **ignored** if present (RFC 8441 section 5: not processed) and the answer carries no
`sec-websocket-accept`. Success is `200` (never `101`), with `sec-websocket-protocol` naming the one chosen subprotocol (ADR-0225)
and no `connection`/`upgrade`; WebSocket frames then flow as `DATA` (HTTP/2) or `DATA` frames (HTTP/3), masked client to server as
RFC 6455 section 5 says. RFC 8441 and RFC 9220 define no refusal status of their own, so checks 5 to 7 reuse the HTTP/1.1 table
rather than inventing a second one. Other requests on a `ws`/`wss` HTTP/2 connection: a `GET` or other method without `:protocol`
is answered as ADR-0071 answers a request without `Upgrade` (`426` for `GET`, `405` otherwise); a plain `CONNECT` (no `:protocol`)
is `405`. A `CONNECT` with `:protocol` when the connection was not given the setting is `PROTOCOL_ERROR` (RFC 8441 section 3), which
`Surl.Http2` already does without a handler.

**Closing.** An orderly WebSocket close ends the stream with END_STREAM (HTTP/2) or FIN (HTTP/3); a client's END_STREAM or FIN ends
the session. An abortive end is `RST_STREAM` `CANCEL` (HTTP/2) or `H3_REQUEST_CANCELLED` (HTTP/3) in both directions
(RFC 8441 section 5, RFC 9220 section 3); a client reset ends the session with no `CLOSE` frame. A `CLOSE` 1009 keeps the one-second
write deadline of ADR-0006 on the injected `TimeProvider`. The lingering close of ADR-0071 decision 7 applies to HTTP/1.1 only.

### 3. The opt-in: `--ws-extended-connect`

- `--ws-extended-connect <version>`, repeatable, values `h2` and `h3`, **off by default**, so a server with no option is byte for
  byte what it is today: no `SETTINGS_ENABLE_CONNECT_PROTOCOL`, ALPN `http/1.1` only for `wss`, no preface detection on `ws`, no
  handler on the HTTP/3 listener (a client, including every HTTP/1.1-only client, sees no change). It is secure by default in the
  stand-in sense: a wider protocol surface exists only when asked. Added to the `-K` file, `Surl.Api`, `Surl.Mcp` and the control
  endpoint through the one configuration model; it only grows (a later value is a new accepted name).
- `h2` needs a `ws://` or `wss://` listener (a usage error naming it otherwise, as `--ws-echo` does). `h3` needs a `ws://`/`wss://`
  listener **and** an `https://` listener started with `--http3` in the same instance (a usage error naming what is missing), because
  the WebSocket settings (`--ws-echo`, `--ws-subprotocol`, accounts, content store) live on the `ws` listener and the QUIC socket on
  the `https` one. `h3` never starts a QUIC listener by itself.
- `ws://` and `wss://` need `--ws-extended-connect h2` for HTTP/2, so a bare `--http2` or `--http3` given for another listener never
  changes the WebSocket server.
- Accounts are unchanged: with no account and no `--allow-anonymous` the login is refused as for HTTP/1.1 (ADR-0032), over every
  version; `--allow-plaintext-auth` rules for cleartext `ws` are the same.

### 4. Events, faults and the stand-in contract (ADR-0124)

- **Observable.** One new event kind, `WebSocketOpenedEvent` (BL-2880, ADR-0171's route to `Surl.Api`, `Surl.Mcp` and the control
  endpoint): `HttpVersion` (`1.1`, `2` or `3`), the path, the chosen subprotocol (or none) and the account, with the
  `ExchangeId`/`Scheme`/`Account` overrides. It is published for **every** WebSocket open, HTTP/1.1 included, so a test
  asserts `HttpVersion` with no branching; this adds an event for HTTP/1.1 and changes nothing else about it. `ExchangeStartedEvent`
  and the HTTP/2 or HTTP/3 request events are unchanged, and ADR-0225's `WebSocketSubprotocolEvent` is unchanged (it fires the same
  over each version).
- **Same over each version.** Echo (`--ws-echo`), served entries, subprotocols and their bus events (ADR-0225) behave identically
  over HTTP/1.1, HTTP/2 and HTTP/3, because the session body is one piece of code.
- **Faults** (ADR-0124, ADR-0134) apply per listener, account and path with no new key. `delay` delays each message sent; `drop` is
  the abortive end of decision 2 (`RST_STREAM` `CANCEL`, `H3_REQUEST_CANCELLED`) on a stream, and closes the TCP connection only
  on HTTP/1.1; the chosen close is the `200` and then a `CLOSE` with the rule's code and reason; `refuse-login` is the `401`/`403`
  of check 5; a chosen error is that status with `content-length: 0`.
- **Deterministic and embeddable.** No new clock or randomness; many instances side by side on port 0, in memory; no static state.
  Streams of one connection are independent: two WebSockets on two streams are served concurrently (BL-2780).

### 5. Reach of the in-process hosts and `--aihelp`

- `SurlServerOptions` gains `WebSocketExtendedConnect` (`IReadOnlyList<string>`, `--ws-extended-connect`, empty by default);
  `SurlServerArguments` renders it as the command line does, and `start_server`'s `arguments` carries the same flag with no new
  tool. `get_exchanges`/`get_events` show `WebSocketOpenedEvent` to an agent.
- `surl --aihelp websocket` (the existing topic) says a WebSocket may be opened by HTTP/1.1 `Upgrade`, by HTTP/2 extended CONNECT
  and by HTTP/3 extended CONNECT, which listen URLs serve each, the opt-in, and that pinned upstream curl 8.21.0 opens WebSocket by
  HTTP/1.1 only; its `AiHelpExamples` entry changes in the same diff (BL-2783). The option's `OptionArgumentType` and its category
  pages (`websocket`, `http`) are BL-2881's.

### 6. How it is judged

- **Upstream curl: no run is possible** (measured above): it never sends extended CONNECT, so a `ws://` listener with the opt-in
  must still pass every existing `UpstreamCurlTalksToSurlOverWebSocketTests` row unchanged (HTTP/1.1 `Upgrade`, both with `--http2`
  and `--http2-prior-knowledge`, whose `GET` upgrade on a preface-detecting `ws` listener must keep working: the first bytes of
  an HTTP/1.1 request are not the preface).
- **Tests are RFC-byte unit tests**: frames written by hand with `Surl.Hpack` and `Surl.Qpack` from RFC 8441 section 5 (its `:status
  200` example, the HEADERS bytes) and RFC 9220 section 3; the setting's bytes (`00 08 00 00 00 01` in an HTTP/2 SETTINGS entry,
  `08 01` in HTTP/3); each row of decision 2's table; two WebSockets on two streams; reset and FIN handling; `Surl.Api` and
  `start_server` tests through the fake listener. Test messages come from RFC 6455 section 5.
- The Curl port may not be a client; its absence of `ws` over h2 is not evidence.

## Consequences

- A test can open a WebSocket over HTTP/2 (browser-style, `wss` + `h2`) or HTTP/3 against surl, echo a message and read
  `WebSocketOpenedEvent.HttpVersion`, with nothing but `--ws-extended-connect h2 --ws-echo wss://...`.
- `Surl.Protocol.Ws` now carries the h2 and h3 connection code and one more reference; its tests must keep 100% line and branch
  coverage. `Surl.Http2` gains one handler seam used by one server.
- The setting is advertised on HTTP/3 with `SETTINGS_H3_DATAGRAM` too, as `Surl.Http3` does for any registered handler (it does
  nothing for a WebSocket); not worth a seam change.
- The `wss` ALPN offer widens only with the opt-in, so ADR-0081's measurements for `wss` stay true by default.

## Alternatives considered

- **A separate `ws+h2` scheme or library.** Rejected: HTTP version is a connection property (ALPN, preface), and a second scheme
  would need its own content, accounts and events.
- **Serve the extended CONNECT inside `Surl.Protocol.Http`.** Rejected: the HTTP server would hold WebSocket session code, or
  reference `Surl.Protocol.Ws`; the interface registration keeps both servers apart.
- **On by default.** Rejected: it changes the `wss` ALPN and `SETTINGS` of every existing server and breaks the "defaults keep
  today's behaviour" rule for a feature no pinned client can exercise.
- **Two options (`--ws-http2`, `--ws-http3`).** Rejected: one repeatable option with a named value grows by adding a value.
- **Refuse a `sec-websocket-key` or `accept` field.** Rejected: RFC 8441 section 5 says they are not processed, and a lenient client
  that sends one is no reason for a stream error.
- **A new status for a wrong `:protocol` over HTTP/2.** Rejected: RFC 8441 defines none, RFC 9220 section 3 says `501`; one answer.
- **Wait for upstream curl to gain the feature.** Rejected: ADR-0210 judges by specification; the book needs it now.

## Log

- 2026-12-12 (BL-2778): decided. BL-2779 to BL-2783 stand; BL-2779 and BL-2780 are amended (handler name, ALPN and preface, refusal
  table, the `ProtocolIsolationTests` allowance); BL-2781 and BL-2782 are amended (opt-in, HTTP/3 reached through the `--http3`
  listener); BL-2783 names the option. Two tasks are filed: BL-2881 and BL-2880.
- 2026-12-12 (BL-2779): RFC 8441 sections 3 to 5 were re-read as raw text (`rfc8441.txt`) and agree with this ADR: identifier 0x8, value 0 or 1,
  never lowered after 1 (section 3); `:scheme`, `:path` and `:authority` required (sections 4 and 5); `connection` and `upgrade` forbidden, key
  and accept not processed; END_STREAM for an orderly close and `RST_STREAM` `CANCEL` for an abort (section 5). No RFC difference. One ordering
  detail of decision 2 is refined: `Surl.Http2` maps the head before it looks up the handler, so a `:protocol` no handler names that is also
  missing `:path`, `:scheme` or `:authority` is the check 2 stream error, not the `501` of check 1. `IHttp2ExtendedConnectHandler.ServeSessionAsync`
  takes an `Http2ExtendedConnectSession` (`Head`, `RequestStream`), as the HTTP/3 seam does.
