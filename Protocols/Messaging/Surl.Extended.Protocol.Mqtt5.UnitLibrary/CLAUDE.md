# Surl.Extended.Protocol.Mqtt5.UnitLibrary

An extended server (ADR-0083): it answers the `mqtt5`, `mqtt5s` and `mqtt5+ws` schemes the Curl
port adds, which upstream curl does not have. ADR-0093 decides how. It is judged by its
specification, OASIS MQTT Version 5.0 (7 March 2019), never by the Curl port's output, and its
unit tests replay bytes written by hand from that specification.

What is here so far is the packet and property codec (BL-495, ADR-0093 decisions 6 and 8):

- `Mqtt5PacketEncoder.Encode` writes any of the fifteen control packets - fixed header, then the
  body the packet's `WriteBody` writes through `Mqtt5BodyWriter`. A Reason Code and Property
  Length that may be left off (Success with no properties) are left off.
- `Mqtt5PacketDecoder.Decode` reads one from its first byte and body, or reports the
  `Mqtt5PacketFault` - reason code and the normative statement broken - that section 4.13 gives
  it: `0x81` for a malformation (reserved fixed-header flags, a Variable Byte Integer over four
  bytes or not minimal, a length past the packet, ill-formed UTF-8, U+0000 or a surrogate, a
  property table 2-4 does not define or does not allow in the packet (section 2.2.2.2), reserved
  Connect or Subscription Options bits, both QoS bits, a wildcard in a Topic Name, trailing
  bytes); `0x82` for a Protocol Error (a property twice that may appear once, Packet Identifier
  0, DUP at QoS 0, an empty SUBSCRIBE or UNSUBSCRIBE, a Maximum QoS or Retain Handling of 3);
  `0x84` for a CONNECT that is not `MQTT` level 5 (`Mqtt5PacketFault.UnsupportedProtocolLevel`
  and `UnknownProtocolName`, which ADR-0093 decision 1 answers differently).
- `Mqtt5PacketReader` reads packets from an `IConnection` however the bytes are split, refusing
  one over the packet limit `0x95` from its fixed header and a `PUBLISH` payload over the payload
  limit `0x95` from its prefix. It is copied from the 3.1.1 server's `MqttPacketReader`, not
  referenced.
- Table 2-4 is `Mqtt5PropertyDefinition`; `Mqtt5PropertyContext` bit `n` is packet type `n`, and
  bit 0 the Will Properties.

The decoder is structural. Which packets a client may send, and each property value's meaning
(Receive Maximum 0, a Payload Format Indicator above 1, a Subscription Identifier of 0, Topic
Filter syntax), are the broker's to judge.

The broker so far answers CONNECT and what follows it (BL-496, ADR-0093 decisions 1, 2, 6 and 8):

- `Mqtt5Broker` is the `IConnectionProtocolServer` (`mqtt5`, `mqtt5s`); its doc comment lists every
  answer. `Mqtt5BrokerConnection` answers one connection: the first packet under the head clock,
  `Mqtt5ConnectJudge` for property values and Authentication Data without a method, the login through
  `IAuthenticationPolicy`, CONNACK with `Mqtt5ConnectAcknowledgementProperties`, then PINGREQ,
  DISCONNECT and the Keep Alive (1.5 times the one in force, then DISCONNECT `0x8D`).
