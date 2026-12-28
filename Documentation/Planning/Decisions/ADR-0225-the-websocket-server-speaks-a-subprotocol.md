# ADR-0225 — The WebSocket server speaks a subprotocol (`Sec-WebSocket-Protocol`)

- **Status:** Accepted
- **Date:** 2026-12-12
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-12, in BL-2763, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21).
- **Builds on:** [ADR-0071](ADR-0071-how-the-websocket-server-answers-upstream-curl.md) (the upgrade and the exchange),
  [ADR-0084](ADR-0084-the-libraries-the-extended-servers-share-for-http-1-1-websocket-and-dtls.md) (`Surl.WebSocket`),
  [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md), [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md)
  decision 3, [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (the stand-in rules and faults),
  [ADR-0134](ADR-0134-how-the-http-rtsp-and-websocket-servers-answer-a-chosen-error.md) decision 3 (a fault's chosen close),
  [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md) (a new event kind),
  [ADR-0182](ADR-0182-surl-withholds-client-passwords-and-tokens-from-its-exchange-log-and-trace-dumps.md) (secrets in logs) and
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (shared stores).
- **Amends:** ADR-0071 decision 2 (the `101` "names no subprotocol" now holds only when none is chosen) and ADR-0002 decision 3's
  table (three rows; decision 2).
- **Acted on by:** BL-2764 (the seam and the negotiation), BL-2765 (`graphql-transport-ws`), BL-2766 (`wamp.2.json`), BL-2767
  (`v12.stomp`), BL-2768 (the option), BL-2769 (the in-process hosts), BL-2770 (`--aihelp`), BL-2771 (upstream curl pin) and the
  one task this ADR files: BL-2876 (the event kind).
- **Oracle:** two kinds. The handshake is upstream curl's and RFC 6455 sections 1.9, 4.1, 4.2.2 and 11.3.4: pinned upstream curl
  8.21.0 (reference build in `UpstreamCurlBuilds.json`) sends `Sec-WebSocket-Protocol` only when given with `-H` (curl's own
  upgrade request adds `Upgrade`, `Connection`, `Sec-WebSocket-Key` and `Sec-WebSocket-Version`); **this ADR measured nothing**,
  so every curl byte below is a plan for BL-2771, which measures it with `Record-CurlExchange.ps1` before any test pins it. The
  message contents are judged by each subprotocol's specification, never by a client's output: graphql-ws `PROTOCOL.md`
  (github.com/enisdenjo/graphql-ws), the WAMP Basic Profile (wamp-proto.org) and STOMP 1.2 (stomp.github.io). **Read status:**
  none of those texts was fetched for this ADR; section numbers and close codes come from the task text and are
  unverified. BL-2764 to BL-2767 each read their text first and correct this ADR's Log where it differs. The Curl port is never a
  client of these tests.

## Context

The book's `ws-subprotocol` recipes need a stand-in that names a subprotocol in the `101` and answers its opening messages.
Read from source on 2026-12-12:

- `WebSocketUpgradeResponder` builds the `101` with `WebSocketUpgradeAcceptance` and no subprotocol; `--ws-echo` only echoes
  and the default sends the file at the path. `Surl.Api` has no WebSocket member.
- `Surl.Protocol.Ws` references only Abstractions, Content, HttpMessage and WebSocket, and no protocol server may reference
  another (`ProtocolIsolationTests`). The extended STOMP server (`Surl.Extended.Protocol.Stomp`) is a protocol server whose
  frame codec is `internal`; it shares `Surl.MessageBus` with MQTT, AMQP and the other messaging servers
  (`new StompServer(policy, bus)`), and the bus already maps `StompDestinationNames`, `MqttTopicNames` and
  `AmqpTopicExchangeNames` to one canonical topic, which is what makes a cross-protocol scenario work.
- The upgrade's login (ADR-0071 decision 1, `IHttpAuthenticationSession`) happens before the `101`.
  `WebSocketUpgradeHeadBytesRedactor` stops at the `101`, so frames after it are logged unchanged today.

## Decision

### 1. The seam, and where each subprotocol lives

- **Seam.** `IWebSocketSubprotocol` in `Surl.WebSocket.UnitLibrary` (the horizontal library the extended servers already share):
  a `Name` (the exact token, compared by ordinal equality) and a `StartSession(WebSocketSubprotocolContext)` returning an
  `IWebSocketSubprotocolSession` that receives each complete client message and writes server messages through the context. The
  context carries the injected `TimeProvider`, `IIdentifierRandom`, the exchange log, the event publisher, the connection's
  account name (from the upgrade's login) and the fault session. The session also gives a `RedactMessage` method so a credential
  in an opening message (a STOMP `passcode`, a `connection_init` token) is written as `****` in the log (ADR-0182).
- **Registration.** Composition builds a `WebSocketSubprotocolSet` (an ordered list of `IWebSocketSubprotocol`) and gives it to
  `WsProtocolServer`; there is no switch on a name anywhere. A new subprotocol is a new class and one registration line.
- **Where they live.** One library each under `Protocols/Http/`, so the WebSocket server stays free of the message bus:
  `Surl.WebSocketSubprotocol.GraphqlTransportWs`, `Surl.WebSocketSubprotocol.Wamp` and `Surl.WebSocketSubprotocol.Stomp` (each
  `.UnitLibrary` with a `.UnitTests`, held to the quality gates). They reference `Surl.Protocol.Abstractions`,
  `Surl.WebSocket` and `Surl.MessageBus`, and never each other or any protocol server. The STOMP one writes its own small STOMP 1.2
  frame codec: a WebSocket message holds one whole frame, so none of the TCP server's stream reading is wanted, and the other
  codec is `internal` to a protocol server it may not reference. **ADR-0002 decision 3's table** gains one row per library with
  those three references; BL-2765 to BL-2767 add each row and its `ProtocolIsolationTests` entry in the same diff.
- `Surl.Protocol.Ws` references the seam only, so `ProtocolIsolationTests` still holds for it.

### 2. Negotiation (RFC 6455 4.1 and 4.2.2)

- The client's `Sec-WebSocket-Protocol` field values (several fields join as one list) are split on commas, trimmed, and each
  must be an RFC 7230 token; an empty element or a non-token is `400` like any malformed upgrade field (a new check in
  ADR-0071 decision 1's order, after `Sec-WebSocket-Version`).
- The server chooses **the first name in the client's order that it serves** (the client lists in preference order, RFC 6455
  section 4.1), and the `101` carries exactly one `Sec-WebSocket-Protocol: <name>` (section 4.2.2: never a list).
- **None served, or none offered:** the `101` carries no `Sec-WebSocket-Protocol` field (section 4.2.2) and the connection
  continues as today: the file or listing at the path, or the echo under `--ws-echo`. Nothing changes for a client that
  offers nothing, or for a server with no subprotocol configured (no option, byte-for-byte as before). A test that wants
  the opposite sets `--ws-subprotocol-required`: an upgrade whose offer names none served is `400` with a fixed text, the log
  names what was offered, and no `101` is sent.
- A chosen subprotocol **replaces** the file and the echo for that connection: its session answers every client message. The
  chosen name and the offered list go on the event stream (decision 5). `PING`, `PONG` and `CLOSE` keep ADR-0071 decisions 5 to 7
  (a subprotocol never sees them). A protocol violation by the client ends the session as the subprotocol's specification says
  (a close code or an `ERROR`/`ABORT`), through the seam, never by throwing.

### 3. The option, its grammar and the configuration model

- `--ws-subprotocol <name>`, repeatable. The names are `graphql-transport-ws`, `wamp.2.json` and `v12.stomp`; any other value
  is a usage error naming the three. The option's order is irrelevant to negotiation (the client's order decides) and a repeated
  name is one. No option means none served. It is accepted with `ws://` and `wss://` listeners and is a usage error
  with any other scheme (as `--ws-echo` is), and it may be given beside `--ws-echo` (decision 2: the chosen subprotocol wins for
  that connection, echo is the fallback for a connection that chooses none).
- `--ws-subprotocol-required` (flag, off) as decision 2 says; it needs at least one `--ws-subprotocol`. Both names are added to
  the `-K` file, `Surl.Api`, `Surl.Mcp` and the control endpoint through the one configuration model; defaults keep today's
  behaviour, and the option only grows (a later `v11.stomp` or `wamp.2.msgpack` is a new accepted name).
- Secure by default: nothing is served unless asked, and no login is bypassed (the upgrade's login runs first). The STOMP and WAMP
  sessions publish to the bus, which is wider than a file download, so each publish and subscribe goes through the same
  `TopicAccessPolicy` the STOMP and MQTT servers use for the connection's account, a refused one answering as that
  subprotocol's refusal; with no account configured the upgrade is already refused (ADR-0032).

### 4. What each subprotocol answers, and where its events come from

**One source for all three: the shared message bus.** No new store, no file format and no WebSocket-specific seeding: a test
publishes through any protocol or `Surl.Api`'s bus seeding, and what a subscriber receives is what a `stomp://` subscriber
would (live delivery plus whatever the bus replays today). Composition passes the shared `MessageBus` to the three libraries and
creates it when the only reason for it is a `--ws-subprotocol`. This is the cross-protocol scenario the book asked for: publish
over `v12.stomp` and consume over `stomp://` or MQTT, or the reverse; `reset`, `snapshot` and `restore` are the bus's.

- **`graphql-transport-ws`** (graphql-ws `PROTOCOL.md`): `connection_init` is answered `connection_ack` (no payload); a second
  `connection_init` closes `4429`; a `subscribe` before it closes `4401`; no `connection_init` within 5 seconds of the
  injected `TimeProvider` closes `4408`; a `subscribe` reusing a live `id` closes `4409`; a malformed message closes `4400`.
  `ping` is answered `pong`. A `subscribe` subscribes to the bus topic named by the payload's `operationName`, or `graphql` when it
  has none, and each message published to that topic is sent as one `next` (`{"id":..,"type":"next","payload":<message>}`), the
  message being a JSON object sent verbatim; a payload that is not a JSON object ends that subscription with an `error` message
  (an array of one GraphQL error) so the failure is visible, never silent. The client's `complete` ends the subscription. The
  server never sends `complete` on its own: the stream is live.
- **`wamp.2.json`** (WAMP Basic Profile, a broker only): `HELLO` gets `WELCOME` (`[2, session, {"roles":{"broker":{}}}]`, the
  session id from the seeded `IIdentifierRandom`); `SUBSCRIBE` gets `SUBSCRIBED` and then an `EVENT` per bus message on the
  topic (the dotted URI maps as an AMQP routing key does, `AmqpTopicExchangeNames`; BL-2766 confirms it); `PUBLISH` with
  `acknowledge` gets `PUBLISHED` and puts the message on the bus (arguments as a JSON array payload); `UNSUBSCRIBE` gets
  `UNSUBSCRIBED`; `GOODBYE` is answered `GOODBYE`; a message before `HELLO`, a second `HELLO`, a refused topic or a malformed
  array is `ABORT` or `ERROR` with a `wamp.error.*` URI as the specification lists, then a close. A dealer's `REGISTER` and `CALL` are
  answered `ERROR` `wamp.error.no_such_procedure`: the role is not served.
- **`v12.stomp`** (STOMP 1.2): `CONNECT` or `STOMP` gets `CONNECTED` (`version:1.2`); `SUBSCRIBE` (`id`, `destination`) subscribes to the bus
  topic `StompDestinationNames` maps the destination to, so a `/topic/orders` here is the topic the `stomp://` server and MQTT see; each
  bus message is a `MESSAGE` with `subscription` and a `message-id` from the seeded random; `SEND` publishes (with `RECEIPT` when
  `receipt` is asked); `UNSUBSCRIBE`, `DISCONNECT` (answered `RECEIPT`, then a normal close) and `ACK`/`NACK` as the `stomp://` server
  does them; a frame before `CONNECT` or a malformed frame is `ERROR` and a close. Heart-beating is not offered (`0,0`).
  `CONNECT`'s `login` and `passcode` are ignored: the upgrade's login decided who is on the connection (decision 3), and `passcode`
  is redacted in the log.
- A server-sent message's text or binary opcode follows the subprotocol: `graphql-transport-ws` and `wamp.2.json` are text,
  `v12.stomp` text (frames are UTF-8 here); a client's binary frame to any of them closes `1003`.

### 5. Stand-in contract (ADR-0124)

- **Embeddable and composable.** The sessions hold no static state; many instances run side by side on port 0, in memory. A
  `ws://` listener with `--ws-subprotocol v12.stomp` and a `stomp://` and `mqtt://` listener in one instance share one bus.
- **Observable.** A new event kind `WebSocketSubprotocolEvent` (BL-2876, ADR-0171's route to `Surl.Api`, `Surl.Mcp` and the
  control endpoint) with a `Kind`: `Negotiated` (the offered list and the name chosen, or none), `ReceivedMessage` and
  `SentMessage` (subprotocol, the message type such as `subscribe` or `SUBSCRIBED`, its id, and the redacted text). The bus's own
  events show the publishes and deliveries.
- **Controllable.** Nothing to seed or reset that the bus does not already do; there is no new store.
- **Fault-injectable.** The existing fault rules apply per listener, account and path with no new key: a delay delays each
  message the session sends; a drop ends the connection; the chosen close (ADR-0134) closes after the `101` as now; a refused
  login becomes the subprotocol's refusal of its opening message (`4401`, `ABORT` `wamp.error.not_authorized`, `ERROR`); a
  chosen error is the same refusal with the rule's text.
- **Deterministic.** Session ids, `message-id`s and publication ids come from the seeded `IIdentifierRandom`; the
  `connection_init` timeout from `TimeProvider`.
- **Open for extension.** The seam in decision 1; a new subprotocol touches no existing class.

### 6. Reach of the in-process hosts and `--aihelp`

- `SurlServerOptions` gains `WebSocketEcho` (bool, `--ws-echo`, absent from `Surl.Api` today),
  `WebSocketSubprotocols` (`IReadOnlyList<string>`, `--ws-subprotocol`, empty by default) and `RequireWebSocketSubprotocol`
  (bool, `--ws-subprotocol-required`); `SurlServerArguments` renders them as the command line does. `start_server`'s `arguments`
  carries the same flags with no new tool, and the event stream shows `WebSocketSubprotocolEvent` to an agent.
- `surl --aihelp websocket` (the existing topic, protocol `ws`) gains the three subprotocols, where their events come from, how
  negotiation picks one, and the relation to `--ws-echo`; its `AiHelpExamples` entry changes with the behaviour in the same diff.

## Consequences

- A test can open `ws://` with `Sec-WebSocket-Protocol: v12.stomp`, `SEND` a frame and read it through `stomp://` or MQTT, with
  nothing but the options above.
- Three more libraries to keep at 100% coverage, and a second small STOMP frame codec; if the two ever drift, a follow-up
  moves the codec into a horizontal library (not filed: nothing is wrong yet).
- WebSocket over HTTP/2 and HTTP/3 (BL-2778 and following) reuses the same seam: negotiation is in the upgrade, not the
  transport.

## Alternatives considered

- **Echo the first offered subprotocol.** Simple, but a client that chose `graphql-transport-ws` then waits for a `connection_ack`
  that never comes. Rejected: the book's request is to speak it.
- **Subprotocol code inside `Surl.Protocol.Ws`.** Rejected: the WebSocket server would reference `Surl.MessageBus` for STOMP and
  WAMP, widening ADR-0002's table for a server that today needs only content and framing.
- **Reference the extended STOMP server from the WebSocket server.** A build break by the isolation rule.
- **Events from files or a new `websocket` store.** A second event source beside the bus the stand-in already shares would split
  the cross-protocol scenario in two; a test that wants fixed events publishes them on the bus.
- **A central `switch` on the name in `WsProtocolServer`.** Rejected by CLAUDE.md's extension rule.
- **Refuse an upgrade that offers nothing served by default.** Rejected: it would change today's behaviour for a server with a
  subprotocol configured beside `--ws-echo`; `--ws-subprotocol-required` is the opt-in.

## Log

- 2026-12-12 (BL-2904): `v12.stomp` serves `/queue/<q>` from the shared bus queues, as the `stomp://` server does, read against the STOMP
  1.2 text ("SEND", "SUBSCRIBE", "ACK", "NACK", "MESSAGE"). This replaces the BL-2767 entry's "`/queue/` is not served" and "`ACK`/`NACK`
  have no other effect" for queues; topics are unchanged. (1) A `SEND` declares the queue durable, after the `$queue/<q>` access
  check (a refused account creates nothing), and publishes to it; a `SUBSCRIBE` declares it the same way and makes one consumer, started
  after the `RECEIPT` is out, so a queue message goes to one subscriber of the queue across sessions and protocols. Refusals are the
  topic ones: `Access refused`, `Too many subscriptions`, `Resource limit exceeded` (too many queues). (2) The `MESSAGE` names
  `destination:/queue/<q>`; under `client` or `client-individual` it carries `ack`, and the message is outstanding before it is sent. An
  `auto` message is acknowledged once sent; one that could not be sent (not text, or the write failed) is never acknowledged, so it goes
  back to the queue with the consumer. (3) `ACK` settles the message its `id` names and, under `client`, every earlier one of that
  subscription (earlier by the order sent, not by id, since ids are drawn at random); under `client-individual` that one alone. `NACK`
  puts it back (requeue). An id naming nothing outstanding, or a topic message, takes effect as before: only the `RECEIPT`. Inside a
  transaction an `ACK` or `NACK` is held, in order with the `SEND`s, until `COMMIT` and dropped at `ABORT`. (4) `UNSUBSCRIBE`, a close
  and a disposed session end the subscription's consumer, which puts its unacknowledged messages back; a later `ACK` of one is ignored.
  The `QueueNotServed` error text is gone. `StompSession` now also takes the `MessageBus` (for access checks and queue publishing).

- 2026-12-12 (BL-2767): built `v12.stomp` (`Surl.WebSocketSubprotocol.Stomp.UnitLibrary`) after reading the STOMP 1.2 specification
  (`stomp/stomp-spec` `src/stomp-specification-1.2.md`, fetched raw on this date: "STOMP Frames" and its Augmented BNF, "Value Encoding",
  "Repeated Header Entries", "Header content-length", "CONNECT or STOMP Frame", "CONNECTED Frame", "Heart-beating", "SEND", "SUBSCRIBE",
  "UNSUBSCRIBE", "ACK", "NACK", "DISCONNECT", "MESSAGE", "RECEIPT", "ERROR"). It differs from decision 4 in these places, and the
  library follows the text: (1) **Heart-beating is implemented, not only declined**: the server offers `heart-beat:0,0` unless the
  subprotocol is built with an interval (`StompSubprotocol`'s third argument, so composition may offer one later), and then, as
  "Heart-beating" says, each direction beats at `MAX` of what its sender can do and its receiver wants, or not at all when either is 0.
  Over WebSocket a heart-beat is a message of nothing but a line end (the specification defines no WebSocket mapping; a client's lone
  EOL is ignored and counts as proof of life), the server's is a `"\n"` text message on the injected `TimeProvider`, and a client silent
  for twice its interval is answered `ERROR` `Heart-beat timeout` and closed `1002`, as the `stomp://` server does. (2) **Only STOMP 1.2
  is spoken**: a `CONNECT` whose `accept-version` (absent means 1.0, "Protocol Negotiation") does not list `1.2` is answered `ERROR`
  `Unsupported protocol version` with `version:1.2`; `host` is not required though "CONNECT or STOMP Frame" says a client must send it
  (a stand-in need not be strict), `login` and `passcode` are ignored and the `passcode` is written `****` in the log and events, and a
  `receipt` on `CONNECT` is ignored ("any client frame other than CONNECT"). (3) **`/queue/` destinations are not served yet**: only
  `/topic/<t>`, which `StompDestinationNames` maps to the canonical topic the `stomp://` server and MQTT see, is; a `/queue/` destination
  is `ERROR` `Queue destinations are not served`, and BL-2904 serves it. (4) **`ACK`/`NACK` need an `id` and have no other effect**: a topic
  message cannot be redelivered; an unknown id is ignored as the `stomp://` server ignores it; a `MESSAGE` to a `client` or
  `client-individual` subscription carries `ack`. `BEGIN`, `COMMIT` and `ABORT` are served (at most 32 transactions open), a `SEND`
  inside one reaching the bus at `COMMIT`. (5) **Closes**: every `ERROR` is followed by a `1002` close ("ERROR": the server must close),
  a binary message gets `ERROR` and `1003` (decision 4), and a bus message whose body is not UTF-8, which a text message cannot carry,
  gets `ERROR` `Message is not text` and `1011` rather than being sent damaged. A body on any frame but `SEND` is an `ERROR` ("Frames":
  only `SEND`, `MESSAGE` and `ERROR` may have one). (6) **`ERROR`** carries `message` (a fixed text), the `receipt-id` of the frame at
  fault, and a plain-text body saying what was wrong. (7) **Ids**: the `CONNECTED` `session` and each `message-id` are drawn from the
  seeded `IIdentifierRandom`, which `StompSubprotocol` takes in its constructor as `WampSubprotocol` does. (8) A subscriber also receives
  what it `SEND`s itself, as the `stomp://` server's does. Each `MESSAGE` follows the answer to its `SUBSCRIBE`. The fault session
  decision 5 mentions is still not in the seam's context; nothing in this library uses a fault rule.

- 2026-12-12 (BL-2766): built `wamp.2.json` (`Surl.WebSocketSubprotocol.Wamp.UnitLibrary`) after reading the WAMP specification's Basic Profile
  (github.com/wamp-proto/wamp-proto, `rfc/text/basic`: Messages, Sessions, Publish and Subscribe, Building Blocks, URI reference, fetched
  on this date). It differs from decision 4 in these places, and the library follows the text: (1) **`CALL` and `REGISTER` are not both
  `no_such_procedure`**: that error is the dealer's answer to a `CALL` with nothing registered, so `CALL` gets it; `REGISTER` is
  `wamp.error.not_authorized` (a register that is not allowed, which the text names), and `UNREGISTER` is
  `wamp.error.no_such_registration` (no registration is ever active); a procedure that is not a URI is `wamp.error.invalid_uri` for all
  three. (2) **Protocol errors** ("Protocol Errors") are `ABORT` with `wamp.error.protocol_violation` and then the transport is
  dropped: the close is `1002`, and `1003` for a binary frame (decision 4's `1003`; "all WebSocket messages MUST BE of type text"),
  never an `ERROR`. A client `ABORT` is not answered and closes `1000`. After `GOODBYE` is echoed (`wamp.close.goodbye_and_out`) the
  connection closes `1000`: the session and the transport share a lifetime here. (3) **Session ids and publication ids are drawn from
  `[1, 2^53]`** ("IDs", global scope) from the seeded `IIdentifierRandom`, which `WampSubprotocol` takes in its constructor rather than
  from `WebSocketSubprotocolContext` (so no record the other subprotocols build changes); subscription ids come from the same
  source, and a second `SUBSCRIBE` to a topic answers the existing id ("SUBSCRIBED" note). (4) **Request ids are not required to be
  sequential** though "Protocol Errors" lists it: the text's own `SUBSCRIBE` example uses `713845233` as a first id, and a stand-in
  that aborted on a test client's ids would be useless; an id must still be in `[1, 2^53]`. (5) **A publisher never receives its own
  event** (`EVENT`) because subscriptions are made with the bus's no-local option. (6) **Bus refusals** map to the text's URIs:
  access denied `wamp.error.not_authorized`, a bad topic `wamp.error.invalid_uri`, too large `wamp.error.payload_size_exceeded`, any
  other (a full store, a subscription limit; the text names no URI) `wamp.error.authorization_failed`; an unacknowledged `PUBLISH` is
  answered with nothing, as "PUBLISH" says. (7) **Topics** are loose URIs (no empty component, no `#`, no whitespace); each maps with
  `AmqpTopicExchangeNames.ToCanonicalTopic`, so one holding `/` or `+` is `invalid_uri`; there are no wildcards (pattern subscription
  is the Advanced Profile) and no retained replay (the Basic Profile sends only future events). (8) **Payloads**: a `PUBLISH`'s
  `Arguments` list is the bus payload as written, its `ArgumentsKw` and the publication id travel as the headers `wamp-arguments-kw`
  and `wamp-publication`, and a message another protocol published reaches a WAMP subscriber as the JSON array it already is, else as
  one string argument, else (bytes that are not UTF-8) in WAMP's `\u0000`-and-Base64 binary convention. (9) **Redaction**: the Basic
  Profile has no credential message; an `AUTHENTICATE` (Advanced Profile), answered `ABORT`, has its signature written as `"****"`.
  `HELLO.Details.roles` is not required (a stand-in need not be strict about what a client announces). The fault session decision 5
  mentions is still not in the seam's context; nothing in this library uses a fault rule.

- 2026-12-22 (BL-2962, decided by Claude under Stewart's delegation): `IWebSocketMessageSender.SendTextAsync` answers a
  `WebSocketSendOutcome`, `TakenWhole` or `NotTakenWhole`. Before, it completed the same way when it dropped a message, or part of
  one, because a close was decided, and a close the exchange decides itself is invisible to the session, so a `v12.stomp`
  `ack:auto` delivery could be acknowledged and lost. The answer is decided where the frames are written, under the write gate,
  because asking "is it closing?" before or after a send races with the close. An enum rather than a `bool`, so a caller cannot
  read it backwards. No message frame is written once the server's half is ending, with or without a close. The three
  subprotocols publish `SentMessage` only for a message taken whole. Taken whole means written to the connection, not received by
  the client: `ack:auto` asks for nothing more. The bytes sent to a client are unchanged.

- 2026-12-12 (BL-2765): built `graphql-transport-ws` (`Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitLibrary`) after reading graphql-ws's
  `PROTOCOL.md` (fetched raw from `github.com/enisdenjo/graphql-ws`, master, on this date). It differs from decision 4 in these places,
  and the library follows the text: (1) **`PROTOCOL.md` has a single-result operation** (`query` and `mutation`: at most one `next`, then
  `complete`) beside the streaming one (`subscription`), so a `subscribe` whose document starts with the `subscription` keyword streams
  as decision 4 says, and any other starts no stream: the topic's retained message, if any, is its one `next`, then `complete`
  (this is what makes the task's "`next` messages, then `complete`" true); an operation ended by `error` gets no `complete`, as the text
  says. (2) **`4403: Forbidden`** is the text's recommended close for a rejected connection; no login is checked inside the subprotocol
  (the upgrade's login runs first), so it is never sent, and decision 5's "refused login becomes `4401`" is not followed; a topic the
  account may not subscribe to is an `error` message for that operation, which the text names for an operation that is "not valid, e.g.
  checking permissions". (3) **A binary message** is "a type or format which is not specified": `4400`, not decision 4's `1003`.
  (4) The text names no `4499`; none is sent. (5) `PROTOCOL.md` leaves `connection_ack`'s payload optional: none is sent. (6) An
  `operationName` that is not a GraphQL name (letters, digits and underscores, not starting with a digit) is answered `error`, so a
  name can never be a bus wildcard. The `connection_init` payload is redacted as `"****"` in the log and events (ADR-0182), and the
  fault session decision 5 mentions is not in the seam's context yet: nothing in this library uses a fault rule. The seam needed
  three things BL-2764 did not give it, added here in `Surl.WebSocket` and `Surl.Protocol.Ws` (BL-2766 and BL-2767 need them too):
  `IWebSocketMessageSender.Close(code, reason)` (a session ends the connection with its own code, first close wins, the exchange stops
  waiting for the client when one is decided from another thread, such as the `4408` timer), the session is `IDisposable` and is
  disposed when the exchange ends, and sends are written one at a time under a gate (bus deliveries are sent from the session's own
  task, not the exchange's loop). The library is not registered anywhere: composition and the option are BL-2768.

- 2026-12-12 (BL-2764): built the seam and the negotiation. Read RFC 6455 4.1, 4.2.2 and 11.3.4 as meant: the server echoes at most one
  offered name, never an unoffered one. Two refinements of decision 2, both keeping "no subprotocol configured: byte-for-byte as
  before": the malformed-field `400` applies only when the server serves at least one subprotocol (a check in `Surl.Protocol.Ws`, not
  in `WebSocketUpgradeChecks`, which the extended servers share), and a connection that chooses a subprotocol looks up no path. The
  `Negotiated` event is published on every accepted upgrade (`Offered` as read, `Subprotocol` empty when none chosen), before the
  `101`. `WebSocketSubprotocolContext` carries the clock, log, events, exchange id, scheme, account and sender; the seeded
  `IIdentifierRandom` and the fault session join it with the first subprotocol that needs them.

- 2026-12-12 (BL-2763): decided. The planning's tasks BL-2764 to BL-2771 stand; their `touches` and notes are corrected here:
  BL-2764 also changes `Surl.WebSocket` (the seam and `WebSocketSubprotocolSet`) and waits for BL-2876; BL-2765 to BL-2767 each create
  their own library instead of living in `Surl.Protocol.Ws`; BL-2768 adds `--ws-subprotocol-required`.
- 2026-12-24 (BL-3000): `WebSocketSubprotocolContext` also carries the listen URL as the instance reports it, so each session
  names its exchange (ID, listen URL and scheme) on the bus changes and faults it causes (ADR-0124 decisions 1 and 4).
