# Surl.Extended.Protocol.WebTransport.UnitLibrary

An extended server (ADR-0083): it answers the `webtransport` scheme the Curl port adds, which
upstream curl does not have. ADR-0117 decides how. It is judged by WebTransport over HTTP/3,
draft-ietf-webtrans-http3-16 (WTH3), RFC 9297, RFC 9220 and RFC 9221, never by the Curl port's
output, and its unit tests replay bytes written by hand from those specifications' layouts.

It references `Surl.Protocol.Abstractions`, `Surl.Quic` (for `QuicVariableLengthInteger`, RFC 9000
section 16's codec, reused rather than copied) and `Surl.Http3` (extended CONNECT, HTTP datagrams and
the streams that name a session, BL-411), and no other protocol server.

The server (BL-459, ADR-0117 decisions 0 to 3 and 6):

- `WebTransportApplicationProtocol` - the public `IQuicApplicationProtocol` for one QUIC connection,
  constructed with the listen URL's path, the `IAuthenticationPolicy` and the `ExchangeContext`. It
  runs an `Http3ConnectionServer` that registers `webtransport-h3` (signal `0x41`, stream type `0x54`)
  and sends `SETTINGS_WT_ENABLED` = 1 and the three `SETTINGS_WT_INITIAL_*`. The composing server (BL-461) sets `Surl.Quic`'s `MaxDatagramFrameSize`
  to its `MaxDatagramFrameSize` (65535) and `ResetStreamAt`.
- `WebTransportConnectHandler` - waits for the client's `SETTINGS` within `--head-timeout` (else
  resets the CONNECT `H3_REQUEST_INCOMPLETE`), requires `SETTINGS_H3_DATAGRAM` = 1,
  `SETTINGS_WT_ENABLED` = 1 and a client `max_datagram_frame_size` above 0 (BL-2438; else closes the connection `WT_REQUIREMENTS_NOT_MET`, BL-895), judges it by
  `WebTransportConnectJudgement`'s rules (`400` for a `:scheme` other than `https`, `403` for another origin, then the login, then `405` with
  `allow: CONNECT` for a path outside the listen path, a query ignored) and the session limit, and
  answers `200` and serves the session.
- `WebTransportRequestStreamHandler` - every other request: `405`, `allow: CONNECT`, FIN.
- `WebTransportSession` - the echo: a bidirectional stream's bytes back on it, a unidirectional
  stream's on a server unidirectional stream of the session (`H3_REQUEST_REJECTED` `STOP_SENDING`
  when the client allows none), HTTP datagrams and `DATAGRAM` capsules back unchanged (dropped when
  larger than the client takes; a client taking none is closed before any session). Client resets and `STOP_SENDING` are mirrored with their code. The
  client's `WT_CLOSE_SESSION`, FIN or reset of the CONNECT stream ends every stream of the session
  `WT_SESSION_GONE`, then FIN (a reset for a reset); a malformed capsule or one after
  `WT_CLOSE_SESSION` resets the CONNECT stream `H3_MESSAGE_ERROR`; `WT_DRAIN_SESSION`, flow-control
  and unknown capsules are ignored. Shutdown or `--max-time` (BL-895; `WebTransportApplicationProtocol.ShutdownGrace`,
  5 seconds, set as `Http3ServerOptions.ShutdownGrace`) sends `WT_DRAIN_SESSION` through `AddShutdownWrite` before
  `Surl.Http3`'s `GOAWAY`, keeps echoing through the grace, then sends `WT_CLOSE_SESSION` code 0
  `server shutting down` and FIN, within the closing deadline below. Datagrams that arrive before their CONNECT are held
  by `Surl.Http3` and echoed once the session is accepted.
