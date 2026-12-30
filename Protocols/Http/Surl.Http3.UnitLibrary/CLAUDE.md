# Surl.Http3.UnitLibrary

Phase 6.

An HTTP/3 connection on one `Surl.Quic` connection (RFC 9114), hand-built because the base class
library has no public HTTP/3 server framing (ADR-0082), and moved here from `Surl.Protocol.Http`
so the extended servers can share it (ADR-0086 decision 2, BL-410). It holds the frames, the
control and QPACK streams, `SETTINGS`, `GOAWAY` and the ADR-0006 limits of ADR-0082 decision 7,
and hands each request stream to a handler.

Namespace `Surl.Http3`. This library references `Surl.Protocol.Abstractions.UnitLibrary`,
`Surl.Quic.UnitLibrary` and `Surl.Qpack.UnitLibrary` and nothing else (ADR-0086 decision 5;
`ProtocolIsolationTests` holds the row). `Surl.Protocol.Http` and `Surl.Extended.Protocol.WebTransport` reference it.

Public, what a server uses:

- `Http3ConnectionServer` - an `IQuicApplicationProtocol`, constructed with an
  `IHttp3RequestStreamHandler`, an `Http3ServerOptions` and the `ExchangeContext`. It opens the
  server's control stream (`SETTINGS` with `SETTINGS_MAX_FIELD_SECTION_SIZE` from
  `--max-message`) and QPACK streams, enforces the client's critical streams' rules, reads each
  request stream's `HEADERS` within the head timeout, answers a field section past
  `--max-message` `:status 431` itself, resets a malformed request `H3_MESSAGE_ERROR`, and calls
  the handler once per well-formed request on a task of its own. A handler that returns with the
  request body still arriving is followed by `STOP_SENDING` `H3_NO_ERROR`. A handler that throws
  ends its own stream only: an answer not ended is reset `H3_INTERNAL_ERROR` (with `STOP_SENDING`
  while the request is still arriving), and the exchange log names the exception (ADR-0198
  decision 4 and amendment 1; BL-2327). So does a handler that throws while serving a client
  unidirectional stream naming no open session: the stream is stopped with `STOP_SENDING`
  `H3_INTERNAL_ERROR`, if anything is left to stop, and the log names the exception (ADR-0198
  amendment 3; BL-2355). On cancellation it
  cuts the streams off, sends `GOAWAY` and closes `H3_NO_ERROR`; with `ShutdownGrace` set it
  drains instead (BL-894, ADR-0117 decision 6): every extended CONNECT session is marked
  shutting down and its `AddShutdownWrite` writes are awaited for at most the grace (one that
  throws `InvalidOperationException`, a stream already ended, is logged), then `GOAWAY`, then streams are
  still accepted and served until the request streams open at `GOAWAY` are done or the grace
  (from the cancellation, on the exchange's clock) has passed, then the rest are cut off and it
  closes `H3_NO_ERROR`. The exchange log says surl closed the connection only when
  `QuicApplicationConnection.CloseAsync` answers that it sent the close (BL-3065). When the client's `CONNECTION_CLOSE` or the QUIC idle timeout
  ended the connection it says which, the client's close with its code (`H3_NO_ERROR` told apart from an
  error) and its reason phrase escaped and cut at 256 bytes (`Http3ClientCloseNote`; BL-3068). When the
  QUIC connection closed itself for a broken QUIC or TLS rule, it says surl closed it, with the error
  code, any TLS alert and the rule (`Surl.Quic`'s `QuicCloseNote`; BL-3069). The HTTP/3 server starts only
  once the handshake completes; a failed one is noted by the serving engine (BL-3070).
- `Http3ServerOptions` - `ServerFieldValue`, the `server` field of the `431` and `501` the
  connection writes itself (the HTTP server sets `surl`; null leaves it out);
  `ExtendedConnectHandlers` (BL-411, ADR-0086 decision 3), empty by default; and
  `FurtherSettings`, identifier and value pairs sent after the derived `SETTINGS`, empty by
  default; and `ShutdownGrace`, null by default (no drain). The HTTP server sets none of the
  three, so its bytes are unchanged.
- `IHttp3ExtendedConnectHandler` - one `:protocol` (RFC 9220), with an optional
  `BidirectionalStreamSignal` and `UnidirectionalStreamType` (WebTransport's `0x41` and `0x54`),
  `ServeSessionAsync` and `ServeStreamWithoutSessionAsync`. With one registered: `SETTINGS` add
  `ENABLE_CONNECT_PROTOCOL` (0x08) = 1 and `H3_DATAGRAM` (0x33) = 1 before `FurtherSettings`;
  `:protocol` is accepted on a `CONNECT` with `:scheme`, `:authority` and a non-empty `:path`
  (otherwise `H3_MESSAGE_ERROR`; with none registered `:protocol` stays an unknown pseudo-header);
  an unregistered `:protocol` is answered `:status 501`, `content-length: 0`, FIN, then
  `STOP_SENDING` `H3_NO_ERROR`; each QUIC `DATAGRAM` is read as a quarter stream ID and payload
  (cut short or past 2^60 - 1 closes `H3_DATAGRAM_ERROR`; one for no open session whose stream is
  not yet accepted, or accepted and not yet decided, is held for it, 64 a connection, each for at
  most `--head-timeout`, handed over in order when that session opens, and dropped with a log note
  past either or once the stream turns out an ordinary request or a refused session; one for a
  decided stream - a request, a refused or ended session - is dropped at once, BL-894); a stream opening with a registered signal (only as its first integer; later it is
  `H3_FRAME_ERROR`, also as a frame type after `HEADERS`) or of a registered unidirectional type is
  read past its session ID and handed to that handler's open session, else to its
  `ServeStreamWithoutSessionAsync`; a session ID that is not a client bidirectional stream ID
  closes `H3_ID_ERROR`. The composing server must also set `Surl.Quic`'s `MaxDatagramFrameSize`.
- `Http3ExtendedConnectSession` - open from the `CONNECT`'s arrival until `ServeSessionAsync`
  returns: `Id`, `Head` (`Protocol` set), `RequestStream` (to answer and end it),
  `ReadClientSettingsAsync`, `ReadCapsuleAsync` (every type returned, the handler drops unknown
  ones; past `--max-message` resets `H3_EXCESSIVE_LOAD`, a FIN inside one `H3_MESSAGE_ERROR`),
  `WriteCapsuleAsync` (one `DATA` frame), `ReceiveDatagramAsync` (128 wait, oldest dropped),
  `SendDatagramAsync` (quarter stream ID prefixed), `SendHttpDatagramAsync` (BL-2687: a QUIC
  `DATAGRAM` when the client sent `H3_DATAGRAM` = 1 and the frame fits its `max_datagram_frame_size`,
  else a `DATAGRAM` capsule, else dropped and `false`; the proxy's way to send, since it never requires
  datagrams), `AcceptStreamAsync` and
  `OpenUnidirectionalStreamAsync` (type and session ID written first); and (BL-894)
  `CloseConnection` (the whole connection, `CONNECTION_CLOSE` with the handler's code, e.g.
  `WT_REQUIREMENTS_NOT_MET` cast to `Http3ErrorCode`), `IsShuttingDown` and `AddShutdownWrite`
  (a write awaited before `GOAWAY` at shutdown; false once shutdown has begun).
  A stream for a session that has ended is refused, never left waiting (BL-2861): the session is
  removed and ended in one step under the connection's gate, so a stream either finds no open session
  and goes to `ServeStreamWithoutSessionAsync`, or was queued before the end and, still not accepted,
  is taken off the queue and handed to the same method (WebTransport resets it `WT_SESSION_GONE`,
  draft-ietf-webtrans-http3-16 section 6). A refusal that throws is logged and does not stop the rest.
- `Http3SessionStream` - a claimed stream past its header: `Id`, `SessionId`, `Stream`,
  `ReadAsync`, `WriteAsync`, `ResetAsync`, `ResetAtAsync`, `StopSendingAsync`. `Http3Capsule` -
  type and value, with `DatagramType` 0x00.
- `IHttp3RequestStreamHandler` and `Http3RequestStream` - a stream as its handler sees it: `Id`,
  `Head` (an `Http3RequestHead`, mapped and validated by `Http3RequestHeadMapping`, this library's
  copy of `Surl.Http2`'s rules), `IsRequestBodyAnnounced`, `ReadBodyAsync` (the `DATA` pieces as
  asked for, unknown frames skipped and trailers dropped, with `HasContentLengthMismatch` and
  `HasRequestBodyEndedEarly` once it ends), `WriteHeadersAsync`, `WriteDataAsync` (one `DATA`
  frame; empty with `endStream` sends the `FIN` alone), `CreateResponseBodyStream` (each write one
  `DATA` frame; like every write it waits while more than `QuicApplicationConnection.MaxUnsentLength`
  would wait unsent for the client's credit, BL-710), `ResetAsync` (`RESET_STREAM` and `STOP_SENDING`, a stream error) and
  `ResetResponseAsync` (`RESET_STREAM` alone, for an answer that cannot be finished), and
  `HasClientStoppedAnswer`: the client sent `STOP_SENDING`, so every write throws `InvalidOperationException`,
  which a writer that outlives the answer asks about (BL-2970). `UntilClientAbandonsAsync` runs work that neither
  reads nor writes the stream, such as a fault rule's delay, with a token the client's `RESET_STREAM` or
  `STOP_SENDING` cancels (BL-3123). The token a handler is given is not cancelled by either, so a login is never
  cut short by one.
- Plaintext notes of received bytes are redacted by `Http3RequestBytesRedactor` (ADR-0182 Amendments 4, 14, 21, 22,
  35 and 37, BL-1424, BL-1718, BL-1762, BL-1773, BL-1775 and BL-1788): a `HEADERS` payload carrying a secret field, and that field's value in decoded
  header text, are written as `****`. It is an `IStreamlessAndFramePayloadReceivedBytesRedactor`: a QUIC datagram
  (`RedactStreamlessBytes`) and a `DATA` payload (`RedactFramePayload`) can carry no secret field, so both are written
  as received, whatever they hold. It is an `IDecodedTextReceivedBytesRedactor`: the engine gives decoded header text
  to `RedactDecodedText`, so it is redacted whatever field comes first, and `Redact` reads its bytes as frames only. The secret fields are `HttpWithheldHeaderNames.Credentials` plus any further names the
  redactor is made with: none from `Surl.Protocol.Http`'s `Http3ProtocolServer`, `ApiKeysAndSessionTokens` from the
  WebTransport server. It is an `IStreamReceivedBytesRedactor`: `RedactStream` follows each client bidirectional
  stream's frames across chunks (one `Http3StreamFrameRedaction` per remembered stream), withholds a `HEADERS` payload
  that is not whole in the chunk completing its frame header, and judges each unidirectional stream chunk alone. The
  exception is a session stream, one whose first integer is the marker the redactor was made with for that direction
  (WebTransport gives `0x41` and `0x54`; the HTTP server gives none, so `0x41` stays an unknown frame type): from the
  chunk completing that integer it is logged as received while remembered. At most 4,096 streams of each direction are
  remembered (`Http3RememberedStreams`): bidirectional ones part-way through a frame, and every stream of a direction
  that has a marker. One more forgets the lowest stream ID; a stream not remembered at or below the highest forgotten
  ID is `****` if bidirectional, and judged chunk by chunk if unidirectional.
- The decrypted-bytes sink (ADR-0169 decision 1; BL-1270): `Http3RequestStreamServer` reports each decoded
  request header list as `Decoded` received, `Http3RequestStream.WriteHeadersAsync` each response header
  list as `Decoded` sent, and each DATA payload read or written as `Decrypted`, all with the stream id,
  through `ExchangeContext.DecryptedBytes`. A payload read goes through `ReceivedFramePayload`, not `Received`,
  because it is not the stream's next bytes (ADR-0182, amendment 21). Header text (`Http3DecodedHeaderText`) is one `name: value`
  CRLF line per header in order, then a blank line; a CR or LF inside a name or value (malformed by RFC 9114) is written as `\r` or `\n`, so a header never takes a second line (ADR-0182, amendment 22). The 431 and
  501 answers the connection writes itself are not reported. The default sink discards, and frames sent are unchanged.
- `Http3ErrorCode`, `Http3RequestHead` (with `Protocol` and `Scheme`, the `:scheme` as sent, null
  for a plain `CONNECT`), `Http3RequestHeadMapping`.

Internal: `Http3RequestStreamServer`, `Http3StreamReader` (throws `Http3ConnectionException` for a
rule that ends the connection, `Http3StreamAbandonedException` for a stream the client reset),
`Http3FieldSections` (QPACK with no dynamic table), `Http3ExtendedConnect` (one connection's
registrations, open sessions and the client's `SETTINGS`), `Http3FrameWriter`, `Http3FrameType`,
`Http3FrameHeader`, `Http3FrameLimit`, `Http3StreamFrameRedaction`, `Http3StreamOpening` (whether a stream's first
integer is a session marker), `Http3RememberedStreams` (the bounded memory of one direction's streams),
`Http3Settings`, `Http3DataStream` and `Http3HeadTimeoutDelay`. They are visible to `Surl.Http3.UnitTests`, to
`Surl.Protocol.Http.UnitTests`, which drives the connection through the HTTP server, and to
`Surl.Extended.Protocol.WebTransport.UnitTests`, which drives it through the WebTransport server.

`Surl.Http3.TestClient.UnitTests` (ADR-0228) owns the in-memory HTTP/3 test client (`Http3TestQuicClient`,
`Http3TestResponse`, `UnitTestQuicClient`, `UnitTestTls13Client`), which starts from pinned
upstream curl's recorded Initials (`Fixtures/h3-client-initial`, embedded from the same project) and which `Surl.Http3.UnitTests`, `Surl.Protocol.Http.UnitTests`, `Surl.Extended.Protocol.WebTransport.UnitTests`, `Surl.Extended.Protocol.Masque.UnitTests`, `Surl.Api.UnitTests` and `Surl.Mcp.UnitTests` reference. Its
own tests drive the connection with handlers of their own, never the Curl port (ADR-0003).

Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener` here: the
QUIC connection arrives from `Surl.Quic`'s `QuicDatagramFlowServer` over the listener seam.

`Http3RequestBytesRedactor` takes an optional `claimsTarget` predicate for `:path` and is an `IStreamSentBytesRedactor` (ADR-0182, amendment 38; BL-2787): `DATA` payloads of a claimed request stream are `****` in the stream's received and sent bytes and in `ReceivedFramePayload`/`SentFramePayload` pieces. `Http3StreamFrameRedaction.IsClaimed` remembers the stream; `Http3SentStreamFrames` follows the sent frames across chunks; `RedactFramePayload` now takes the stream ID.
