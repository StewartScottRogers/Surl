# Surl.Extended.Protocol.Amqp1.UnitLibrary

An extended server (ADR-0083): the AMQP 1.0 container that answers the `amqp1` and
`amqp1s` schemes the Curl port adds, which upstream curl does not have. ADR-0107 decides how. It is
judged by its specification, OASIS AMQP 1.0 (2012-10-29), never by the Curl port's output, and its
unit tests replay bytes written by hand from that specification.

The type system and the frame codec (BL-510; ADR-0107 Part 1 and decision
7's frame limits):

- `Amqp1Decoder` reads every value of Part 1 sections 1.2 to 1.6 in every width: the zero-width
  forms (`0x40` to `0x45`), the one-octet `boolean` (`0x56`), the small and wide integers, floats,
  decimals (kept as bits), `char` (a `Rune`), `timestamp`, `uuid`, `binary`, `string`, `symbol`,
  `list`, `map` (`Amqp1Map`, pairs in order), `array` (`Amqp1Array`, keeping its element format
  code and any element descriptor) and described values (`Amqp1Described`). Each width of a type
  reads as one .NET type. Anything malformed throws `Amqp1DecodeException` with
  `amqp:decode-error`: an unknown format code, a value past the end, elements that do not fill
  exactly their list, map or array, an odd map count, a boolean octet other than 0 or 1, a
  surrogate `char`, malformed UTF-8, a non-ASCII symbol, nesting deeper than 64, or an array of a
  zero-width element claiming more than 65536 elements.
- `Amqp1Encoder` writes each value in its smallest encoding (`Amqp1Encoder.FormatCodeFor`), and an
  `Amqp1Array` with its own element format code, so an array read is written back byte for byte;
  arrays are the only way `0x56` is written.
- `Amqp1Frame` and `Amqp1FrameReader` are Part 2 section 2.3's frames. The reader judges the 8-byte
  header first - size below 8, size above the `max-frame-size` given, DOFF below 2 or past the
  frame, a type other than AMQP `0x00` or SASL `0x01` - and refuses each as
  `amqp:connection:framing-error` without reading the rest; it skips the extended header when DOFF
  is above 2. An empty frame (no body) is a heartbeat. `Amqp1FrameLimits` holds MIN-MAX-FRAME-SIZE
  (512), the `max-frame-size` offered for a `--max-message` (at most 65536) and the largest SASL
  frame read, which is the same number (ADR-0107's BL-1884 amendment).
- `Amqp1FrameBody.Read` reads the performative at the start of a frame body and the payload after
  it. The nine AMQP performatives (`Amqp1Open` to `Amqp1Close`) and the five SASL ones
  (`Amqp1SaslMechanisms` to `Amqp1SaslOutcome`) are records whose fields default as section 2.7
  says when left out; `Amqp1Error` is `error`. A body that is not a described list naming a
  performative of its frame's type is `amqp:connection:framing-error`; a mandatory field missing
  or any field of the wrong type is `amqp:decode-error`. A `symbol` field with `multiple="true"`
  reads a single symbol or an array, and writes one symbol as itself and more as an array.
  `source`, `target` and delivery states are kept as the described values read; `Amqp1Terminus` reads source,
  target and coordinator (BL-512), and `Amqp1DeliveryState` writes `accepted` and `rejected` (and, for BL-956, `declared` and `transactional-state`).
  It reads `received`, `accepted`, `rejected`, `released` and `modified` as the `Amqp1Outcome` of that
  name (BL-513), and every other value, `declared` and `transactional-state` included, as
  `Amqp1Outcome.None`.
- `Amqp1MessageSection.ReadAll` splits a message into its Part 3 section 3.2 sections, each with its
  bytes exactly as they arrived; `Amqp1Header` and `Amqp1Properties` read the two sections that are
  described lists.

Protocol headers and SASL (BL-511; ADR-0107 decisions 1 and 2):

- `Amqp1ProtocolHeader` writes and identifies the 8-byte headers `AMQP 0|2|3 1 0 0`
  (`Amqp1ProtocolId`); any other 8 bytes identify as none.
- `Amqp1SecurityNegotiation` runs one connection's headers and SASL until AMQP frames follow
  (`Amqp1SecurityNegotiationResult`: ready, and the account logged in). A SASL header runs SASL; a
  plain AMQP header is let through only under `AllowsAnonymous`; a TLS header on plaintext with
  `CanUpgradeToTls` is answered and upgraded, then negotiated again; anything else is answered
  `AMQP 3 1 0 0` and closed. `sasl-mechanisms` lists the policy's mechanisms then `ANONYMOUS` when
  allowed (an empty array when none); `sasl-init` with a mechanism not offered gets outcome 1, and
  every other login goes through `ISaslAuthenticationPolicy`, each challenge a `sasl-challenge`, each
  answer a `sasl-response`. SCRAM's server-final travels as the outcome's `additional-data`. After
  outcome 0 only `AMQP 0 1 0 0` is accepted; anything else, a further SASL frame included, is
  answered `AMQP 0 1 0 0` and closed. A SASL frame is read up to 65536 bytes, or `--max-message`
  when smaller, never below 512 (past the specification's 512, so a Kerberos ticket reaches
  `GSSAPI`); a larger one, an AMQP frame or a frame out of order closes with no bytes. Headers and
  frames are read exactly, so pipelined bytes are kept. `Amqp1SaslInitBytesRedactor` masks a
  `PLAIN` password in the exchange log in any SASL frame of 65536 bytes at most.

Connections, sessions and links (BL-512; ADR-0107 decisions 3, 4 and 7):

- `Amqp1ContainerConnection` serves one connection once its headers and SASL are done, given the
  account logged in. It answers the client's `open` with the container's (`Amqp1ContainerOptions`:
  `container-id` `surl-` and 32 hex digits, `max-frame-size` from `--max-message`, `channel-max` 63,
  `idle-time-out` half of `--idle-timeout`, `product` = `surl`). Before `open` a frame the reader
  refuses, or the client going, ends it with no bytes; any other frame, or a client `max-frame-size`
  below 512, is answered with `open` then `close` and the error. After `open`: `close` is answered
  with `close`; a second `open`, a bad frame, a SASL frame, a `begin` with `remote-channel`, above
  channel 63 or on a channel in use, or a frame on a channel with no session closes with
  `amqp:connection:framing-error`; a performative that does not decode with `amqp:decode-error`.
- Sessions (`Amqp1Session`) answer on the client's channel when free, else the lowest free one within
  both `channel-max`s. `end` is answered with `end`. A session ended with an error (`end` with
  `amqp:session:handle-in-use`, `amqp:session:unattached-handle`, or `amqp:resource-limit-exceeded`
  when no handle of the container's is free) discards its frames until the client's `end`, which is
  not answered.
- Links (`Amqp1Link`): `attach` gets the opposite role, the same name, the lowest free handle of the
  container's, and the node's terminus (`Amqp1Terminus`): `distribution-mode` `copy` for a topic and
  `move` for a queue, `initial-delivery-count` 0 when the container sends, `max-message-size`
  `--max-filesize` and `rcv-settle-mode` `first` when it receives; the client's other terminus is
  echoed and no `unsettled` map is sent. `Amqp1NodeAddress` maps the address (one leading `/`
  dropped, `topic/<t>`, `queue/<q>`, any other name a queue) and `IAmqp1NodeDirectory` finds or
  creates the node and judges access; a coordinator as a source, an address naming no node, or the directory's
  refusal gets an `attach` with a null terminus then a closing `detach` with the error. `detach` is
  answered with the same `closed`, unless the container already detached the link. `flow` and
  `transfer` on an unattached handle end the session with `amqp:session:unattached-handle`.
- Idle time-outs run on `ExchangeContext.TimeProvider`: nothing read for `--idle-timeout` closes with
  `amqp:resource-limit-exceeded` (`idle time-out expired`); with a nonzero client `idle-time-out` an
  empty frame is written whenever nothing was written for half of it, at most every 100 ms.
- Every error `description` is fixed text, never an address, account or exception.
- Every `close` carrying an error has `ErrorCloseWriteDeadline`, one second on
  `ExchangeContext.TimeProvider` from the violation (ADR-0006 section 5 and amendment 3; ADR-0107's
  BL-2183 amendment; tests in `Amqp1ContainerConnectionTests.CloseWriteDeadline.cs`). It covers the
  wait for both gates, the `open` ahead of a refused `open`, the `close` and the completion of writes.
  Past it the writes still pending are cancelled (the pump's included), the miss is noted and the
  connection ends without an abort. A frame is judged under the state gate, so no second starts for a
  limit only a frame's handling finds while a stalled write holds that gate.

Transfers, credit, settlement and the message format (BL-513; ADR-0107 decisions 5 and 6, and its
BL-513 amendment):

- The connection takes the process's `MessageBus` and connects to it for the account; its nodes are the
  bus's. `Amqp1BusNodeDirectory` is the `IAmqp1NodeDirectory` it uses: a `/topic/` address maps through
  `MessageBus.Names` (`amqp1`, so `--topic-map` aliases apply), a sender needing `pub` on the topic; a
  queue needs `pub` or `sub` on `$queue/<q>` and is declared durable on first attach; a dynamic node is
  a `surl-dynamic-` queue exclusive to the connection and auto-deleted. A dynamic queue is deleted
  (`IAmqp1NodeDirectory.DeleteDynamicNode`) when the link whose attach made it ends - the client's
  `detach`, closing or not, the container's, its session's `end` or the connection's end - or as that
  attach is refused (a chosen-error fault, the bus refusing the consume), whoever else consumes it
  then. A link that attached to it by its address never deletes it by that rule; the bus still deletes
  it when its last consumer ends, whichever link that is, and a queue declared under the name after
  that is not the dynamic node's and stays. When the container deletes one, every other link of the
  connection still consuming it is detached, closing, with `amqp:resource-deleted` (`the node was
  deleted`; Part 2 section 2.8.15), after the frame that deleted it is answered; no `detach` is written
  for a link ending with the node, as every link of an ending session or connection is. A link sending
  to it by its address consumes nothing and stays, and what it sends afterwards is judged as any send to
  a queue of that name (an unsettled transfer outside a transaction is `rejected` with `amqp:not-found`
  while there is none). A queue deleted any other way detaches nothing. A client receiver's link is a live bus subscription (a
  topic link with no subscription queue) or a consumer with 1000 unacknowledged (a queue link, and a
  topic link on the bus queue of a kept or non-durable shared subscription, under durable and shared
  topic subscriptions below); an attach with no source that finds a kept subscription is neither and
  consumes nothing. For a live subscription or a queue link, the bus refusing it
  (`AccessDenied`, `QueueLocked`, `ExclusiveConsumeRefused`; `TooManySubscriptions`; anything else)
  refuses the attach with `amqp:unauthorized-access`, `amqp:resource-limit-exceeded` or `amqp:not-found`.
- Frames are answered one at a time under one gate. A live topic message the bus hands a link waits on
  it (`Amqp1Link.Waiting`) and wakes a pump that sends under the same gate; a live topic link drops past
  1000 waiting and notes the count when it ends. No queue delivery waits on a link (below).
- A queue's messages go only to links that can send them (ADR-0146 Amendment 7; tests in
  `Amqp1ContainerConnectionTests.DeliveryCredit.cs`). Every consumer, of a queue or a subscription
  queue, is given delivery credit 0 before it starts (`Amqp1Link.StartConsumer`), then the link's
  credit, or 0 while its session's remote `incoming-window` is 0, it holds 1000 unsettled or it is
  acquiring in transactions that are full (local transactions, below) (`GiveConsumerWhatTheLinkCanSend`, before and after each link sends; `SendWaitingAsync` goes round
  until a round writes nothing). The bus's callback only wakes the pump. A delivery is claimed
  (`TryClaimDelivery`) only as the container starts writing it, so what nobody can take stays ready on
  the bus, and what the bus held for a link that can no longer send goes to another, not marked
  redelivered; one partly written when the window closes is finished as it opens. A subscription
  queue's link runs its filters on the claimed delivery: one refused or unnameable is acknowledged,
  uses no link credit, and the next is claimed.
- As receiver: a `flow` with credit 100 follows the `attach`, and a transfer that leaves 50 or less
  raises it back. A transfer past the credit detaches with `amqp:link:transfer-limit-exceeded`; a first
  transfer without `delivery-id`, or a continuation naming another delivery, with `amqp:invalid-field`;
  a transfer on a link the client receives on with `amqp:illegal-state`. `more` transfers are joined
  (`Amqp1IncomingDelivery`), `aborted` discards; past the bus's `MaxMessageBytes` one message detaches
  with `amqp:link:message-size-exceeded`, and a connection's partial deliveries together close it with
  `amqp:resource-limit-exceeded`. A whole message is stored (topic publish, or `PublishToQueue`) and the
  bus saved (never cancelled, BL-2951), a failed save noted; an unsettled delivery is settled with `disposition` `accepted`, or
  `rejected` with `amqp:not-implemented` (`message-format` not 0), `amqp:decode-error`,
  `amqp:unauthorized-access`, `amqp:resource-limit-exceeded` or `amqp:not-found`; a pre-settled one
  gets none, a rejection noted.
- Every bus change names the exchange that made it (ADR-0124 decision 1, BL-2997): the
  `BusConnection` is made with `BusExchange.Of(context)`, and a publish straight to a queue passes
  it to `PublishToQueue`.
- `Amqp1BusMessages` turns a message into a `BusMessage` - payload, expiry (an `absolute-expiry-time`
  beyond a `DateTimeOffset` sets none), content type, a topic `reply-to`, correlation, string
  application properties, QoS 1 or 0 - with every section but the delivery annotations as the `amqp1` native form, and back: a native form unchanged, its header's
  `delivery-count` raised and `first-acquirer` false on a redelivery; any other message as a header
  (`ttl`, redelivery), `properties` (`to`, `creation-time`, content type, `reply-to`, correlation),
  `application-properties` and one `data` section. Sections out of order, repeated, of the wrong type
  or of two kinds of body are `amqp:decode-error`.
- As sender: the client's credit is `delivery-count` plus `link-credit` less the container's
  `delivery-count`; deliveries go in order while credit and the client's session `incoming-window`
  allow, each a new `delivery-id`, an 8-byte tag and `message-format` 0, split into `more` frames of
  the smaller `max-frame-size` and written frame by frame as the window opens (`Amqp1OutgoingTransfer`);
  a link holding 1000 deliveries unsettled sends nothing more until the client settles one, and a link
  acquiring in full transactions nothing until there is room. `drain`
  sends what the link has - what waits on a live topic link; on a queue link, claiming until the bus
  holds nothing for it - then gives the rest back with a `flow` and sets the consumer's credit to 0 (a
  link that cannot send gets the credit back, its messages staying ready); `echo` is answered with a
  `flow`. The container's `flow` states `available`: what waits on a live topic link, and for a queue
  link its queue's ready count (`InspectQueue`), a hint that counts what the filters would refuse. `snd-settle-mode` `settled` sends pre-settled (a queue delivery
  acknowledged as written); otherwise the client's `disposition` over its range settles: `accepted`
  acknowledges, `rejected` drops, `released` (or settling with no outcome) and `modified` put back,
  `modified` with `undeliverable-here` keeps it from the link until the link ends. Those act on the
  queue a delivery came from, a kept or non-durable shared subscription's included; a live
  subscription's delivery is only settled. Under `rcv-settle-mode` `second` the container settles once
  the client states an outcome.
