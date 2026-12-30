# Surl.Http2.UnitLibrary

Phase 6.

An HTTP/2 connection on one `IConnection` (RFC 9113), hand-built because the base class library
has no public HTTP/2 server framing (ADR-0081 decision 4), and moved here from
`Surl.Protocol.Http` so the extended servers can share it (ADR-0086 decision 1, BL-409). It holds
the frames, streams, flow control, `SETTINGS`, `PING`, `RST_STREAM`, `GOAWAY` and the ADR-0006
limits of ADR-0081 decision 5, and hands each request stream to a handler.

Namespace `Surl.Http2`. This library references `Surl.Protocol.Abstractions.UnitLibrary` and
`Surl.Hpack.UnitLibrary` and nothing else (ADR-0086 decision 5; `ProtocolIsolationTests` holds
the row). `Surl.Protocol.Http`, `Surl.Protocol.HttpProxy`, `Surl.Protocol.Socks`,
`Surl.Extended.Protocol.Grpc`, `Surl.Extended.Protocol.DnsQuery` and `Surl.Protocol.Ws` (extended `CONNECT`, BL-2780) reference it.

Public, what a server uses:

- `Http2ConnectionServer` - the connection loop: constructed with an `IHttp2StreamHandler`, the
  `ExchangeContext` and the `IConnection` positioned after the client preface; `ServeAsync()`
  serves it, `ServeUpgradedAsync(Http2RequestHead, settings)` serves one upgraded from HTTP/1.1
  with `Upgrade: h2c`, the upgraded request on stream 1. It answers `PING`, applies the client's
  `SETTINGS`, enforces the limits, and calls the handler once per validated request stream on a
  task of its own. A handler that returns while the client's half is still open is followed by
  `RST_STREAM` `NO_ERROR`, unless the exchange was cancelled by then, so only a handler's farewell
  comes before the connection's `GOAWAY` (BL-2277). A handler that throws ends its own stream
  only: an answer not ended is reset `INTERNAL_ERROR`, and the exchange log names the exception
  (ADR-0198 decision 4 and amendment 1; BL-2326). A connection ended for a limit of ADR-0081
  decision 5 has one second from the violation, on `ExchangeContext.TimeProvider`, to end its
  streams' answers, write its `GOAWAY` and complete its writes; past that it notes so in the
  exchange log, cuts the streams' writes off and returns without aborting the connection
  (ADR-0006 section 5; BL-2191). The exchange log gives the reason of every connection error, a limit's
  included, with what became of its `GOAWAY`, also when the exchange's cancellation cuts the close off or
  a refusal gives the connection up first (BL-3065). A connection that fails with an `IOException`,
  reading or writing, ends every stream handler as a cancellation does, request bodies still arriving
  ended early, before the exception leaves `ServeAsync` (BL-3081).
