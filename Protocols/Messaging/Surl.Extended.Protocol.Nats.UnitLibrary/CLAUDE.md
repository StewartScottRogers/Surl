# Surl.Extended.Protocol.Nats.UnitLibrary

An extended server (ADR-0083) for the `nats` and `natss` schemes the Curl port adds, which
upstream curl does not have; `Surl.Composition`'s `ExtendedProtocolServers.Registrations` registers it
(BL-528), so `surl` serves both schemes unless `SURL_EXTENSIONS=0`.
ADR-0113 decides how. It is judged by the NATS client protocol page
(<https://docs.nats.io/reference/reference-protocols/nats-protocol>, read 2026-11-05), never by
the Curl port's output, and its unit tests replay lines written by hand from that page.
`Documentation/Conformance/Extended/Nats.md` traces each requirement to its test.

It references `Surl.Protocol.Abstractions` and `Surl.MessageBus` (BL-526): `NatsServer` takes
the one `MessageBus` the process shares, never a static or a second one.

INFO, CONNECT and keep-alive (BL-525, ADR-0113 decisions 0, 1, 2, 3, 5 and 7):

- `NatsServer` is the `IConnectionProtocolServer` for `nats` and `natss`; its remarks list
  every answer.
  It draws its 22-character `ServerId` once, and numbers connections from 1 for `client_id`.
- `NatsServerConnection` answers one connection: INFO, then CONNECT within the head timeout
  (`-ERR 'Authorization Timeout'` without one), then PING, PONG and blank lines until the client
  closes. Its own PING goes out every `NatsServerOptions.PingInterval` (a quarter of the idle
  timeout, 120 s when it is off); at an interval with `MaxUnansweredPings` (2) unanswered it
  sends `-ERR 'Stale Connection'` and closes. However the pinging ends, reading stops with it.
- `NatsInfo` writes the INFO line: the ADR's fields in its order, `version` fixed at `2.10.0`.
- `NatsControlLineReader` reads lines ending in CR LF or a bare LF, however they are split,
  and throws `-ERR 'Maximum Control Line Exceeded'` for one over `--max-line` (ending
  included) as soon as that is certain. `--max-line 0` is no limit: only a line longer than one
  array holds (`Array.MaxLength`) is refused so, and the buffer's doubling stops there.
  `NatsControlLine` upper-cases the operation.
- `NatsConnectOptions` reads CONNECT's JSON with `Utf8JsonReader`: field names match
  case-insensitively, unknown fields and `null`s are ignored, a known field of the wrong type is
  `-ERR 'Parser Error'`. `ToPasswordLogin` gives the login: `user` and `pass`, else
  `auth_token` as the empty-name account's password, else none.
- CONNECT is judged in this order: parse, then the login (an NKey or JWT, or any refusal from
  `IAuthenticationPolicy`, is `-ERR 'Authorization Violation'`), then `protocol` (0 or 1),
  then `no_responders` without `headers`. Every `-ERR` but those of a later task closes
  through `NatsProtocolViolationException`, whose message goes to the exchange log only.
- After CONNECT, an operation other than PING, PONG, PUB, HPUB (only under `headers`), SUB and
  UNSUB is `-ERR 'Unknown Protocol Operation'`, as are INFO, MSG, HMSG and a second CONNECT.

Publishing and subscribing through the shared bus (BL-526, ADR-0113 decisions 4 and 7):

- Every byte a connection sends goes through its `NatsOutbox`, in order, written by one writer.
  A bus delivery is queued there without blocking. One entry at a time may take the unwritten
  bytes past `NatsServerOptions.MaxPendingBytes` (64 MiB) uncounted, so a reading subscriber
  receives a delivery of `max_payload` or more (ADR-0113 amendment 1); the next entry past the
  bound while it waits overflows the outbox, the write in progress is cancelled, reading stops,
  and the server writes `-ERR 'Slow Consumer'` before it closes. However the writing ends,
  reading and pinging stop with it. A delivery that does not fit in one array with its message
  line is not sent or counted, only noted (`NatsMessageLine.Encode` returns null).
- Every `-ERR` that closes the connection has `NatsServerOptions.ClosingErrorWriteDeadline` (one
  second, on the exchange's `TimeProvider`; BL-2140, ADR-0006 section 5 and amendment 3) to be
  written and the writes completed; past it the log says so and the exchange ends without an
  abort. A violation or `'Stale Connection'` goes through the outbox (`EnqueueClosingError`), the
  deadline running from the error over the bytes queued ahead of it; the slow consumer's and the
  two `natss` pre-TLS errors are written directly (`WriteClosingErrorAsync`).
- `NatsPublishArguments`, `NatsSubscribeArguments` and `NatsUnsubscribeArguments` read the
  arguments through `NatsOperationFields`; the wrong field count or a size that is not a
  non-negative decimal integer is `-ERR 'Parser Error'`, then close. A PUB or HPUB total over
  `max_payload` (the smallest of `--max-message`, 0 being no bound of its own, the bus's
  `MaxMessageBytes` and `Array.MaxLength` less `NatsMessageLine.ReservedLineBytes`, 64 KiB) is
  `-ERR 'Maximum Payload Violation'`, then close, before the payload is read;
  `NatsControlLineReader.ReadPayloadAsync` then reads it by count and requires CR LF after it.
- Subjects map through `MessageBus.Names` for the connection's scheme. An unmappable PUB or HPUB
  subject or reply-to is `-ERR 'Invalid Publish Subject'`; an unmappable SUB subject, or one with
  `*` or `>` inside a longer token (`NatsSubjects.HasOnlyWholeTokenWildcards`), is
  `-ERR 'Invalid Subject'`; both keep the connection.
- The bus connection names its exchange (`BusExchange.Of`, BL-2999), so a PUB or HPUB, and the deliveries and queue
  copies it causes, carry the publisher's ID; SUB, UNSUB and the connection's end change nothing on the bus.
- The bus connection is made for the login's account (the empty name for a token, none when
  anonymous). A publish or subscribe `--topic-access` refuses is
  `-ERR 'Permissions Violation for Publish to <subject>'` / `... Subscription to <subject>`, a SUB
  past the bus's subscriptions per connection `-ERR 'Maximum Subscriptions Exceeded'` (both
  kept), and any other refused publish `-ERR 'Resource Limit Exceeded'`, then close.