- What settlement changes in a queue is saved to the bus's files (never cancelled, a failed save noted;
  BL-2961; tests in `Amqp1ContainerConnectionTests.SettlementPersisted.cs`): after a `disposition` or a
  commit is applied and before any settled `disposition` the container owes for it is written; for a
  pre-settled delivery once the connection has taken its last frame, never before, so one only partly
  written stays in its queue and goes back when its link ends; and for a message a subscription queue's
  link skips. A rollback saves nothing: it removes no message.
- What an attach, a detach and an ending change is saved the same way (BL-2963; tests in
  `Amqp1ContainerConnectionTests.DeclarationPersisted.cs`): before the answering `attach`, a queue it
  declared and a subscription queue it declared, bound, excluded a publisher from or replaced; before a
  `detach`, a deleted subscription queue; and before the container answers or ends with `detach`, `end`
  or `close`, the redelivered mark of what was taken and not settled. The connection's end saves once
  more, so a client that goes with no `close` leaves the same.
- A link ending (client `detach`, `end`, the connection going) ends its subscription or consumer, so
  its unsettled queue deliveries go back to the queue, marked redelivered; what was never sent is in the
  queue already, or goes back unmarked.

JMS selectors (BL-958; ADR-0146 decision 2.2):

- `Amqp1Selector.Parse` reads a Jakarta Messaging 3.1 section 3.8.1 selector once, by hand
  (`Amqp1SelectorTokenizer`, then the recursive-descent `Amqp1SelectorParser`), and never throws: a
  selector over 4096 characters, nested past 32 levels (each parenthesised group, `NOT` and unary
  sign is one), or malformed gives an `Amqp1SelectorRefusal`; null, empty or white space selects
  everything. Keywords are in any case, identifiers case-sensitive; literals are strings with `''`,
  Java integer literals (decimal, `0x`, leading-zero octal, `L`) and Java floating literals.
