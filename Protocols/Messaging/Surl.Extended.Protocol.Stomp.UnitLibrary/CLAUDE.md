# Surl.Extended.Protocol.Stomp.UnitLibrary

An extended server (ADR-0083) for the `stomp` and `stomps` schemes the Curl port adds, which upstream curl
does not have. `surl` serves both: `Surl.Composition`'s `ExtendedProtocolServers` registers `StompServer` for
`stomp`, and `stomps` is the same server over a connection that is TLS from the first byte.
ADR-0118 decides how. It is judged by the STOMP 1.2 specification
(<https://stomp.github.io/stomp-specification-1.2.html>, read 2026-11-05), never by the Curl
port's output, and its unit tests replay frames written by hand from that specification and its
examples. `Documentation/Conformance/Extended/Stomp.md` traces each requirement to its task.

It references `Surl.Protocol.Abstractions` and `Surl.MessageBus`, the bus every messaging
server of one `surl` shares; `StompServer` takes the bus in its constructor.

Frame codec and connection negotiation (BL-531, ADR-0118 decisions 0 to 3, 6 and 8):

- `StompServer` is the `IConnectionProtocolServer` for `stomp` and its refusal writer (ERROR
  `Too many connections`); its remarks list every answer.
- `StompServerConnection` answers one connection: CONNECT or STOMP within the time
  `ExchangeContext.GetFirstHeadTimeLeft()` gives when the read starts (ADR-0006 amendment 6; BL-2237:
  the whole head timeout, less the time since `FirstHeadClockStartTimestamp` when that is set; an
  infinite head timeout never ends the wait; a connection with no complete CONNECT in that time is
  closed with no bytes; later frames have no head timeout), the version, `heart-beat` and login checked in that order,
  CONNECTED (`version`, `heart-beat` but in 1.0, a 32-hex-digit `session` drawn from `ExchangeContext.Identifiers`, so a seeded instance repeats it, `server:surl`),
  then frames until DISCONNECT (RECEIPT first when it carries `receipt`), the client's close, a
  silent heart-beating client, a slow consumer or an ERROR. Every ERROR is written escaped by
  the negotiated version, writes are completed, and the server lingers up to `Linger` (1 s) on
  the `TimeProvider`, discarding what the client still sends.
- The write deadline (ADR-0006 amendment 3; BL-2141): every ERROR the connection closes for has
  `StompServerOptions.ErrorWriteDeadline` (1 s) on the `TimeProvider`, from the violation (bytes
  queued ahead included; it cancels the outbox's writer) or from the slow consumer's cut-off, to
  be written and the writes completed. Past it the log says so and the connection closes with no
  linger, never aborted. The exchange's cancellation still ends the write at once. The
  connection-limit refusal's deadline is the engine's.
- `StompFrameReader` reads frames: LF or CR LF, EOLs between frames skipped, any split across
  reads; headers decoded by `Version` (never on CONNECT or STOMP; nothing before a version), the
  first of a repeated name kept; `content-length` bodies with NULs; limits `--max-line` (EOL
  included; 0 for none), `MaxHeaders` (128) and the body bound the connection gives it: the
  smaller of `--max-message` (0 is off) and the bus's `MaxMessageBytes`, judged from
  `content-length` before the body is read, or as it is read without one, its ERROR carrying
  `receipt-id` when the frame carried `receipt` (BL-2169), so the bus never finds a SEND too
  large. The `Malformed frame` ERROR for a bad `content-length`, or for no NUL after a
  `content-length` body, carries `receipt-id` the same way (BL-2174), and so do `Header line too long`,
  `Too many headers` and `Malformed frame` (no colon, undefined escape, invalid UTF-8) for a header line
  after a `receipt` header (BL-2301); a `receipt` after the breaching line is never read, and a breach in the
  command line names none. A line, or a body with its NUL, never passes `Array.MaxLength` bytes. A part frame at
  end of stream is dropped.
- `StompFrameWriter` writes frames with LF line ends and a NUL, escaping by a version or not at all.
- `StompHeaderEscaping` is "Value Encoding" by version; `StompVersionNegotiation` chooses the
  version; `StompHeartBeat` reads and writes the `heart-beat` header; `StompErrors` holds the
  ADR's fixed `message` texts and the version ERROR.
- `StompServerOptions.HeartBeatWanted` is a quarter of the idle timeout, 30 s when it is off.

Routing through the bus (BL-532, ADR-0118 decisions 4 to 8):

- `StompServerConnection.Routing.cs` serves SEND, SUBSCRIBE, UNSUBSCRIBE, ACK, NACK (not in
  1.0), BEGIN, COMMIT, ABORT and DISCONNECT, and answers a `receipt` with RECEIPT once the frame
  took effect. `/topic/<t>` maps through `MessageBus.Names` for the scheme (aliases included) to
  a live bus subscription; `/queue/<q>` is the bus queue, declared durable on first SEND or
  SUBSCRIBE after the `$queue/<q>` access check, with competing consumers started after the
  SUBSCRIBE's RECEIPT. Every bus refusal is ERROR then close: `Access refused`,
  `Too many subscriptions`, otherwise `Resource limit exceeded`.
- `StompAckMode`: `auto` acknowledges a queue delivery once the transport has taken its MESSAGE; `client`
  settles cumulatively per subscription and `client-individual` singly, each outstanding message
  a `StompOutstandingMessage`. ACK and NACK name `id` in 1.2 and `message-id` before; an unknown
  one is ignored. NACK requeues a queue message and drops a topic one. Ending a subscription
  (UNSUBSCRIBE or the connection's end) disposes its bus consumer, which puts its unacknowledged
  messages back; an `auto` consumer is stopped at once and disposed only behind the writes already queued
  (at the connection's end, once the writer has ended), so a MESSAGE never written stays in its queue and one
  written is not delivered again (BL-2958).
- `StompTransaction` holds a transaction's SEND, ACK and NACK frames for COMMIT: at most
  `MaxOpenTransactions` (100) open and `--max-filesize` held body bytes; open ones are aborted
  when the connection ends.
- `StompMessageFrames` turns a SEND into a bus message (QoS 1, `content-type`, other headers in
  order) and a bus message into MESSAGE (`destination`, `message-id`, `subscription`, `ack` in
  1.2 client modes, `content-type`, `content-length`, then the bus headers but STOMP's own, any
  holding U+0000 and, in 1.0, any it cannot write unescaped).
- Once connected, every byte goes through one `StompOutbox`, bounded at `PendingBytesLimit`
  (64 MiB): past it the connection is cut off with a best-effort ERROR `Resource limit exceeded`.
- `StompServerConnection.HeartBeats.cs` sends an EOL every `max(1000, cy)` ms in which nothing
  else was queued, and closes with no bytes when nothing arrived for twice `max(cx, sy)` ms,
  timed from `StompFrameReader.LastReceivedAt`.

Faults (BL-1062, ADR-0124 decisions 4 and 9): `StompFrameFaults` asks `ExchangeContext.Faults` for each
frame after login (`command` the frame's command, `path` its `destination`, the account). A delay holds the
frame; a drop ends the connection once what is queued is written; an `error` rule whose reply is one line of
text answers ERROR with it as `message` (and `receipt-id`) and closes. Each publishes a `FaultAppliedEvent`.

The exchange log never holds a CONNECT or STOMP `passcode` (ADR-0182, BL-1459): `StompServer` implements
`IExchangeBytesRedactingServer` with `StompConnectPasscodeRedactor`, which (STOMP lines end in LF, so no
`LineBytesRedactor`) holds a header line of the first frame until its LF, masks `passcode`'s value as `****`, keeps
`login` and everything else as received, and passes every byte after that frame's headers through at once.

Exchange naming (BL-2999, ADR-0124 decision 1): the bus connection is made with `BusExchange.Of(context)`, and a
SEND to `/queue/<q>` passes it to `PublishToQueue`, so every bus change names the exchange whose request made it:
SEND (a COMMIT's held SENDs and ACKs name the committing connection's), a queue's declaration, ACK, NACK, an `auto`
acknowledgement, and what a subscription's or connection's end causes. A delivery names the exchange whose request
caused it.

Bus files (BL-2955): after each frame it answers, the connection calls `MessageBus.SaveChangesAsync`, never
cancelled, before the RECEIPT (or before the ERROR of a `COMMIT` refused partway), noting `StorageFailed` and
going on. An `auto` queue delivery is acknowledged and the bus saved again by the outbox's writer, after the
transport took the MESSAGE (BL-2958), so its removal is never written before the client could get it.
However a connected session ends, the bus is saved once more after its bus connection ends, never
cancelled, so the queue messages put back are on disk marked redelivered (BL-2965).