- `IHttp2StreamHandler` and `Http2RequestStream` - a stream as its handler sees it: `Head` (an
  `Http2RequestHead`, mapped and validated by `Http2RequestHeadMapping`), `ReadBodyAsync` (the
  `DATA`, each piece's window given back when the next is asked for, with
  `HasContentLengthMismatch` and `HasRequestBodyEndedEarly` once it ends), `WriteHeadersAsync`,
  `WriteDataAsync`, `CreateResponseBodyStream` (an `Http2DataStream` that ends the stream on
  the body's last byte), `WriteTrailersAsync` (a `HEADERS` with `END_STREAM` after the `DATA`,
  RFC 9113 section 8.1) and `ResetAsync`. Reading and writing are independent. Once an `RST_STREAM`,
  the client's or the server's (the `NO_ERROR` of an answered request included), has closed the stream
  (`IsClosedByRstStream`, true even when the client had ended its half) no `HEADERS`, `CONTINUATION`, `DATA`,
  stream `WINDOW_UPDATE` or further `RST_STREAM` is written on it (RFC 9113 sections 5.1 and 5.4.2; BL-2970,
  BL-2972): `WriteHeadersAsync`, `WriteTrailersAsync`, `WriteFarewellTrailersAsync`, `WriteDataAsync` and the body
  stream throw `OperationCanceledException` (the data writes give the connection's window back),
  `TryWriteFarewellDataAsync` answers `false`, `ResetAsync` and `WriteFarewellResetAsync` do nothing, and a body
  read replenishes no stream window (the connection's is still replenished as `DATA` arrives).
  `Http2FrameWriter.TryWriteHeaderBlockAsync` and `TryWriteStreamFrameAsync` ask while they hold the connection,
  the former before HPACK encodes, so the client's dynamic table stays in step, and a block once begun is one
  write, never cut off. The connection's own answer to frames a client sends on a reset stream may still be
  `RST_STREAM`. When the exchange
  is cancelled (shutdown, `--idle-timeout`, `--max-time`) every write is cut off;
  `IsExchangeCancelled` tells a handler so, and it may then end its stream once with
  `WriteFarewellTrailersAsync`, `WriteFarewellResetAsync` or `TryWriteFarewellDataAsync` (one `DATA` frame ending the stream, only when both send windows hold it, else `false` and nothing written; BL-2877), each on its own
  `FarewellWriteDeadline`, before the connection's `GOAWAY` (ADR-0116 amendment 1, BL-886).
  `TryWriteLimitRefusalAsync` writes a limit's refusal within the same one second, the
  `RST_STREAM` `NO_ERROR` of a request still arriving included; given up on, it answers `false`
  and the whole connection ends with nothing more written, no `GOAWAY`, no completion of writes
  and no abort (ADR-0006 amendment 7; BL-2206). No other write has a deadline.
- `IHttp2ExtendedConnectHandler` and `Http2ExtendedConnectSession` - extended `CONNECT` (RFC 8441;
  ADR-0227 decision 1; BL-2779). `Http2ConnectionServer`'s optional fourth constructor argument is
  the handlers, each naming one `:protocol` (two naming one throw `ArgumentException`). With any,
  the server's first `SETTINGS` also carries `SETTINGS_ENABLE_CONNECT_PROTOCOL` (0x8) = 1, once,
  never lowered; with none the server is byte for byte what it was and a `:protocol` is a stream
  error `PROTOCOL_ERROR`. A `CONNECT` with `:protocol` needs `:scheme`, a `:path` and `:authority`
  (else the same stream error, as is `:protocol` on another method or a `connection` or `upgrade`
  field); `Http2RequestHead.Protocol` carries it and `Target` is the `:path`. A handler's
  `ServeSessionAsync` gets the session (`Head` and `RequestStream`, whose `ReadBodyAsync`,
  `WriteDataAsync` and `ResetAsync` are the tunnel under flow control: END_STREAM is an orderly
  close, `RST_STREAM` `CANCEL` an abort); a `:protocol` no handler names is answered `501` with
  `content-length: 0` and END_STREAM. The library knows nothing of WebSocket: the handler checks
  `:scheme` against its listener and answers the handshake (BL-2780).
- `Http2ConnectionRefusal` - refuses a connection past a connection limit (ADR-0081 decision 5's
  "Too many connections" row; BL-601): `WriteAsync(connection, fields, token)` reads the frames
  after the preface up to the client's first `HEADERS`, then writes an empty `SETTINGS`, the given
  fields as that stream's header block with `END_STREAM`, and `GOAWAY` naming that stream,
  `NO_ERROR`, and half-closes; a close or a malformed frame first writes nothing, and the
  caller's deadline token bounds the whole of it.
- `Http2RequestBytesRedactor` - what the exchange log may write of a client's HTTP/2 bytes
  (ADR-0182); its class remarks say what it withholds and how much it holds back. It always withholds
  `HttpWithheldHeaderNames.Credentials` and takes further field names from whoever makes it (gRPC,
  DNS over HTTPS and the HTTP proxy pass `ApiKeysAndSessionTokens`; amendments 13 and 18).
- `Http2ConnectionPreface` (tells the 24 preface bytes from an HTTP/1.x head),
  `Http2SettingsPayload` (decodes an `HTTP2-Settings` payload), `Http2Setting`,
  `Http2SettingIdentifier`, `Http2ErrorCode`, and `Http2RequestHeadMapping`; `Surl.Http3` keeps
  its own copy of the mapping for HTTP/3, `Http3RequestHeadMapping`, since it may not reference this library.

Internal: the frame codec (`Http2Frame` and its records, `Http2FrameEncoder`, `Http2FrameReader`,
`Http2FrameParser`, `Http2FrameMalformations`, `Http2FrameWriter`, which owns the HPACK encoder),
`Http2Stream`, `Http2RequestBody`, `Http2SendWindows`, `Http2ConnectionError` and
`Http2HeadTimeoutDelay`. They are visible to `Surl.Http2.UnitTests` and to
`Surl.Protocol.Http.UnitTests`, which drives the connection through the HTTP server with bytes
recorded from pinned upstream curl and encodes and parses frames with this codec to do it, and
to `Surl.Protocol.HttpProxy.UnitTests`, which drives the HTTPS proxy's HTTP/2 connection the same
way (BL-939). `Http2RequestHead.Scheme` carries the request's `:scheme`, null for a `CONNECT`, so
a proxy can forward by it (RFC 9113 sections 8.3.1 and 8.5).

`Surl.Http2.UnitTests` owns the HTTP/2 test client (`Http2TestClient`, `Http2TestResponse`,
`Http2TestBytes`, `Http2TestStream`), which `Surl.Protocol.Http.UnitTests` compiles in by link.
Its own tests replay bytes from RFC 9113 and from pinned upstream curl's recording, never from the
Curl port (ADR-0003).

Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener` here: the
connection arrives through the listener seam in `Surl.Protocol.Abstractions`.

`Http2RequestBytesRedactor` takes an optional `claimsTarget` predicate for `:path` (ADR-0182, amendment 38; BL-2787): the `DATA` payloads of a stream whose request it claims are withheld in both directions (`RedactSent` follows the server's frames), sharing the remembered-stream set and cap of `CONNECT` streams.