- `Evaluate` gives TRUE, FALSE or NULL with SQL's three-valued logic; `Selects` only on TRUE. NULL in
  is NULL out for arithmetic and comparison; numbers are `long` when both are exact, else `double`;
  an exact division by zero, arithmetic on a non-number and `IN`/`LIKE` on a non-string are NULL;
  strings and booleans compare only with `=` and `<>`, and unlike types compare FALSE.
- The message is read through `IAmqp1SelectorMessage` (header, properties, application properties).
  `Amqp1SelectorIdentifiers` maps the JMS header identifiers: `JMSMessageID` and `JMSCorrelationID`
  the ids (a string as is, a ulong, uuid or binary as `ID:AMQP_ULONG:`, `ID:AMQP_UUID:`,
  `ID:AMQP_BINARY:` text), `JMSType` the `subject`, `JMSPriority` the priority (4 with no header),
  `JMSDeliveryMode` `PERSISTENT`/`NON_PERSISTENT` from `durable`, `JMSTimestamp` and `JMSExpiration`
  the times in milliseconds. Any other identifier is the application property: integers as `long` (a
  `ulong` past `long` as `double`), `float`/`double` as `double`, symbol as string, timestamp as
  milliseconds, anything else NULL.

Source filters (BL-959; ADR-0146 decisions 2.1 and 2.4):