- `WebTransportConnectStreamWriter` (BL-2207, ADR-0006 amendment 4, decision 5) - every capsule and FIN the session
  writes on its CONNECT stream takes its turn here, one at a time, because `Surl.Quic` does not serialize a stream's
  writers. A caller cut off while it waits leaves a write it began running; only `Abandon` cuts one off (a close past
  its deadline, the FIN once written, the session's end), after which no write begins. Resets wait for no turn.
- Closing deadline (BL-2207, ADR-0006 amendments 4 and 5; `WebTransportSession.ClosingWriteDeadline`, 1 second on
  `ExchangeContext.TimeProvider`, bound to neither the exchange's token nor `ShutdownToken`), covering the bytes queued
  ahead, the close's capsules and the FIN:

  | Close | The second starts | Past it |
  | --- | --- | --- |
  | Data limit (`WT_CLOSE_SESSION` code 1) | at the violation | CONNECT stream reset and stopped `H3_EXCESSIVE_LOAD`; the connection stays open |
  | The FIN answering the client's `WT_CLOSE_SESSION` or FIN | once its FIN has arrived | the server's half reset `WT_SESSION_GONE`; the connection stays open |
  | Shutdown or `--max-time` (`WT_DRAIN_SESSION` if not begun, `WT_CLOSE_SESSION` code 0) | when the drain cuts the session off | nothing more is written; the connection closes `H3_NO_ERROR` |

  A session cut off because its connection failed outside a drain writes no capsule and no FIN, and a data limit's close
  or a FIN still waiting then is given up at once with no reset (amendment 4, decision 6). The log note of the last row
  says `is closing for shutdown` only when `ShutdownToken` is cancelled, else `is closing: the exchange was cancelled`.
- `WebTransportSessionDirectory` - one connection's sessions as the streams naming them see them
  (WTH3 4.6): a stream for a session not answered yet is held (16 at once, `--head-timeout`) and
  served once it is accepted; refused, timed out, past the 16 or naming an ordinary request it gets
  `WT_BUFFERED_STREAM_REJECTED`, and naming an ended session `WT_SESSION_GONE`.
- `WebTransportHttp3Codes` - the settings and error codepoints above.
- `WebTransportProtocolServer` hands out `Surl.Http3`'s `Http3RequestBytesRedactor` made with
  `HttpWithheldHeaderNames.ApiKeysAndSessionTokens`, so the exchange log withholds credentials, API keys and session
  tokens from request header blocks and decoded header text (ADR-0182 amendment 14; BL-1718), and with
  `WebTransportStreamKind`'s `0x41` and `0x54`, so a session stream's bytes are logged as received while the redactor
  remembers the stream (amendment 35; BL-1775, which also bounds that memory). QUIC datagrams and `DATA` payloads are
  still read as HTTP/3 frames, so one that reads as a `HEADERS` frame can be written as `****`.

The codecs (BL-458, ADR-0117 decisions 4 and 6), with no transport:

- Capsules (RFC 9297 section 3.2): `WebTransportCapsuleType` names the codepoints;
  `WebTransportCloseSessionCapsule` (32-bit code, UTF-8 message of at most 1024 bytes, refused past
  that), `WebTransportDrainSessionCapsule`, `WebTransportDatagramCapsule`, `WebTransportLimitCapsule`
  (the six flow-control capsules carrying one variable-length integer) and `WebTransportUnparsedCapsule`
  (unknown types, and `WT_MAX_STREAM_DATA` and `WT_STREAM_DATA_BLOCKED`, which HTTP/3 prohibits).
  `WebTransportCapsuleWriter` writes one; `WebTransportCapsuleReader.Read` reads one and says
  `Incomplete` while it has not all arrived and `Malformed` when its value breaks its layout, and
  `TryReadHeader` gives the declared length before the value arrives.
- Stream headers (WTH3 4.2, 4.3): `WebTransportStreamHeader` writes and reads `0x41` or `0x54` and the
  session ID.
- `WebTransportApplicationErrorCode` maps 32-bit application codes into `WT_APPLICATION_ERROR`'s
  HTTP/3 range and back (WTH3 4.4).

Flow control, the session limit, authentication and the limits (BL-460, ADR-0117 decisions 4, 5, 7 and 8):

- `WebTransportApplicationProtocol` is also constructed with the `IAuthenticationPolicy`; each
  connection starts its `IHttpAuthenticationSession` as TLS 1.3, and `WebTransportConnectAuthentication`
  judges every CONNECT after the origin and before the path: `Proceed` goes on, `Challenge` is `401`
  with the verdict's challenges, `Forbidden` `403`; NTLM and Negotiate credentials are never judged
  and are answered `401` with the challenges the request earns without them, neither scheme offered.
  `--allow-anonymous` is the policy's to apply. The login is judged with the exchange's token, so closing the
  connection does not cut a refusal's delay short, and a `CONNECT` of an ended connection goes no further (BL-3127).
  A login still pending when the exchange is cancelled is cut and its `CONNECT` is not answered: it had the serving
  engine's shutdown grace already, and the server's own drain judges no login on (BL-3173). The `CONNECT` is reset
  `H3_REQUEST_REJECTED` and noted as rejected, not as a failure of the server (BL-3209).
- The server sends `SETTINGS_WT_INITIAL_MAX_STREAMS_UNI` and `_BIDI` = 100 and `_MAX_DATA` = 1048576
  (`WebTransportFlowControlSettings`; tests pass smaller ones through the internal constructor).
  Flow control is on when the client sends any of them non-zero. The session limit is 1 without it
  and 16 with it, counted by `WebTransportSessionDirectory.TryOpenSession`; the next CONNECT is reset
  `H3_REQUEST_REJECTED`.
- With flow control on, `WebTransportFlowControl` holds the client to `WebTransportReceiveLimits`
  (streams each way and payload read; past either ends the session `WT_FLOW_CONTROL_ERROR`, raised
  limits sent as `WT_MAX_STREAMS` and `WT_MAX_DATA`, never past `--max-filesize`) and the echo to the
  client's limits through `WebTransportSendCredit` (`WT_DATA_BLOCKED` and `WT_STREAMS_BLOCKED` once per
  limit value). A client `WT_MAX_*` that does not raise its last, or a `WT_MAX_STREAMS` above 2^60, is a
  `WT_FLOW_CONTROL_ERROR`; `WT_MAX_STREAM_DATA` and `WT_STREAM_DATA_BLOCKED` are `H3_MESSAGE_ERROR`.
- Whatever the flow control, a session whose stream payload and HTTP datagrams, summed, reach `--max-filesize`
  is closed `WT_CLOSE_SESSION` code 1 `session data limit reached`, then FIN, within the closing deadline above. An
  HTTP datagram counts whether it arrived in a QUIC `DATAGRAM` frame, one dropped from a full echo queue included, or
  in a `DATAGRAM` capsule (BL-2208); only payload counts, not a stream's header, a capsule's type and length, or any
  other capsule, and the payload that reaches the limit is not echoed. `--max-filesize 0` is no limit
  (ADR-0006 section 1): no session is closed for its payload, and `WT_MAX_DATA` is raised with no cap but the
  largest value a capsule carries (BL-2156).
- `WebTransportDatagramEchoQueue` (BL-905, decision 8) holds at most 64 HTTP datagrams a session waiting for their echo and drops the newest past that, noting it in the log.

Chosen-error fault (BL-1065, ADR-0124 decisions 4 and 9): `WebTransportConnectFaults` asks `ExchangeContext.Faults` for each CONNECT that passed the origin, login and path checks (point: scheme `webtransport`, command `CONNECT`, the request path, and the logged-in account's name when one logged in, so `account=` rules fire, BL-1242). An `error` rule whose reply is a status 400 to 599 and optional text answers that status with the text as a `text/plain` body and FIN, and publishes one `FaultAppliedEvent`; a `delay` rule holds the CONNECT, then it is served (BL-1182, ADR-0141), and the client abandoning the stream (`RESET_STREAM` or `STOP_SENDING`) ends the hold with nothing answered (BL-3134); a `drop` rule resets the request stream `H3_INTERNAL_ERROR` with no response; any other rule is noted and the session is served.

`WebTransportProtocolServer` is an `IGracefulCutDatagramProtocolServer` (BL-1815, ADR-0188 amendment 6): a flow a
`close=graceful` drop fault cuts ends with QUIC's `CONNECTION_CLOSE` `NO_ERROR` (type `0x1c`), which `Surl.Quic` sends,
with no `WT_CLOSE_SESSION` or `GOAWAY`.

At shutdown the CONNECT stream stays open through the grace, so `Surl.Http3` closes the connection only
once the client has FINed it (the session then answers with its own FIN) or the grace has passed (BL-1060,
WTH3-6-5).

`Surl.Extended.Protocol.WebTransport.UnitTests` drives the server over `Surl.Http3.UnitTests`' in-memory
HTTP/3 test client, compiled in by link, with `UnitTestWebTransport` writing the client's side.
