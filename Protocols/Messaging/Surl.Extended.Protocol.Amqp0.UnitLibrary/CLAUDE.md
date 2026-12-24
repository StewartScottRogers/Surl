# Surl.Extended.Protocol.Amqp0.UnitLibrary

An extended server (ADR-0083) for the `amqp` and `amqps` schemes the Curl port adds, which
upstream curl does not have; `Surl.Composition` registers it (BL-507). ADR-0112 decides how. It is judged by its specification,
AMQP 0-9-1 (2008-11-13) with its XML protocol definition and RabbitMQ's errata, never by the
Curl port's output, and its unit tests replay bytes written by hand from that specification.

The protocol header, the framing and the data-type codec (BL-504,
ADR-0112 decisions 1 and 8's frame limits):

- `Amqp0ProtocolHeader` reads the client's first 8 bytes before writing anything: `AMQP 0 0 9 1`
  is accepted; any other 8 bytes are answered with `AMQP 0 0 9 1` and the write side completed
  (section 4.2.2); a client that closes sooner gets nothing.
- `Amqp0FrameReader` reads frames (section 4.2.3) however they are split. It refuses from the
  7-byte header alone an unknown frame type, a frame above the frame-max it is given (header and
  frame-end included), and a heartbeat off channel 0 (section 4.2.7); after the payload, a
  frame-end other than `0xCE`. Each refusal's `RefusalReplyCode` is 501 `FRAME_ERROR`.
- `Amqp0Frame` encodes a frame; `Amqp0MethodPayload` and `Amqp0ContentHeader` read and write the
  method and content-header payloads (the arguments and property list stay encoded). A content
  header with a second property-flags short is a syntax error: `basic` needs one.
- `Amqp0FrameLimits` holds `frame-min-size` (4096) and the largest frame-max offered (131072),
  and the frame-max to offer for a `--max-message`.
- `Amqp0WireReader` and `Amqp0WireWriter` read and write every data type of section 4.2.5:
  octet, short, long, long-long, packed bits, short and long strings, and field tables and arrays
  with every type octet RabbitMQ's errata list (`Amqp0FieldValueType`). Both `l` (RabbitMQ's) and
  `L` (the PDF's) read a signed 64-bit integer and keep their octet; the PDF's `U` and its `s`
  short string are unknown octets. Nesting deeper than 64 inside a table, an unknown type octet,
  malformed UTF-8 in a short string, or a field past the payload throws `Amqp0SyntaxException`
  (502 `SYNTAX_ERROR`).
- `Amqp0ReplyCode` is the XML's reply-code constants.

The connection class (BL-505, ADR-0112 decisions 2, 3, 4 and 7):

- `Amqp0Broker` is the `IConnectionProtocolServer` for `amqp` and `amqps`; its remarks list every
  answer. `Amqp0BrokerConnection` (partial: login, heartbeats, the open connection) answers one
  connection: header, `start`, the login, `tune`, `open` of the one virtual host `/`, then frames
  until a `close` either way.
- The first head clock (ADR-0006 Amendment 6; BL-2238): `--head-timeout` covers the opening, from
  the protocol header to `connection.open-ok`. It has the time
  `ExchangeContext.GetFirstHeadTimeLeft()` gives, so with
  `ExchangeContext.FirstHeadClockStartTimestamp` set it is the head timeout less the time since then
  (zero closes at once), and with none the whole head timeout. Past it the connection closes with no
  further bytes and a log note. Frames after `open-ok` have no head timeout.
- Logins go through `ISaslAuthenticationPolicy`: `AMQPLAIN` is turned into a `PLAIN` response
  (`Amqp0ConnectionStartOk.ToPlainResponse`), challenges travel as `secure`/`secure-ok`, and a
  refusal is `connection.close` 403. `ANONYMOUS` is offered only with
  `Amqp0BrokerOptions.OffersAnonymous`.
- Heartbeats run on `ExchangeContext.TimeProvider`: a heartbeat whenever nothing was written for
  the interval, and a peer silent for two intervals is closed without `connection.close`. A
  heartbeat write that throws stops the heartbeats; when the connection ends, its consumers and
  bus connection are released and then the failure is thrown from `ServeAsync`, unless serving
  had already failed or been cancelled, in which case that is thrown (BL-2201).
- `Amqp0ConnectionStart`, `Amqp0ConnectionStartOk`, `Amqp0ConnectionTuning`, `Amqp0ConnectionOpen`
  and `Amqp0ConnectionClose` are the connection methods' codecs; `Amqp0ConnectionMethodId` their IDs.
Channels, exchanges, queues and the basic class (BL-506, ADR-0112 decisions 5, 6 and 7):

- `Amqp0Broker` takes the process's one `MessageBus` and holds one `Amqp0ExchangeTable`, shared
  by its connections: `amq.direct`, `amq.fanout`, `amq.topic`, `amq.headers` and `amq.match` from
  start, and the direct, fanout, topic and headers exchanges clients declare (`Amqp0TopicKeyMatcher` matches `*` and `#`), with
  their bindings. The default exchange routes by queue name; `amq.topic` is the bus's topic space,
  its publishes `BusConnection.Publish` and its bindings `BindQueue`. Queues are the bus's named
  queues; nothing of a queue is held here.
- `Amqp0TopicNames` maps routing keys, `amq.topic` binding keys and `reply-to`, both ways, through
  `MessageBus.Names` for the listener's scheme, so a `--topic-map` naming `amqp` or `amqps` applies
  (ADR-0102 decision 3.3 and its BL-1704 amendment): exact keys only, a wildcard binding key by the
  default rules alone. A bus message with no `amqp0` native form on a topic with no routing key (a
  hidden one, or one whose map name is past 255 bytes, included) is delivered from the default
  exchange under the queue's name.
- After `open-ok` each connection opens one `BusConnection` for its account, and every frame but a
  heartbeat goes through one ordered outbound queue, so a delivery the bus makes on another thread
  never overtakes the answer before it. Deliveries (`Deliver`) run on the bus's thread and only
  queue bytes, under the channel's `Gate`.
- Every bus change names the exchange (the connection served, not an AMQP exchange) that made it
  (ADR-0124 decision 1, BL-2997): the `BusConnection` is made with `BusExchange.Of(context)`, and
  a publish straight to a queue passes it to `PublishToQueue`.
- `Amqp0BrokerConnection.Channels` dispatches each method on an open channel through
  `MethodAnswers`. A handler throws `Amqp0ChannelException` (answered `channel.close` naming the
  method; the channel's consumers end and its deliveries go back) or `Amqp0ConnectionException`
  (answered `connection.close`). Each bus refusal maps through `ChannelRefusals`; any it does not
  name is connection exception 506.
- `basic.publish` content is collected in `Amqp0PendingPublish` and stored with the native form
  `amqp0` (`Amqp0BusMessages.ToBusMessage`); a delivery of another protocol's message gets a header
  built from its fields (`ToOutgoingContent`). `Amqp0BasicProperties` reads and writes the 14
  `basic` properties.
- Delivery tags run from 1 per channel; `Amqp0Channel.Outstanding` maps each to its bus delivery.
  `basic.qos` (`Amqp0BrokerConnection.Prefetch`, BL-760) sets the channel's `Amqp0DeliveryWindow`,
  or with `global` the connection's: `prefetch-count` and `prefetch-size` bound the outstanding
  deliveries of every consumer that acknowledges; one past a window waits as an
  `Amqp0WindowedDelivery`, unacknowledged on the bus, until a settlement makes room. `recover`
  without `requeue` writes each outstanding delivery again to its consumer, ahead of those waiting.
- `Amqp0ConsumerRegistry` (one per broker, shared by its connections) records each consumer by queue
  and owner. `queue.delete` calls `EndConsumersOf`, which ends every consumer of the queue on every
  connection (the bus ends its own side silently); a client whose `start-ok` announced
  `consumer_cancel_notify` (`Amqp0ConnectionStartOk.AnnouncesConsumerCancelNotify`) is sent
  `basic.cancel` (60.30) with `no-wait` set. Another connection's thread ends a consumer, so
  `Amqp0Channel.Consumers` changes under the channel's `Gate`.

Transactions and publisher confirms (BL-731, ADR-0112 decision 6):

- `tx.select` gives the channel an `Amqp0Transaction`, which buffers its whole publishes and its
  settlements (`Amqp0TransactedWork`) in order; `commit` routes and settles them, `rollback` or the
  channel's close puts the settled deliveries back in `Outstanding`. The buffered bodies stay in
  `heldContentBytes`, the connection's `--max-filesize` bound.
- `confirm.select` sets `Amqp0Channel.Confirming`: each whole publish is numbered from 1 and
  answered `basic.ack` (`multiple` clear), or `basic.nack` when routing threw 506.
- `tx` and `confirm` exclude each other with 406; `publisher_confirms` is in `connection.start`.

The headers exchange and durable exchanges across restarts (BL-732, ADR-0112 decisions 5 and 6):

- `amq.headers` and `amq.match` are pre-declared, and `exchange.declare` takes `headers`.
  `Amqp0HeadersMatcher` matches a binding's arguments against the message's `headers` (`x-match`
  `all` by default or `any`; `x-` entries not matched; a void entry matches presence); a binding
  with another `x-match` is 406. Each `Amqp0Binding` carries its arguments, kept and told apart
  only on a headers exchange.
- `Amqp0Broker.LoadExchangesAsync` reads `Amqp0ExchangeFiles` (`.surl/amqp0/exchanges`, through
  `IContentFileSystem`) once before serving; a malformed file is `Amqp0ExchangeLoadException`, which
  the composition answers 37. `Amqp0ExchangeTable` counts changes to durable declared exchanges and
  their bindings, and the connection saves them after each channel frame, before it is answered,
  noting a failed write.

Durable queues across restarts (BL-967, ADR-0112 decision 6):

- After each channel frame the connection calls `MessageBus.SaveChangesAsync`, never cancelled (BL-2951), beside the exchange save,
  noting `StorageFailed` and going on.
- The client is answered only after that save (BL-2964): a write of no bytes, queued on the outbound
  queue before the frame is answered, holds the writer until the save has ended, so the queue's order
  is unchanged and the answer and any delivery behind it wait. A frame that throws
  `Amqp0ConnectionException` saves before its `connection.close`. A frame that changed nothing writes
  no file. Tests: `Amqp0BrokerConnectionTests.BusFilesBeforeAnswer.cs`.
- When the connection ends, however it ends, it saves once more after the bus connection has given
  the unsettled deliveries back, so they are stored marked redelivered.
- A `no-ack` delivery (consumer or `basic.get`; BL-2960) is acknowledged only once the connection has
  taken it: the outbound queue's writer acknowledges it (`Amqp0OutgoingWrite.Written`) and saves the
  bus the same way, so a delivery made later or caused by another connection is written too. One held
  by `channel.flow`, dropped or not written stays in its queue. So a closing channel stops a `no-ack`
  consumer and disposes it behind the writes already queued, and the connection's end stops every
  consumer and disposes the bus connection only after the queued writes.

An open connection the engine cancels (limit or shutdown) is told `connection.close` 320 on a one-second deadline of its own (BL-749).

Every other `connection.close` the broker sends has one second from the violation, on the exchange's
clock (`Amqp0BrokerConnection.CloseDeadline`; ADR-0006 section 5 and amendment 3, BL-2182): what is
queued ahead of it, the close, the wait for `close-ok` and the completion of writes. At the deadline
`writingCancellation` cuts off the write in progress, the exchange log notes it, and the connection
ends with no abort. When the close was written and only `close-ok` never came, the broker leaves the
completion of writes to the connection's disposal.

The command line and composition are BL-507, which also hands the broker its `Amqp0ExchangeFiles`.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, and may also reference the
horizontal libraries ADR-0112 decision 0 names (`Surl.MessageBus`, `Surl.Content`) - never
another protocol server, original or extended. Never construct a `Socket`, `TcpListener`,
`UdpClient`, `SslStream` or `HttpListener` here; the transport comes from the listener seam.

Exchange-log redaction (BL-1460, ADR-0182 decision 6): `Amqp0Broker` is an `IExchangeBytesRedactingServer`;
`Amqp0LoginBytesRedactor` holds each channel-0 method frame until whole, up to `connection.open`, and writes
`start-ok` with a `PLAIN` password or an `AMQPLAIN` `PASSWORD` value as `****` (user name kept; frame and
string sizes rewritten), any other mechanism's response and every `secure-ok` response as `****`. All other bytes are logged as received.