- `Amqp1SourceFilters.Read` reads a client receiver's source `filter` map (field 7). An entry is
  recognised by its descriptor, ulong or symbol (`0x0000468C:0x00000000` to `0x00000004`): a JMS
  selector (a string `Amqp1Selector.Parse` accepts; anything else refuses the attach with a null source
  and a closing `detach` with `amqp:invalid-field`, `selector not valid`, before the node is resolved),
  no-local (a topic link only, and not a shared one; a live link is the bus's `noLocal`
  subscription, a kept one is under durable and shared subscriptions below), the direct binding (the routing key
  equals a string), the topic binding (a string `AmqpTopicExchangeNames.ToCanonicalFilter` accepts, matched
  word by word, `*` one word and `#` none or more) and the headers binding (a map whose `x-match` is
  absent, `all` or `any`, string or symbol; `x-` keys are not matched, a null value matches a property
  present, binaries compare by bytes). Applied entries are echoed under the client's keys in the
  container's source (`Amqp1Terminus.Source`); any other entry, or one of the wrong type, is left out.
  A sending client's source is not read.
- `Accepts` lets a message through only when every applied filter does. The message is read through
  `Amqp1BusSelectorMessage` - the sections a transfer of it would carry, an undecodable native form as an
  empty message - and its routing key is its `subject`, else its bus topic through
  `AmqpTopicExchangeNames.FromCanonicalTopic`, except that on a queue link a message whose bus topic is
  the queue's name (sent straight to it) has none. A live topic link filters before a message waits, so
  a filtered one never counts against the 1000; a queue link hands `QueuePredicate` to the bus as its
  consumer predicate, so a message no consumer accepts stays ready; a link on a subscription queue
  filters as a message leaves that queue (below).