- The head clock (ADR-0006 Amendment 6, ADR-0093 decision 8 as amended by BL-2273):
  `context.GetFirstHeadTimeLeft()`, asked once as the broker starts to serve, is the one deadline
  for everything before CONNACK: the reads (the first packet and each AUTH), the login check with a
  failed login's delay, each SASL step, a takeover's wait, and the writes of each AUTH challenge and
  of the CONNACK, refusing ones included (the earlier of this deadline and the one-second write
  deadline). Give anything new before CONNACK the `headToken`; `ConnectAsync` notes the head timeout
  and closes with no CONNACK, and a login answered past the deadline registers no client. Nothing
  after CONNACK is timed by it; re-authentication runs on the exchange's token. A test clock used
  with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` (`ManualTimeProvider`
  does), and a test that stalls one connection's CONNACK while advancing a shared clock gives that
  connection an infinite head timeout.
- `Mqtt5BrokerState` is shared by every connection of the brokers built over it (`Surl.Composition` builds one broker
  for `mqtt5` and `mqtt5s` and one for `mqtt5+ws` over one state, BL-1911): connected client identifiers,
  assigned `surl-<32 hex>` identifiers, Wills waiting out their delay on the context's
  `TimeProvider` (a stopping server publishes those still waiting and waits for the writes of those a
  timer is publishing: `Mqtt5Broker.PublishPendingWillsAtStopAsync`, ADR-0093 Amendment 2026-12-22,
  called by `Surl.Composition.Stores`' sessions store as it is saved), and the one
  `Surl.MessageBus` of the run (ADR-0100 decision 3.9), on which
  every Will is published for the client's account. A client PUBLISH goes through the client's own
  `BusConnection.Publish`, so its No Local subscriptions miss it.
  Every bus change names the exchange that made it (ADR-0124 decision 1, BL-2996). A session's
  `BusConnection` outlives an exchange, so the connection that takes the session up sets its
  `Exchange`, and `CloseSession` sets it to `null` when it keeps the session with no connection.
  A Will, delayed or not, names the exchange of the client whose Will it is.
- Session takeover (BL-679, `[MQTT-3.1.4-3]`): `RegisterClient` for a connected identifier
  cancels the older connection's `Mqtt5ClientRegistration.TakenOverToken`, which its packet read
  is linked to, so it sends `DISCONNECT` `0x8E` and closes, settling its session and Will as for
  any other close; its registration ends last. The newer connection waits for that
  (`PreviousEnded`, within its head timeout, past it closed with no reply) before it opens the
  session, so Clean Start 0 resumes what the older one kept and Clean Start 1 discards it.

PUBLISH and the QoS flows (BL-497, ADR-0093 decision 4 as ADR-0100 decision 3.9 amends it):

- `Mqtt5InboundPublishes` is one connection's inbound state - the client's Topic Aliases and (the session's) the
  QoS 2 Packet Identifiers awaiting PUBREL (method B) - and judges each PUBLISH:
  Subscription Identifier or Payload Format Indicator above 1 `0x82`, alias 0 or above 10 `0x94`,
  empty topic with no alias set `0x82`, unmappable topic `0x81`, a QoS 2 repeat answered PUBREC
  without delivering, the 101st QoS 2 awaiting PUBREL `0x93`, mislabelled UTF-8 `0x99`.
- The message goes to the bus through `Mqtt5BusMessages` (Payload Format Indicator as
  `Utf8Payload`, Message Expiry Interval as an absolute `ExpiresAt`, Content Type, Response Topic,
  Correlation Data and User Properties in order). Its outcome is the PUBACK or PUBREC code:
  `0x10` when no subscription or queue took it, `0x87` topic access, `0x97` a bus bound,
  `MessageTooLarge` DISCONNECT `0x95`; a refused QoS 0 PUBLISH is dropped and noted. After a
  publish the connection calls `SaveChangesAsync`, never cancelled (BL-2951), and notes a `StorageFailed`.
  A published Will is written the same way (`Mqtt5BrokerState.PublishWillAsync`, BL-2954), at once or
  after its delay, or when the server stops; a delayed one notes a failed write in the log of the
  exchange that set the Will.
- `Mqtt5OutboundDeliveries` sends what a client's subscriptions receive, from the session's bounded queue of
  1000 (a message past it is dropped for that client), beside the reading of packets and through
  the connection's one-at-a-time write: at the lower QoS, within the client's Receive Maximum,
  Packet Identifiers unique among those in flight, `Mqtt5OutboundTopicAliases` when the client
  allows aliases (the oldest reassigned), the Message Expiry Interval left rounded up to whole
  seconds, and nothing that expired while it waited, that names a topic the client cannot name,
  or that is larger than the client's Maximum Packet Size.

SUBSCRIBE and UNSUBSCRIBE (BL-498, ADR-0093 decision 5):

- `Mqtt5ClientSubscriptions` is one session's subscriptions, keyed by the Topic Filter as
  sent. Each filter is a bus subscription (`$share/<g>/` a fan-out group, round robin) granted
  its Maximum QoS; an identical filter replaces it. SUBACK `0x8F` unmappable, `0x87` topic
  access, `0x97` past the bus's subscriptions a connection, every filter `0x91` when the
  Packet Identifier awaits PUBREL. Subscription Identifier 0, or No Local on a `$share/` filter,
  is DISCONNECT `0x82`.
- No Local is the bus's `noLocal` subscribe option. Retain As Published keeps a live message's
  RETAIN. Retain Handling 0 offers retained messages at every subscribe, 1 only for a new
  subscription, 2 never, and a shared subscription never; they follow the SUBACK with RETAIN 1.
- Overlap (`[MQTT-3.3.4-2]`): non-shared subscriptions gather what the bus hands them, and
  `BusConnection.AfterMessageDelivered` sends the message once, at the highest QoS, RETAIN when
  any keeps it, with every Subscription Identifier in subscription order. A shared
  subscription's delivery goes on its own, with its own identifier.
- UNSUBSCRIBE: UNSUBACK `0x00` deleted, `0x11` none existed, `0x8F` invalid, `0x91` as above.

Sessions, DISCONNECT and AUTH (BL-499, ADR-0093 decisions 2, 3 and 6):

- `Mqtt5Session` is one client's session: its `Mqtt5ClientSubscriptions` on its own
  `BusConnection`, the waiting messages (1000 and 16 MiB of payload, connected or not; QoS 0 is
  not queued while no connection holds it), the `PUBLISH`es in flight (`Mqtt5InFlightPublish`,
  with their sending order) and the QoS 2 identifiers awaiting PUBREL. `Mqtt5BrokerState` keeps
  it after its connection for its Session Expiry Interval on the context's `TimeProvider`, at most
  1000 with no connection (a new one past it is CONNACK `0x97`), and `OpenSession` resumes it for
  Clean Start 0 and the same account (Session Present 1) or ends it. A session another
  connection holds is never resumed; a takeover first waits for that connection to end.
- `Mqtt5OutboundDeliveries` is per connection, over the session: it resends a resumed session's
  in-flight PUBLISHes with DUP 1 and its PUBRELs in sending order first, skipping any that has
  left flight meanwhile.
- Room within the client's Receive Maximum is counted from the session's `InFlight`, never held
  beside it (BL-2226): a QoS 1 or 2 message is sent only while fewer are in flight, so a resumed
  session holding more sends nothing new until enough are acknowledged, and a reset that drops
  the in-flight PUBLISHes (`DropDeliveries`) makes room at once and wakes the sending loop. The
  client's late `PUBACK` for a dropped one is ignored (a late `PUBREC` is answered `PUBREL`
  `0x92`) and makes no further room. A client therefore may still owe an acknowledgement for a
  dropped PUBLISH while its Receive Maximum is full again; the broker does not count it.
- A waiting QoS 1 or 2 message leaves the session's queue only once there is room (BL-2176):
  the sending loop reads it with `PeekAsync`, waits with `WaitForRoomInFlightAsync`, then takes
  it and puts it in flight in one step (`TryTakeIntoFlight`), so a connection that ends during
  the wait leaves it for the next, in its order (section 4.6), and one `DropDeliveries` dropped
  before that step is not sent.
- A client DISCONNECT `0x00` discards the Will, any other code keeps it; its Session Expiry
  Interval replaces the session's (capped), raising it from 0 is DISCONNECT `0x82`.
- Enhanced authentication: `Mqtt5EnhancedAuthentication` runs `SCRAM-SHA-256` and `SCRAM-SHA-1`
  through `ISaslAuthenticationPolicy` (the broker's optional third constructor argument; without
  it every method is `0x8C`). Absent Authentication Data is an empty client-first, which SCRAM
  refuses. SCRAM's server-final, which the policy issues as a second challenge, is answered with
  the empty response and carried in the CONNACK or AUTH `0x00`, as Kafka's `KafkaSaslLogin` does.
  Each read, step and write of the CONNECT's exchange is cut off by the head clock's deadline. Re-authentication (AUTH `0x19`) must
  authenticate the CONNECT's account, or it is DISCONNECT `0x87`.

`mqtt5+ws` (BL-500, ADR-0093 decision 7, MQTT 5.0 chapter 6):

- `Mqtt5WebSocketServer` is the `IConnectionProtocolServer` for `mqtt5+ws`, in front of a
  `Mqtt5Broker`. It reads the upgrade with `Surl.HttpMessage`'s `HttpConnectionReader`, refuses
  one without exactly one `Host` `400`, one `WebSocketUpgradeChecks` refuses as it says, a path
  other than `/mqtt` (query ignored) `404`, and one not offering subprotocol `mqtt` `400`, each
  with `Connection: close` and a lingering close; otherwise `101` with
  `Sec-WebSocket-Protocol: mqtt`. It starts the first head clock itself when the context carries
  no `FirstHeadClockStartTimestamp` and hands the broker that context with `Limits` unchanged, so
  the upgrade, the write of the `101` and the broker's deadline before CONNACK share one head clock.
  A `101` still unwritten at the deadline closes the connection without reaching the broker.
- `Mqtt5WebSocketConnection` is the `IConnection` the broker serves: binary and continuation
  payloads read as one byte stream (packets span frames, frames hold several packets), each
  write one unmasked binary frame. Text closes `1003`; unmasked, `RSV`, misplaced continuation
  or binary, and any frame RFC 6455 makes invalid `1002`; a frame over `--max-message` `1009`;
  a client close is echoed with its code. Reading then ends, as a network loss, so the Will is
  published. Ping is answered pong. Once a close is sent the broker's writes are dropped; when
  the broker is done, close `1000` follows unless a close was sent.

One-shot read (BL-976, ADR-0093 decision 9): `Mqtt5Broker`'s `disconnectsAfterRetained` (`--mqtt5-disconnect-after-retained`, off by default) makes a SUBSCRIBE end with SUBACK, the retained messages, DISCONNECT `0x00` and a close, the Will discarded. Such a SUBSCRIBE is answered only once every earlier connection to the bus has handled what its client has sent (BL-2117, ADR-0100 decision 3.11): each connection joins the bus's `PublishingConnections`, `Mqtt5PacketReader` and a delay fault count it as caught up while they wait, and the wait is at most 2 seconds, past which it is noted and answered. Before the first retained message, `TryFinishDeliveriesAsync` ends the sending loop without cutting off a write (BL-2175): `Mqtt5OutboundDeliveries.RunAsync`'s finish token stops it taking waiting messages, while every resend and the write of a message already taken complete, so no slot is held by a `PUBLISH` the client never got. The client's packets are not read during that wait, so it is bounded as a packet read is, and starts again while deliveries are still being written: one and a half times the Keep Alive with none written is `DISCONNECT` `0x8D` (a takeover is `0x8E`), and a stopping server or a limit cancels it as at any other time. Only `StopDeliveriesAsync`, for a connection that is ending, cuts a write off. While the retained QoS 1 and 2 messages outnumber the client's Receive Maximum, `ReadUntilRoomForAsync` reads the client's packets under the Keep Alive until there is room (BL-2167): any but a `SUBSCRIBE`, which is noted and not answered, is answered as usual, and a connection that ends meanwhile gets no more messages and settles its Will as at any other time. `DISCONNECT` `0x00` follows the last message written, without waiting for its acknowledgement; a message that is then dropped waits for room first, like one that is sent.

Write deadline (BL-2142, ADR-0006 section 5): every refusing `CONNACK` and every broker `DISCONNECT` (`0x00` and `0x8B` included) goes through `SendFarewellAsync` in `Mqtt5BrokerConnection.Farewell.cs`, which gives it one second on `context.TimeProvider` to stop the deliveries, take the write gate and write; past it the packet is noted as given up on, a delivery still writing is not waited for again, and the exchange ends without an abort, the Will settled as before. A refusing `CONNACK` is cut off at the head clock's deadline too when that comes first, and is then noted as the head timeout. Send a new connection-ending packet through it, never through `WriteAsync`. `Mqtt5WebSocketServer` gives the close that follows its own one second. A connection past a connection limit is closed with no bytes.

Cancelled exchanges (BL-2168, ADR-0093 decision 8): `DISCONNECT` `0x8B` is for a stopping server only. An exchange cancelled for `--idle-timeout` or `--max-time` (`ExchangeContext.IsCancelledForALimit`) writes nothing, `mqtt5+ws` sends no close frame either, and a delivery still writing gets the same one second to stop before it is no longer waited for. The sending of deliveries is linked to the exchange's token, so nothing is sent after it fires. A test of a stopping server must set `ShutdownToken`.

Failed writes (BL-2166): a delivery that throws (a reset peer) ends that connection's sending only; reading goes on until the connection ends. Stopping the deliveries never throws, so the session is closed, the Will settled and the registration ended as for any close - also when the `DISCONNECT` `0x8B` of a stopping server throws - and then `ServeAsync` throws the delivery's exception, or else what ended the connection.

Faults (BL-1186, ADR-0141): `Mqtt5BrokerConnection.Faults.cs` asks `CommandStageFaults.FindAndApplyAsync` for each PUBLISH and each SUBSCRIBE filter: a `delay` rule holds the packet, a `drop` rule aborts the connection with no answer (the rest of a SUBSCRIBE is not asked), an `error` rule's reason code is answered as before.

The command line (BL-501) builds on it.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.MessageBus.UnitLibrary`
(ADR-0100 decision 3.9), `Surl.HttpMessage.UnitLibrary` and `Surl.WebSocket.UnitLibrary`
(ADR-0093 decision 7), and may also reference the horizontal libraries ADR-0093 decision 0
names - never another protocol server, original or extended, and never `Surl.Protocol.Mqtt`. Never construct a `Socket`, `TcpListener`,
`UdpClient`, `SslStream` or `HttpListener` here; the transport comes from the listener seam.

Exchange-log redaction (BL-1464, ADR-0182 decision 6): `Mqtt5Broker` is an `IExchangeBytesRedactingServer`; `Mqtt5ClientSecretBytesRedactor` holds each `CONNECT` and `AUTH` packet until whole and writes the Password and every Authentication Data value as `****` (user name, Will and other properties kept; Remaining Length, Property Length and secret length rewritten). Other packets are passed through unheld. `mqtt5+ws` is not covered: its engine-level bytes are WebSocket frames.