- `NatsClientSubscription` is one SUB: its `sid`, its subject as sent, its bus subscription
  (made with `noLocal` under `echo: false`, the queue group as the bus's group) and its count
  for UNSUB's `max_msgs`. A SUB reusing a live `sid` is ignored.
- An HPUB's header block is the bus message's native form in format `nats`, byte for byte, and
  `NatsHeaderBlock.Parse` also gives its `Name: value` lines to other protocols. A delivery is
  HMSG with that block, or with `NatsHeaderBlock.Encode` of another protocol's headers, when
  CONNECT set `headers`; otherwise MSG with the payload only (`NatsMessageLine`). A topic NATS
  cannot name is not delivered, and a response topic it cannot name is left out.
- Under `no_responders`, a request no live subscription took gets `HMSG <reply-to> <sid> 16 16`
  with `NatsHeaderBlock.NoResponders` on each of the requester's own subscriptions matching the
  reply-to (`NatsSubjects.Matches`), in ordinal order of `sid`.

The chosen-error fault (BL-1031, ADR-0124 decisions 4 and 9):

- `NatsServerConnection.Faults.cs` asks `ExchangeContext.Faults` at a `FaultStage.Command` point for
  each PUB and HPUB once its payload is read, and each SUB, before the bus is touched: the
  operation as `Command`, the subject as sent as `Path`, `ReportedListenUrl.Format` of the listen URL,
  and the account only when `IAuthenticationPolicy` accepted the login (a token or login accepted
  unchecked carries none).
- A matching `error` rule whose reply is `-ERR` text (not empty, no `'`, CR or LF) answers
  `-ERR '<reply>'`, publishes or subscribes nothing, keeps the connection and publishes one
  `FaultAppliedEvent`. Any other rule (another kind, or unquotable text) is noted in the exchange log and not applied.
- The command stage goes through `CommandStageFaults` (ADR-0141): a `delay` rule holds the operation for its `ms`
  on the exchange's clock with the idle clock paused, then serves it as usual; a `drop` rule aborts the
  connection, `NatsOutbox.Abandon` discards everything queued and reading stops, so no `+OK` or other reply follows.
  Each publishes one `FaultAppliedEvent`.
- After a `drop` rule `ServeAsync` ends by returning, not by throwing (ADR-0141 decision 2: the server ends the
  session), whichever way a write the abort cut off ends: its `IOException` is not rethrown. Operations the
  client had already sent behind the dropped one are not served, and no slow-consumer `-ERR` is tried. A failed
  write with no `drop` still leaves `ServeAsync` as its exception.

`natss` over TLS (BL-527, ADR-0113 decision 6):

- `nats` never offers TLS: INFO says `tls_required: false` and `tls_available: false`, and the
  server never peeks or upgrades. On `natss`, `NatsInfo.TlsRequired` is `true`.
- On `natss`, `NatsServerConnection` settles TLS before the outbox's writer starts, so no write
  is pending when the handshake begins. It peeks (`IConnection.PeekByteAsync`, BL-734) for
  `NatsServerOptions.TlsFirstWait` (50 ms): any byte means TLS first, and the handshake runs at
  once with INFO sent inside TLS. Otherwise it writes INFO in plain text and peeks again for the
  head timeout: `0x16` starts `UpgradeToTlsAsync`, any other byte is
  `-ERR 'Secure Connection - TLS Required'`, then close, and a half-close closes quietly.
- The head timeout runs from accept, the handshake included, and ends with CONNECT's line. No
  handshake begun by then is `-ERR 'Authorization Timeout'`; a handshake cut off part-way closes
  with no bytes, and a failed one surfaces as `TlsHandshakeException` for the engine to note.
- Its tests use `UnitTestTlsClientConnection` over `InMemoryConnection`'s stand-in upgrade: the
  first chunk (a stand-in ClientHello, or plain text) is consumed by the handshake.

The exchange log never holds a CONNECT `pass` or `auth_token` (ADR-0182, BL-1458): `NatsServer` implements
`IExchangeBytesRedactingServer` with a `LineBytesRedactor` over `NatsConnectLineRedactionRule`, which masks those two
top-level JSON values as `****` inside their quotes (a whole unreadable argument as `****`) and logs the rest, `user`
included, as received. A line ending in a bare LF is judged on its own and logged as it arrives (BL-1757, BL-1761):
the server creates its `LineBytesRedactor` with `endsLineAtBareLineFeed`, as `NatsControlLineReader` ends a line.

Bus files (BL-2955): after each PUB or HPUB on the bus the connection calls `MessageBus.SaveChangesAsync`,
never cancelled, before `+OK`; `StorageFailed` is noted and serving goes on.