Local transactions (BL-956; ADR-0146 decisions 1.1 to 1.4 and 1.6 to 1.8):

- A `coordinator` target is answered as a receiving link with credit 100 and the container's
  `coordinator` (`Amqp1Terminus.Coordinator`), whose capabilities are exactly `amqp:local-transactions`,
  `amqp:multi-txns-per-ssn` and `amqp:multi-ssns-per-txn`; a coordinator as a source is refused with
  `amqp:not-allowed`. `Amqp1TransactionControl` reads what a coordinator link receives: one `amqp-value`
  holding a `declare` or a `discharge`; anything else is `rejected` with `amqp:decode-error`.
- A transaction (`Amqp1Transaction`) belongs to the connection, so any link of any session may post in
  it. `declare` answers `declared` with `txn-id` `00 00 00 01`, `00 00 00 02`, ... per connection, never
  reused; one with a `global-id` is `rejected` with `amqp:not-implemented`, and past 100 open
  (`MaxOpenTransactions`) with `amqp:resource-limit-exceeded`.
- A transfer whose state is `transactional-state` naming an open transaction is judged as any transfer
  (format, decode), held unpublished and answered `transactional-state` with `accepted`, or with
  `rejected` and the error; held messages count with partial deliveries against `--max-filesize`
  (`amqp:resource-limit-exceeded` past it); under `--max-filesize 0`, no limit, held messages have no
  byte bound. Under every `--max-filesize` the open transactions hold at most 100000 messages between
  them (`MaxHeldMessages`), so empty ones are bounded too; one past it is `rejected` in
  `transactional-state` with `amqp:resource-limit-exceeded`. So is a posting that would keep more than
  16 Mi characters of node names between them (`MaxHeldNodeNameChars`, each link's name string counted
  once per transaction). Access was judged at attach. A
  `txn-id` naming no open transaction (not four bytes, discharged, rolled back, from another
  connection) is `rejected` with `amqp:transaction:unknown-id`.
- `discharge` with `fail` true drops the held messages; with `fail` false publishes them all or none
  through `BusConnection.PublishBatch`, and a refusal rolls back and answers `rejected` with
  `amqp:transaction:rollback`. Either way the id is never valid again. A coordinator link ending
  (detach, its session's end, the connection's end) rolls back what it declared, with no frame. A
  pre-settled `declare`, `discharge` or transactional transfer is applied and answered by nothing.
  Transactional retirement and acquisition (BL-957; ADR-0146 decision 1.5 and its amendment): a client `disposition` in `transactional-state` holds its outcome until the commit applies it (a rollback unsettles it again; an unknown `txn-id` is answered `rejected` with `amqp:transaction:unknown-id`), and a `flow` whose `properties` carry `txn-id` makes the container's transfers carry `transactional-state` naming it; a rollback returns those queue deliveries, still unsettled, with no outcome applied and none held by another open transaction, to their queue redelivered, and leaves one whose outcome was applied as it is, so one modified `undeliverable-here` outside the transaction stays with its link until the link ends; a commit applies a held outcome only to a delivery with none applied (ADR-0146 Amendment 10). One whose outcome another open transaction holds stays with its link when the acquiring transaction rolls back, so that transaction's commit applies the outcome, and its rollback forgets it and leaves the delivery unsettled on the link (Amendment 11).
  A rollback leaves no link holding more than 1000 unsettled: past that, the client-settled deliveries it put back are forgotten, the earliest stated first, one with no outcome applied going back to its queue (ADR-0146 Amendment 12).
  The open transactions keep at most 100000 acquired deliveries (`MaxAcquiredDeliveries`) between them,
  each until its discharge or its link's end; at it, a link acquiring in one has no room, so it is sent
  nothing more and its consumer is given credit 0 (`HasRoomForAnotherDelivery`). They hold at most
  100000 outcomes (`MaxHeldOutcomes`); a transactional `disposition` that would pass it is answered
  `rejected` with `amqp:resource-limit-exceeded` and holds none of its range. An outcome is held bare
  (`Amqp1DeliveryState.BareOutcomeOf`), and a link's end drops its deliveries from every open
  transaction (ADR-0146, BL-2125 note to decision 1.5).

Durable and shared topic subscriptions (BL-960; ADR-0146 decision 3):

- A client receiver's topic source with `durable` above none and an `expiry-policy` other than
  `link-detach` (an absent or unknown policy is `session-end`, Part 3 section 3.5.6's default) is a kept
  subscription (`Amqp1SubscriptionQueue`): a bus queue named `surl-subscription-` and the hex SHA-256 of
  the client's `container-id`, a zero byte and the link name, bound to the topic filter and carrying a
  description (hex of the encoded client address, canonical filter, applied filters, policy and sharing).
  `never` is a durable queue the bus persists; `session-end` and `connection-close` an exclusive one,
  deleted with its session (`Amqp1Session.SessionSubscriptions`) or connection. A `session-end` one is
  held by every session of the connection that consumed it - several for a shared one, or for one
  resumed after a detach - whether or not a link of that session still consumes it, and is deleted when
  the last of those sessions ends (BL-2043), so a session's end leaves a subscription another session's
  link still consumes; once a `closed` detach or a replacement deletes its queue,
  no session holds it. A kept subscription is answered
  `durable` 1, the policy applied, the `timeout` asked for `never` and none otherwise, and the
  `shared`/`global` capabilities applied.
- Who may: the `sub` right on the topic filter is all a kept subscription needs; it asks for nothing on
  `$queue/<name>`. An attach that opens the subscription inspects the queue (`InspectQueue`), then judges
  the right on its filter (`Judge`: a live subscription made and ended at once); an attach with no source
  has already inspected, to find the subscription by link name. Nothing changes before the judgement.
  A subscription already there under the name is judged on its own filter too
  (`Amqp1SubscriptionQueue.FromDescription`), so an account without that right gets
  `amqp:unauthorized-access` whether it asks the same filter, another one or no source, and the queue,
  its binding and its messages stay. A queue carrying a description takes one filter and no unbind,
  and its first only from a connection that declared it naming that description (ADR-0146 Amendment 13),
  so no client can bind a subscription's queue further. A bind the bus refuses `AccessDenied`, as when
  the queue was deleted and made again between the container's declare and its bind, is followed by one
  more declare and one more bind (`BindQueueDeclaringOnceMoreIfRefused`; BL-2165): a queue then
  carrying this subscription's description is bound and consumed, one carrying another refuses the
  attach with `amqp:resource-locked` and stays, and a second refused bind is
  `amqp:unauthorized-access`. A consume refused `AccessDenied` because the queue was made again since the
  bind, with no filter, is followed by that same bind step and one more consume, no further
  (ADR-0146 Amendment 15; BL-2298); a queue bound to another filter still refuses
  `amqp:unauthorized-access`. The container binds with `BusConnection.BindSubscriptionQueue`, which refuses a queue
  carrying no description or another (`amqp:resource-locked`, the queue stays unbound; ADR-0146 Amendment 16; BL-2299).
  The consume is `BusConnection.ConsumeSubscriptionQueue`, which takes
  only the queue carrying this description and bound to exactly this filter. The bus takes no direct
  send to a described queue, so no other protocol's `$queue` send reaches a subscription.
- Another link or connection holding the queue is `amqp:resource-locked` (a shared one is held only by a
  different description), another description replaces it, the same resumes it. A queue to be replaced
  that gains a consumer between the inspect and the delete is kept, and the attach is
  `amqp:resource-locked` too (BL-2026). So is every attach that loses its queue's name to another link
  or connection after the inspect (BL-2083): a bus answer of `QueueInUse`, `ExclusiveConsumeRefused`
  (another link consumes first), `QueueDescriptionDiffers` (a queue declared under the name with
  another description) or `QueueLocked` (another connection declared it exclusive), at the delete,
  declare, bind or consume, is `subscription in use`, and that queue stays. So is `QueueFlagsDiffer`
  from a declare when the queue then carries another description (`ConsumeRefusal`); a queue carrying
  this subscription's own description with other flags is `amqp:not-found`. A queue exclusive to
  another connection shows no filter to judge: an attach with a source is `amqp:resource-locked`, one
  with none `amqp:not-found`. Filters
  run as a message leaves the queue, as a link able to send claims it; a message they refuse, or the
  client cannot name, is acknowledged.
  An attach with no source finds the subscription by link name (plain, shared, shared and global) and is
  answered its stored source, less a no-local a shared one was stored with; with none it is
  `amqp:not-found`. A `closed` detach deletes the queue unless another consumer still takes from it.
  `Amqp1BusNodeDirectory` refuses `/queue/surl-subscription-...` with `amqp:not-found`.
- No-local (BL-2039; ADR-0146 Amendment 3): once the client's `open` is read the connection sets
  `BusConnection.PublisherName` to `amqp1:` and the `container-id`. An unshared kept subscription with
  no-local declares its queue excluding that name, so the queue takes no topic publish of any AMQP 1.0
  connection with that `container-id`, attached or detached, and every other publish. A shared
  subscription, kept or not, does not apply no-local: the entry is left out of its echoed source and its
  description, and its queue excludes nobody. Adding or dropping no-local on an unshared kept
  subscription changes the description, so it replaces the subscription.
- Non-durable shared (BL-2041; ADR-0146 Amendment 4): a client receiver's topic source with the
  `shared` capability that asks no kept subscription (`durable` `none`, or `expiry-policy`
  `link-detach`) is a bus queue named `surl-subscription-nondurable-` and the hex SHA-256 of the shared
  key (`container-id`, or none under `global`, a zero byte and the link name before its first `|`),
  auto-delete only, with a description recording policy `link-detach` whatever was asked, bound to the
  topic filter. Every such link consumes it, not exclusively, so each message goes to one of them, and
  what a link leaves unsettled when it ends goes back for the others, marked redelivered.
  The answer carries no `durable` and no `timeout`, `expiry-policy` `link-detach`, the applied filters
  and `shared` (with `global` when asked). Who may and `amqp:resource-locked` for another address or
  other filters while a link consumes are as for a kept one. The bus removes the queue with its last
  consumer, so no detach or session end deletes it. The exception is a test host's restore that changes
  the queue's description or flags (ADR-0146 Amendments 8 and 9): it ends the consumers and keeps the
  queue, so a link whose consumer ended that way no longer takes the queue with it. An attach refused
  after the declare deletes the queue while no link consumes it; an `UnknownQueue` from the bind or
  consume (the last other link ended between the calls) declares, binds and consumes once more, then
  refuses with `amqp:not-found`. An attach with no source never finds one. A queue link echoes no
  capability, and `global` without `shared` shares nothing.
- Every delete the container asks of a subscription queue is `BusConnection.DeleteQueueIfDescribed`, so it takes only the
  queue still carrying the description judged (BL-2010): replacing a stale one (`ClearStaleQueue`)
  the description just inspected and judged, only while unused; a `closed` detach
  (`DestroyKeptSubscription`) the link's own, only while unused - for a lookup link, the one found and
  judged at its attach (both through `DeleteUnusedSubscriptionQueue`); a session's end
  (`EndSessionSubscriptions`) the description the session consumed each under, unless another session
  holds that subscription; a non-durable shared attach refused after its declare (`DeclareBindAndConsume`)
  the description it declared, only while unused. A queue replaced since by one with another
  description stays. The one other delete the container asks for is a dynamic queue's, which carries no
  description (above). The bus itself deletes a connection's exclusive queues when the connection ends,
  and an auto-delete one, a non-durable shared subscription's included, when its last consumer ends -
  but not when a restore that changed its description or flags ended that consumer (ADR-0146
  Amendments 8 and 9).

`Amqp1Container` is the one `IConnectionProtocolServer`: it runs `Amqp1SecurityNegotiation`, then
`Amqp1ContainerConnection` for the account SASL logged in. The head timeout is one clock, which has the
time `ExchangeContext.GetFirstHeadTimeLeft()` gives when `ServeAsync` starts: the head timeout less the
time since `ExchangeContext.FirstHeadClockStartTimestamp`, or the whole head timeout from then when that
is null. It covers the protocol headers, a TLS upgrade a TLS header asks for and SASL, up to the
client's `open`. When it runs out the connection closes with no more bytes and a log note (with no time
left, no bytes at all). An infinite head timeout never fires, and frames after `open` have no head
timeout. An exchange cancelled for a limit (`--max-time`, idle) after `open` writes `close` with
`amqp:resource-limit-exceeded` on that one-second write deadline; before `open` it writes nothing. Only
shutdown lets the cancellation escape. The command line and composition are BL-514.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, and may also reference the
horizontal libraries ADR-0107 decision 0 names (`Surl.MessageBus`) - never another protocol
server, original or extended. Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream`
or `HttpListener` here; the transport comes from the listener seam.
