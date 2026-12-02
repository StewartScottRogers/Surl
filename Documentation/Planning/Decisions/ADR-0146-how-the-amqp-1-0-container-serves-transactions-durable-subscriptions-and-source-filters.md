# ADR-0146 — How the AMQP 1.0 container serves transactions, durable subscriptions and source filters

- **Status:** Accepted
- **Date:** 2026-11-06
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-11-06,
  in BL-707. BL-961 gives `Surl.MessageBus` an all-or-none batch publish (decision 1.6), BL-955 a
  filtered queue consumer and a subscription description on a named queue (decisions 2.4 and 3.2),
  BL-956 builds the coordinator, `declare`, `discharge` and transactional posting (decisions 1.1 to
  1.4 and 1.6 to 1.8), BL-957 transactional retirement and acquisition (decision 1.5), BL-958 the
  JMS selector (decision 2.2), BL-959 the source filters (decisions 2.1, 2.3 and 2.4), and BL-960
  durable and shared topic subscriptions (decision 3).
- **Builds on:** [ADR-0107](ADR-0107-how-the-amqp-1-0-container-answers-amqp1-and-amqp1s.md) (the
  container, its nodes, links, transfers and settlement),
  [ADR-0083](ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md)
  (the oracle is the specification; the Curl port is never proof),
  [ADR-0100](ADR-0100-the-stores-synergetic-protocols-share-files-mail-the-message-bus-and-accounts.md)
  decision 3 (the shared message bus, its queues, bounds and persistence),
  [ADR-0102](ADR-0102-what-the-mail-file-message-and-group-options-mean-to-the-shared-stores.md)
  decision 3.4 (topic access), [ADR-0112](ADR-0112-how-the-amqp-0-9-1-broker-answers-amqp-and-amqps.md)
  decision 6 (AMQP 0-9-1's transactions, the nearest precedent), [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md)
  (every store a peer can fill is bounded) and [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md)
  (the stand-in: seed, reset, snapshot, restore, determinism).
- **Amends:** ADR-0107 decision 5's "Not served yet" bullet, which this ADR replaces once BL-956,
  BL-959 and BL-960 are built; until each is, ADR-0107's interim answer stands for its item.
  ADR-0107 decision 4's refusal of a `coordinator` target (matrix row `Amqp1:Surl-Nodes-6`) ends
  with BL-956. ADR-0100 decision 3.3's bus gains three operations (decisions 1.6, 2.4 and 3.2).
  The amendments are recorded here only, because BL-707 touches only this folder and
  `Documentation/Conformance/Extended/Amqp1.md`; the earlier ADRs point forward when their builders
  edit them.

## Context

ADR-0107 decision 5 left three parts of AMQP 1.0 "not served yet": transactions, durable topic
subscriptions and source filters. Until now the container refuses a `coordinator` target with
`amqp:not-implemented`, answers a topic source that asks for durability with `durable` `none`, and
leaves a client's `filter` map out of its answering source, which Part 3 section 3.5.3 defines as
"those filters were not applied" - the client then decides whether to go on.

A test suite using Surl as a stand-in broker (root `CLAUDE.md`, "Surl is a stand-in for tests")
meets all three: a JMS client over AMQP 1.0 (Apache Qpid JMS, the ActiveMQ Artemis and Azure Service
Bus clients) opens a transacted session with `Session.SESSION_TRANSACTED`, creates a durable
subscriber with `createDurableSubscriber`/`createSharedDurableConsumer`, and passes a message
selector to `createConsumer`. Each of those, against today's container, fails or silently gets
different behaviour.

As in ADR-0107, the container is judged by its specification (ADR-0083 decision 1), never by the
Curl port, whose client sends none of the three. The specification read is **OASIS AMQP Version
1.0, 29 October 2012** (below "Part n"):

- Part 4, transactions: 4.1 transactional messaging, 4.2 declaring a transaction, 4.3 discharging a
  transaction, 4.4 using a transaction (4.4.1 transactional posting, 4.4.2 transactional retirement,
  4.4.3 transactional acquisition, 4.4.4 interaction of settlement with transactions), 4.5
  transaction coordination (4.5.1 `coordinator`, 4.5.2 `declare`, 4.5.3 `discharge`, 4.5.4
  `transaction-id`, 4.5.5 `declared`, 4.5.6 `transactional-state`, 4.5.7 `txn-capability`, 4.5.8
  `transaction-error`);
- Part 3 section 3.5: 3.5.1 filtering messages, 3.5.3 `source` (its `durable`, `expiry-policy`,
  `timeout`, `filter` and `capabilities` fields), 3.5.5 `terminus-durability`, 3.5.6
  `terminus-expiry-policy`, 3.5.8 `filter-set`;
- Part 2 section 2.6.6 (detaching: `closed` true destroys the terminus) and section 2.8.15 (the
  error conditions, `amqp:resource-locked` among them).

Two convention documents fill what the specification leaves to registries, read as conventions and
never as verdicts:

- the **AMQP filter registry** kept by Apache Qpid (`apache-filters.xml`), which names the filter
  types and descriptors: `apache.org:legacy-amqp-direct-binding:string` (`0x0000468C:0x00000000`),
  `apache.org:legacy-amqp-topic-binding:string` (`0x0000468C:0x00000001`),
  `apache.org:legacy-amqp-headers-binding:map` (`0x0000468C:0x00000002`),
  `apache.org:no-local-filter:list` (`0x0000468C:0x00000003`) and
  `apache.org:selector-filter:string` (`0x0000468C:0x00000004`);
- **Jakarta Messaging 3.1** section 3.8.1 (message selector syntax, the SQL-92 subset JMS
  selectors use) and the OASIS **AMQP JMS Mapping** working draft for which AMQP field each JMS
  header name reads.

The bus (ADR-0100 decision 3.3) has named queues (durable, exclusive, auto-delete, bound to
filters, persisted when durable and neither exclusive nor auto-delete) and competing consumers,
but no batch publish, no consumer that takes only some messages, and nothing kept beside a queue
but its flags and bindings.

## Decision

### 1. Transactions (Part 4)

1. **The coordinator (4.5.1, 4.5.7).** An `attach` whose target is a `coordinator` (descriptor
   `amqp:coordinator:list`, `0x30`) is answered as any receiving link (ADR-0107 decision 4: role
   receiver, credit 100), its target a `coordinator` whose `capabilities` are the ones the container
   serves: **`amqp:local-transactions`**, **`amqp:multi-txns-per-ssn`** and
   **`amqp:multi-ssns-per-txn`**. `amqp:distributed-transactions` and
   `amqp:promotable-transactions` are left out when asked, so the client decides whether to go on,
   as Part 3 section 3.5.3 has it for filters. A coordinator needs no topic access: each message a
   transaction posts is judged when it is posted (decision 1.4).
2. **Scope.** A transaction belongs to the **connection**: any coordinator link and any link on any
   session of that connection may use it (hence `multi-ssns-per-txn`), and a session may run
   several at once (`multi-txns-per-ssn`). A transaction id from another connection is unknown.
3. **Declare (4.2, 4.5.2, 4.5.5).** A transfer on a coordinator link whose body is one
   `amqp-value` holding a `declare` (`0x31`) is answered with a `disposition` whose state is
   `declared` (`0x33`) carrying the new `txn-id`. Ids are **4-byte binaries counting up from
   `00 00 00 01` per connection**, never reused on it, so a test sees the same ids every run
   without seeding. A `declare` with a `global-id` (a distributed transaction) is answered
   `rejected` with `amqp:not-implemented`. More than **100 open transactions** on one connection
   (ADR-0006) is answered `rejected` with `amqp:resource-limit-exceeded`. Any other body on a
   coordinator link is answered `rejected` with `amqp:decode-error`.
4. **Transactional posting (4.4.1).** A transfer to a receiving link whose `state` is
   `transactional-state` (`0x34`) naming an open transaction is judged at once as ADR-0107 decision
   6 judges any transfer (format, size, topic access, address). A transfer it would refuse is
   answered at once with `transactional-state` whose outcome is `rejected` with that error, and is
   not part of the transaction. Otherwise the message is **held in the transaction, not published**,
   and the container answers `transactional-state` with outcome `accepted` - the provisional
   outcome - settling it per its `rcv-settle-mode` `first`. Held messages count, with the
   connection's partial deliveries, against `--max-filesize` (ADR-0107 decision 6); past it the
   transfer is answered `rejected` with `amqp:resource-limit-exceeded`. A `txn-id` naming no open
   transaction is answered `rejected` with **`amqp:transaction:unknown-id`**, settled, outside any
   transaction.

   *Amended 2026-11-28 (BL-2082), pointing at
   [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md). Decided by Claude under Stewart's
   delegation:* a connection's open transactions hold at most **100000** posted messages between
   them (`MaxHeldMessages`, the number `Surl.MessageBus`'s `DefaultMaxMessagesPerQueue` gives), so
   empty messages, which add no bytes, cannot be held without end. The bound is on their number:
   each held message also keeps its node's name, which no byte bound counts. Messages posted from
   one attached link share one copy of it; a link attached again has its own. A posting that would
   be held past the bound is not held; it is refused with `amqp:resource-limit-exceeded` (`too many messages
   held in open transactions`), the transaction and its link staying open, and, as ever, a
   pre-settled posting is answered by nothing. Discharging or rolling back a transaction frees its
   share. The bound applies under every `--max-filesize`, **0 included**: that 0 lifts the byte
   bound on an upload, not the bounds on how many things a peer can make the server keep. It is a
   named constant, not an option, as the other counts are (decision 1.3), and does not follow a
   bus composed with another per-queue bound, which still judges the commit (decision 1.6). This
   ends the BL-2064 note's "nothing caps the number of messages" under decision 1.7; their bytes
   stay unbounded under 0.

   The same note corrects this decision's wording: a posting refused for the byte bound or the
   message bound is answered `transactional-state` with outcome `rejected` and
   `amqp:resource-limit-exceeded`, as any other transfer the container would refuse, not with a
   bare `rejected` (ADR-0107 decision 7's BL-2044 note).

   Alternatives: a bound per transaction would let a connection hold 100 times as many
   (decision 1.3). A smaller number, 10000 say, would refuse a bulk send that one queue of the bus
   takes whole. Counting each message as some bytes against `--max-filesize` would bound nothing
   under 0 and would make the byte bound mean something other than bytes.

   *Amended 2026-11-28 (BL-2125), pointing at
   [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md). Decided by Claude under Stewart's
   delegation:* the node names the held messages keep are bounded too. A connection's open
   transactions keep at most **16777216** characters (16 Mi, `MaxHeldNodeNameChars`) of node names
   between them. Each name string is counted once in each transaction that holds a message keeping
   it, so the postings of one attached link add its name once per transaction, and each link
   attached again adds its own, the same name or not. A posting that would pass the bound is not
   held; it is refused with `amqp:resource-limit-exceeded` (`too many node names held in open
   transactions`), the transaction and its link staying open, and a pre-settled one is answered by
   nothing. Discharging or rolling back a transaction frees its share. The bound applies under
   every `--max-filesize`, 0 included, and is a named constant, as `MaxHeldMessages` is. The
   message bound is judged first, then this one, then the byte bound.

   Alternatives: counting each held message's name would refuse an ordinary bulk send to a long
   name, whose one string they share. Keeping one string per address on the connection would need a
   table of its own that a peer can fill, with its own bound. Counting names against
   `--max-filesize` would bound nothing under 0.
5. **Transactional retirement and acquisition (4.4.2, 4.4.3, 4.4.4).** A client `disposition`
   whose state is `transactional-state` holds its outcome (`accepted`, `rejected`, `released`,
   `modified`) in the transaction: the delivery stays acquired by its link and is neither
   redelivered nor dropped until the transaction is discharged. A `flow` whose `properties` map
   carries `txn-id` makes the deliveries the container then sends on that link carry
   `transactional-state` naming that transaction, until a `flow` without it: those deliveries are
   acquired in the transaction, and a rollback returns them to their queue (marked redelivered)
   unless the link retired them outside it. Topic deliveries have nothing to return: their
   outcomes only settle them (ADR-0107 decision 6), in or out of a transaction.

   *Amended 2026-11-28 (BL-2044), pointing at
   [ADR-0107](ADR-0107-how-the-amqp-1-0-container-answers-amqp1-and-amqp1s.md) decision 5 and this
   ADR's decision 3 and Amendment 4:* "Topic deliveries have nothing to return: their outcomes only
   settle them" holds for a live subscription only, and the reference there is to ADR-0107 decision
   **5** (its "The client's outcome" bullet), not decision 6. A topic link that consumes a
   subscription's bus queue, for a kept subscription (decisions 3.1 to 3.6) or a non-durable shared
   one (Amendment 4), is sent queue deliveries. Their outcomes act on the queue, one stated in a
   transaction being held until the commit, and a rollback returns to the queue, marked
   redelivered, those acquired in the transaction that the link has not retired outside it.

   *Amended 2026-11-28 (BL-2125), pointing at
   [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md). Decided by Claude under Stewart's
   delegation:* what a connection's open transactions keep of the container's deliveries is bounded,
   in three ways.
   - **Acquired deliveries: at most 100000** between them (`MaxAcquiredDeliveries`, the number
     `Surl.MessageBus`'s `DefaultMaxMessagesPerQueue` gives). An unsettled delivery counts from when
     it is sent until its transaction is discharged or its link ends, also after the client settles
     it outside the transaction. At the bound a link whose `flow` names an open transaction has no
     room, as one holding 1000 unsettled has none: it is sent nothing more, its bus consumer is given
     credit 0, so a queue's messages stay ready for another link (Amendment 7), and a `drain` gives
     its credit back. A live topic link has no consumer: up to 1000 messages wait on it and later ones
     are dropped, as on any link that cannot send. It sends again when a discharge or a link's end
     frees room, or a `flow` stops naming the transaction. A link whose deliveries are pre-settled adds none and is not stopped. A
     delivery partly written is finished.
   - **Held outcomes: at most 100000** between them (`MaxHeldOutcomes`). A transactional
     `disposition` that would pass it is answered as one naming an unknown id is (Amendment 1), with
     `rejected` and `amqp:resource-limit-exceeded` (`too many outcomes held in open transactions`):
     none of its range is held, and the deliveries stay as they were, also when the client sent it
     settled: they stay unsettled on the link, and the transaction can still be committed without
     them. A delivery that already has a held outcome adds none, so stating it again is accepted at
     the bound.
   - **Nothing a peer sized.** An outcome is held bare: `accepted`, `rejected` and `released` with
     no field, `modified` with only `delivery-failed` and `undeliverable-here`, and any other state,
     `received` included, as no outcome. So the `error`, `message-annotations` and other fields a
     client sends are not kept, and under `rcv-settle-mode` `second` a commit's settling
     `disposition` states the bare outcome. A link's end drops its deliveries from every open
     transaction, which neither a commit nor a rollback would change, so an ended link and its
     address are not kept either.

   All of this applies under every `--max-filesize`, with named constants, no option.

   Alternatives: sending past the bound outside the transaction would retire for good a delivery the
   client believes a rollback returns. Detaching the link or closing the connection would end work
   the transaction can still commit. Holding part of a refused `disposition`'s range would leave the
   client unable to tell which part. Dropping a delivery from the count when the client settles it
   outside the transaction would not bound the held outcomes and needs a second path back from the
   delivery to each transaction.

6. **Discharge (4.3, 4.5.3, 4.5.8).** A transfer on a coordinator link holding a `discharge`
   (`0x32`):
   - with **`fail` true** rolls the transaction back: held messages are dropped, held outcomes are
     forgotten (their deliveries acquired and unsettled again, as AMQP 0-9-1's rollback puts them
     back outstanding), acquired deliveries return as decision 1.5 says; answered `accepted`;
   - with **`fail` false** commits it: the held messages are published **all or none** through the
     bus's batch publish (BL-961), in the order they were posted, then the held outcomes are applied
     in order; answered `accepted`. If the bus refuses any message of the batch (`StoreFull`,
     `QueueFull` sending straight to a queue, `TooManyTopics`), it publishes none of them, the
     transaction is rolled back as with `fail` true, and the `discharge` is answered `rejected` with
     **`amqp:transaction:rollback`**;
   - naming no open transaction, `rejected` with **`amqp:transaction:unknown-id`**.

   A discharged transaction's id is never valid again on the connection.
7. **Ending.** A transaction is rolled back, with no frame of its own, when the coordinator link
   that declared it detaches, when that link's session ends, and when the connection ends. There is
   no transaction time-out: `amqp:transaction:timeout` is never sent, and the 100-transaction and
   `--max-filesize` bounds keep what a transaction holds finite.

   *Amended 2026-11-28 (BL-2064), pointing at
   [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) and
   [ADR-0107](ADR-0107-how-the-amqp-1-0-container-answers-amqp1-and-amqp1s.md) decision 7:* under
   `--max-filesize 0`, which is no limit, what a transaction holds has no byte bound, so the two
   bounds named above do not keep it finite then. The 100-transaction limit
   (`MaxOpenTransactions`) bounds only how many transactions are open at once on a connection:
   under 0 nothing caps the number of messages one of them holds or their bytes. The bus judges its
   own bounds on those messages only at the commit (decision 1.6), after they have been held.

8. **Pre-settled control messages.** A `declare` or `discharge` the client sends pre-settled is
   still applied; per Part 2 section 2.6.12 nothing answers it, so the client never learns the id
   or the result, which is its choice.

### 2. Source filters (Part 3 sections 3.5.1, 3.5.3, 3.5.8; the filter registry)

1. **Which filters are applied.** An entry of a source's `filter` map is recognised by its
   **descriptor** (symbol or ulong form; its key is the client's own name and is echoed). The
   container applies:
   - `apache.org:selector-filter:string` - a JMS selector (decision 2.2), on topic and queue links;
   - `apache.org:no-local-filter:list` - on a **topic** link, messages published by the same
     connection are not delivered, through the bus's `noLocal` subscription; on a queue link it is
     not applied (JMS defines no-local for topics only);
   - `apache.org:legacy-amqp-direct-binding:string` - the message's routing key equals the value;
   - `apache.org:legacy-amqp-topic-binding:string` - the routing key matches the value as an AMQP
     0-9-1 topic pattern (`.`, `*`, `#`, the rules `AmqpTopicExchangeNames` already holds);
   - `apache.org:legacy-amqp-headers-binding:map` - the message's application properties match the
     map under its `x-match` (`all`, the default, or `any`), as the AMQP 0-9-1 headers exchange
     does (ADR-0112).

   A message's **routing key** is its `subject` when it has one, else its bus topic written as
   `AmqpTopicExchangeNames` writes it (`/` becomes `.`), so a message another protocol published is
   routed as AMQP 0-9-1 would route it; a message sent straight to a queue with no `subject` has no
   routing key and matches neither binding. Several applied filters must **all** match. Every
   applied entry is echoed in the container's source under the client's key; an entry with any
   other descriptor (`apache.org:xquery-filter:string` among them) is left out, so the client
   decides, as section 3.5.3 has it. A filter map on a **target** is not part of AMQP and is
   ignored.
2. **The JMS selector** (Jakarta Messaging 3.1 section 3.8.1) is parsed and evaluated by a
   hand-built recogniser in `Surl.Extended.Protocol.Amqp1` (BL-958): literals (strings with `''`,
   exact and approximate numbers, `TRUE`, `FALSE`), identifiers, parentheses, `NOT`, `AND`, `OR`,
   `=`, `<>`, `<`, `<=`, `>`, `>=`, `+`, `-`, `*`, `/`, `[NOT] BETWEEN`, `[NOT] IN`,
   `[NOT] LIKE ... [ESCAPE ...]` and `IS [NOT] NULL`, keywords in any case, with SQL's three-valued
   logic: an identifier the message lacks is NULL, and a message is selected only when the
   expression is TRUE. Identifiers read, per the AMQP JMS Mapping draft: `JMSMessageID` the
   `message-id`, `JMSCorrelationID` the `correlation-id`, `JMSType` the `subject`, `JMSPriority`
   the header's `priority` (default 4), `JMSDeliveryMode` `'PERSISTENT'` when the header's
   `durable` is true else `'NON_PERSISTENT'`, `JMSTimestamp` the `creation-time` and
   `JMSExpiration` the `absolute-expiry-time`, both as milliseconds; any other identifier the
   application property of that name. For a message another protocol published, these read the
   fields ADR-0107 decision 6 maps it to (headers as application properties). A selector longer than
   **4096 characters**, nested deeper than **32** levels, or that does not parse refuses the
   attach (ADR-0107 decision 4: a null source, then a closing `detach`) with **`amqp:invalid-field`**
   and fixed text; an empty selector selects every message and is echoed.
3. **Answering.** The container's source carries the applied filters, its `default-outcome` and
   `distribution-mode` as ADR-0107 decision 5 sets them.
4. **Where filters run.** On a topic link the container evaluates the filters on each message the
   subscription hands it, before it waits for credit (ADR-0107's `Amqp1:Surl-Delivery-1`), so a
   message filtered out never counts against the 1000 waiting. On a queue link the filters go to the
   bus as a **consumer predicate** (BL-955): a consumer is offered only messages its predicate
   accepts, a message no consumer accepts stays ready in the queue for one that will, and round
   robin runs among the consumers that accept it. The bus calls the predicate under its lock, so it
   must be pure and quick; a selector is both.

### 3. Durable and shared topic subscriptions (Part 3 sections 3.5.3, 3.5.5, 3.5.6; Part 2 section 2.6.6)

1. **What a durable subscription is.** A receiving link's source on a `/topic/` address with
   `durable` `configuration` (1) or `unsettled-state` (2) and `expiry-policy` `never` makes a
   **durable subscription**: a bus named queue, durable and neither exclusive nor auto-delete, bound
   to the topic filter, which keeps every matching message while no link is attached and so is
   persisted under `--directory`, reset, snapshotted and restored with the bus (ADR-0100 decision
   3.7, ADR-0124). It is named `surl-subscription-` and the lowercase hex of the SHA-256 of the
   client's `container-id`, a zero byte and the link's `name` - stable, any length of either fits,
   and no client text reaches a queue name. The container answers `durable` **`configuration`**:
   the terminus is kept but its unsettled state is not, because links are never resumed (ADR-0107,
   `Amqp1:Core-2.6.13-1`); deliveries unsettled when the link detaches go back to the subscription's
   queue, marked redelivered. `timeout` is answered as asked; it is moot with `never`.
2. **What the bus keeps beside it.** The subscription's queue carries a **subscription description**
   (BL-955): the source's address and the canonical encoding of its applied filter entries, kept,
   persisted and snapshotted with the queue, and readable without consuming. Filters apply when a
   message is taken from the queue, not when it is copied in, so a durable subscriber's queue fills
   with every matching topic message and drops at delivery those its filters refuse (acknowledging
   them, since the queue is the subscription's alone). Its bounds are any queue's (ADR-0100
   decision 3.6): past `TooManyQueues` the attach is refused with
   `amqp:resource-limit-exceeded`.
3. **Reattaching.** An attach with the same `container-id` and link name finds the subscription:
   - with the **same address and filters**, it resumes it and receives what was kept;
   - with a **different address or filters**, the subscription is replaced - its queue deleted with
     its messages and a new one declared - as Jakarta Messaging 3.1 has a durable subscription
     whose topic or selector changes be unsubscribed and created anew;
   - with **no source** (`source` null, which a JMS client sends to unsubscribe), it is answered with
     the subscription's own source (address, `durable`, `expiry-policy`, the applied filters); with
     none of that name it is refused as today (`amqp:not-found`).

   A second attach to a subscription another link holds is refused with **`amqp:resource-locked`**
   (Part 2 section 2.8.15), unless the subscription is shared (decision 3.5).
4. **Ending one.** A `detach` with `closed` true destroys the terminus (Part 2 section 2.6.6): the
   subscription's queue is deleted with its messages. A `detach` with `closed` false, the session's
   end or the connection's end leaves it. An address naming a `surl-subscription-` queue directly
   (`/queue/surl-subscription-...`) is refused with `amqp:not-found`, so only the subscriber reaches
   it. *(2026-11-27: of the AMQP 1.0 address only. Other protocols may delete and purge the queue by
   name as [Amendment 2](#amendment-2-bl-2027-2026-11-27-who-may-delete-or-purge-a-subscription-queue-by-name)
   says, and get from and consume it by name as
   [Amendment 5](#amendment-5-bl-2047-2026-11-27-who-may-get-from-or-consume-a-subscription-queue-by-name)
   says.)*
5. **Shared subscriptions.** A source whose `capabilities` include **`shared`** names a subscription
   several links consume at once, competing as queue consumers do (ADR-0100 decision 3.3): its key
   is the link name up to the first `|` (the suffix a JMS client adds to tell the links of one shared
   subscription apart), with the `container-id` - or without it when the capabilities also include
   **`global`**. The container echoes the capabilities it applied. A shared subscription is
   destroyed by a `closed` detach only when it is the last link attached.
6. **The shorter expiry policies.** With `durable` above `none`, `expiry-policy` **`session-end`**
   or **`connection-close`** keeps the subscription - a bus queue exclusive to the connection and
   not persisted - until that event, so a link detached with `closed` false and attached again under
   the same name in the same session or connection resumes it; `link-detach` is the same as
   `durable` `none`. The container answers the policy it applied, `durable` `configuration` for the
   first two and `none` for `link-detach`, and `timeout` 0: it removes the terminus at the event
   itself.

   *Amended 2026-11-28 (BL-2073), recording what BL-2043 decided. Decided by Claude under
   Stewart's delegation:* for `session-end`, "that event" is the end of the **last** session of the
   connection that consumed the subscription. It is deleted then, shared or not, whether or not a
   link of that session still consumes it. Several sessions can hold one: a shared one, or one
   resumed in another session after a detach. An earlier session's end leaves it, because deleting
   it then would take the queue from a session that still holds it, even while a link of that session
   consumes it. One rule for shared and unshared subscriptions is the simplest. Once a `closed`
   detach (decisions 3.4 and 3.5) or a replacement (decision 3.3) deletes the queue, no session holds
   that subscription, so a session that held it cannot keep alive a later one made under the same
   name.
7. **Who may.** A durable or shared subscription needs the `Subscribe` right on its topic filter
   under `--topic-access` (ADR-0102 decision 3.4), judged at every attach, resumed ones included;
   refused, the attach gets `amqp:unauthorized-access` as ADR-0107 decision 4 says.

## Alternatives considered

- **Keeping the interim answers.** Part 3 section 3.5.3 lets a container leave filters out and
  answer `durable` `none`, and refusing a coordinator is legal. But a JMS stand-in that ignores
  selectors hands the test messages it filtered out, and one without transactions fails a
  transacted session outright; root `CLAUDE.md` says nothing is left out because it is hard.
- **Committing in order without the bus's batch, as AMQP 0-9-1's `tx` does (ADR-0112 decision 6).**
  The 0-9-1 `tx` class says plainly that nothing is atomic across queues, so its broker may publish
  part of a commit. Part 4 makes no such allowance: a discharge either commits the transaction or
  answers `amqp:transaction:rollback`. A commit that published half its messages and then said
  "rolled back" would lie to the test, so the bus gains an all-or-none batch.
- **Transaction ids from `ExchangeContext.Identifiers` (random, seedable).** A per-connection
  counter is deterministic with no seed and cannot collide on its connection, which is the id's
  whole scope (decision 1.2).
- **Evaluating selectors in the bus.** The bus is protocol-neutral and knows nothing of JMS headers
  or AMQP properties; a predicate keeps the selector in the AMQP 1.0 library and the bus generic.
- **Filtering a durable subscription when a message is copied into its queue.** That would need the
  bus to call a protocol's code on every topic publish, even with no subscriber attached, and to
  persist something it can evaluate after a restart. Filtering at delivery keeps the bus generic at
  the cost of holding messages the filters will drop, which the queue's bounds already limit.
- **Naming the subscription queue from the container id and link name in clear.** Both are client
  text of any length and alphabet; a hash keeps the bus's queue-name rules out of the client's
  hands.

## Consequences

- `Documentation/Conformance/Extended/Amqp1.md` gains rows for Part 4, the filter set and the
  terminus fields, each naming its building task; `Amqp1:Surl-Nodes-6` changes from the refusal to
  BL-956's coordinator.
- `Surl.MessageBus` grows three operations, each useful beyond AMQP 1.0: a batch publish (a
  STOMP or Kafka transaction can use it), a consumer predicate (any selector), and a description kept
  with a named queue (any durable subscription).
- A stand-in test can now run a transacted JMS session, a durable or shared subscriber and a
  selector against Surl, and inspect a durable subscription's queue through `Surl.Api` like any
  other.

## Amendment 1 (BL-957): details of decision 1.5

Decided by Claude under Stewart's delegation.

- A `disposition` in `transactional-state` naming no open transaction is answered with a `disposition`
  from the container (sender role, same range) whose state is `rejected` with
  `amqp:transaction:unknown-id`. It is not settled and changes nothing: the deliveries stay as they
  were, so the client may retire them again outside any transaction.
- A client that settles in the transactional `disposition` has the delivery removed from the link's
  unsettled set at once; a rollback puts it back (unless its link has ended), and a commit applies the
  outcome. Under `rcv-settle-mode` `second`, a commit settles the deliveries the client left unsettled.
- A later `disposition` for a delivery replaces the outcome held for it; one outside any transaction
  drops the held outcome and applies as ADR-0107 decision 5 says.
- A rollback returns every queue delivery acquired in the transaction that is still unsettled on its
  link, including one retired inside the transaction, to its queue marked redelivered. A delivery the
  link settled outside the transaction stays retired. A `flow` naming a `txn-id` that is not open
  acquires nothing.

## Amendment 2 (BL-2027, 2026-11-27): who may delete or purge a subscription queue by name

Decided by Claude under Stewart's delegation.

Decision 3.7 gives a subscription to whoever has `Subscribe` on its topic filter, but the bus's
delete and purge of a named queue judged no grant, so any client that knew or derived a
`surl-subscription-` name could remove another account's kept subscription, for example with AMQP
0-9-1's `queue.delete`.

- `Surl.MessageBus`'s delete and purge by name, on a queue carrying a subscription description, need
  `sub` covering **every** filter the queue is bound to; otherwise they are `AccessDenied` (AMQP 0-9-1
  answers `403`), and the queue, its bindings and its messages stay.
- A described queue bound to **no** filter is refused whenever any `--topic-access` grant is
  configured: there is nothing to judge, and secure by default refuses it. With no grant, everyone may.
- A queue with no description is deleted and purged as before.
- The AMQP 1.0 container's own deletes (`DeleteQueueIfDescribed`: ending a subscription, replacing it,
  and a session's end) ask for no grant: the container judges access at the attach (decision 3.7), and a
  session's end must remove what it made.

Alternatives: asking for `$queue/<name>` rights would lock out the subscriber, who needs no queue grant
(decision 3.7); refusing every delete by name would take away the clean-up an account with the filter's
right may reasonably do. The check reads the bindings as they are at the delete. Until BL-2164 builds
[Amendment 13](#amendment-13-bl-2163-2026-11-28-a-subscription-queue-takes-one-filter-and-no-unbind),
an unbind asks for no grant, so an account with `sub` on another filter can still swap the bindings
first; Amendment 13 keeps other clients' bindings off a described queue.

## Amendment 3 (BL-2037, 2026-11-27): no-local on a kept subscription

Decided by Claude under Stewart's delegation.

Decision 2.1 withholds, on a topic link, what "the same connection" publishes, and decision 3 says
nothing about it. A kept subscription can outlive its connection, and its queue keeps no publisher.
Read for this: **Jakarta Messaging 3.1**.

- Section 8.3.3 (unshared durable subscriptions): "The noLocal parameter may be used to specify that
  messages published to the topic by the Session, JMSContext or TopicSession's own connection, or any
  other connection with the same client identifier, will not be added to the durable subscription."
  The same section makes a resubscribe with a different `noLocal` value "equivalent to unsubscribing
  (deleting) the old one and creating a new one".
- Section 8.3.1 (unshared non-durable subscriptions) speaks of "its own connection" only.
- Appendix A.3.8.1 and A.3.8.2: `noLocal` "is not supported" for shared non-durable or shared durable
  subscriptions; sections 8.3.2 and 8.3.4 give it no meaning.

This amends decision 2.1 for kept subscriptions (decisions 3.1, 3.5 and 3.6). BL-2038 builds the bus
part and BL-2039 the container part; until both are done a kept subscriber is echoed the filter and
still receives its own publishes.

1. **Which links.** A link served as a live topic subscription is unchanged: the bus's `noLocal`
   subscription withholds what its own connection publishes. That includes a link asking `shared`
   with `durable` `none` or `expiry-policy` `link-detach`, which the container does not serve as
   shared. A kept subscription that is not shared, under any of `never`, `session-end` and
   `connection-close`, applies no-local as items 2 to 7 say.
2. **Whose publishes.** The client is identified by the `container-id` of its `open` (Part 2 section
   2.7.1), which stands where JMS has the client identifier and already keys the subscription
   (decision 3.1). A kept subscription with no-local is withheld every topic publish made by an AMQP
   1.0 connection of this instance whose `open` carried the subscriber's `container-id`: the
   subscribing connection, any other open at the same time, and any later one, **whether or not a link
   is attached**, and across a restart for `never`. Every other publish reaches it: another
   `container-id`, another protocol, the test host's own publish and a seed. The account plays no
   part; a client that gives another's `container-id` only keeps its own messages from that
   subscriber.
3. **Where.** The bus withholds at **copy-in**: the message is never put in the queue, so it counts
   against no queue bound. The withheld copy raises no store change, counts in none of `QueuedCount`,
   `FullQueueCount` and `UnconsumedQueueCount`, and the out-of-space fault is not asked for it. The
   publish otherwise behaves as before: logs, retained slot, live subscriptions and other queues take
   it, and the publisher is answered `accepted`.
4. **What `Surl.MessageBus` adds (BL-2038).**
   - `BusConnection.PublisherName`: a settable, nullable, opaque name of the client publishing through
     the connection, `null` unless a server sets it. The AMQP 1.0 container sets it, once the client's
     `open` is read, to `amqp1:` followed by the `container-id`, so another protocol that names its
     publishers prefixes its own scheme family and never matches.
   - An `excludedPublisherName` parameter on a `BusConnection.DeclareQueue(name, flags,
     subscriptionDescription, excludedPublisherName)` overload: a topic publish through a connection
     whose `PublisherName` equals it, ordinally, is not copied into the queue. A publish with no
     connection or no publisher name is never withheld. It needs a subscription description (an
     `ArgumentException` without one). It is set when the queue is declared, before it is bound, so no
     publish slips in. A redeclare that passes every other redeclare check, the description matching,
     sets it on the existing queue, so an unshared subscription persisted before BL-2038 gains it when
     its subscriber next attaches (what is already queued stays). A declare passing `null` changes
     nothing.
5. **Persisted and snapshotted.** The excluded publisher name is kept beside the description:
   persisted with a `never` subscription, and snapshotted and restored with its queue; it goes with a
   queue that a reset or delete removes, and stays with a queue a reset keeps. When some persisted
   queue has one, `queues/index` is written as `SURL-BUS-QUEUES-3`, where every queue's description
   field is followed by `0x00`, or `0x01` and the excluded publisher name. Otherwise it is written as
   before, and `SURL-BUS-QUEUES-1` and `SURL-BUS-QUEUES-2` files still load.
6. **A transaction's batch** is published through the committing connection, so its topic entries are
   withheld exactly as single publishes are, and the batch's bound check counts no withheld copy.
7. **Reattaching** needs no new rule: no-local is among the applied filters the description holds
   (decision 3.2), so the same filters resume the subscription, and adding or dropping no-local
   replaces it (decision 3.3), as section 8.3.3 says. A lookup attach is answered the filters the
   container applies to the subscription it found (for a shared one, see item 8).
8. **A shared subscription** (decision 3.5) does **not** apply no-local, `global` or not, durable or
   not durable: the entry is left out of the echoed source and of the description, so the client
   decides whether to go on (Part 3 section 3.5.3), and the queue excludes nobody. A shared
   subscription an earlier build persisted with the entry in its description differs from what is now
   planned, so its next attach with a source replaces it.
9. **The echo** therefore names no-local exactly where it is applied: a live topic link, and a kept
   subscription that is not shared. A queue link and a shared subscription leave it out.

### Alternatives considered (Amendment 3)

- **The subscribing connection only**, as for a live link. A `never` subscription outlives it, so a
  client resuming would receive what it published on a later connection, against section 8.3.3.
- **Only while a link is attached.** Section 8.3.3 says such messages are not added to the
  subscription, attached or not.
- **Withholding at delivery**, as filters run (decision 2.4). Every queued message would have to keep
  its publisher in memory, in its file and in snapshots, and messages that are never to be delivered
  would use the queue's bounds.
- **A predicate the bus calls at copy-in.** That is the cost "Alternatives considered" above rejects
  for selectors: protocol code run on every topic publish, and a rule the bus must persist and still
  evaluate after a restart. Comparing two opaque names has neither cost: the bus stays
  protocol-neutral and calls no protocol code, and the name is a string in its files.
- **Identifying the client by account.** Anonymous clients would all be one client, and JMS names the
  client identifier.
- **Own connection only for `session-end` and `connection-close`.** It needs a second bus rule for
  queues that only the same `container-id` can resume anyway.
- **Applying no-local to a non-`global` shared subscription by `container-id`**, or to any shared one
  by whoever declared it. Jakarta Messaging gives it no meaning, a `global` one has no single client,
  and the first declarer would make the answer depend on attach order.
- **Refusing a shared attach that asks for it.** Part 3 section 3.5.3 has a container leave out what it
  does not apply.
- **Leaving it out of every kept subscription.** Honest, but a JMS durable subscriber asking
  `noLocal` is a real use of the stand-in, and root `CLAUDE.md` says nothing is left out because it is
  hard.

## Amendment 4 (BL-2040, 2026-11-27): how a non-durable shared subscription is held

Decided by Claude under Stewart's delegation.

Decision 3.5 does not limit `shared` to durable sources, and a JMS `createSharedConsumer` is
non-durable, but decision 3 does not say how such a subscription is held. Until BL-2041 builds this
amendment, each such link is its own live subscription: every link gets every message and no capability
is echoed. Read for this: **Jakarta Messaging 3.1** section 8.3.2 (shared non-durable subscriptions): a
subscription is identified by its name and the client identifier if set; it exists only while a consumer
is active on it; it is deleted, with its undelivered messages, when its last consumer is closed; and an
additional consumer asking another topic or message selector while one is active is an exception.
Sections 8.3.3 and 8.3.4 allow a durable subscription and a shared non-durable one the same name, and
8.3.3 calls them completely separate.

1. **Which links.** A client receiver's **topic** source whose `capabilities` include `shared` and that
   asks no kept subscription: `durable` `none` (whatever its `expiry-policy`), or any `durable` with
   `expiry-policy` `link-detach`. A queue link is unchanged and echoes no capability, since a queue's
   consumers already compete. `global` without `shared` shares nothing.
2. **What holds it.** A bus named queue with the flags **auto-delete** only (not durable, not exclusive),
   carrying a subscription description (decision 3.2), bound to the topic filter, and consumed by every
   link through `ConsumeSubscriptionQueue`, not exclusively, with the 1000 unacknowledged of any queue
   link. So links of one connection or of several compete, each message goes to one of them, and what a
   link leaves unsettled or waiting when it ends goes back to the queue for the others, marked
   redelivered, as `released` and `modified` outcomes put a delivery back. The queue's bounds
   replace a live topic link's drop past 1000. Filters run as a message leaves the queue, one they
   refuse being acknowledged (decision 3.2). `Surl.MessageBus` needs no change.
3. **Name.** `surl-subscription-nondurable-` and the lowercase hex of the SHA-256 of decision 3.5's key:
   the link name up to the first `|`, after the `container-id` (empty under `global`) and a zero byte. No
   kept subscription's name, 64 hex digits after `surl-subscription-`, can equal it, so a non-durable
   attach never joins, replaces or deletes a durable subscription of the same link name. It keeps the
   `surl-subscription-` prefix, so its `/queue/` address is refused (decision 3.4), and it takes no
   direct send. The description records the policy `link-detach` whatever the client asked, so links
   differing only in the `durable` or `expiry-policy` they asked share one subscription.
4. **Other filters.** While a link consumes from it, an attach under the name with another address or
   other applied filters is refused with **`amqp:resource-locked`** (`subscription in use`), as section
   8.3.2 has it. A queue found under the name with another description and no consumer is replaced
   (decision 3.3).
5. **Ending.** The bus's auto-delete removes the queue, with its messages, when its last consumer ends:
   a `detach`, `closed` or not, the session's end, the connection's end or the container's own detach.
   The container asks for no delete then and records nothing for the session's end. One of several links
   ending leaves it to the others. An attach refused after the container declared the queue deletes it
   with `DeleteQueueIfDescribed(name, description, ifUnused: true)`, so nothing is left behind. When the
   bind or the consume answers `UnknownQueue` (the last other link ended between the container's calls),
   the container declares, binds and consumes once more; a second `UnknownQueue` refuses the attach with
   `amqp:not-found`. An attach with no source never finds a non-durable subscription: the lookup is for
   unsubscribing a durable one, and with no durable one of the name it is `amqp:not-found`.
6. **Who may.** Decision 3.7 unchanged: `sub` on the topic filter at every attach, a subscription found
   under the name judged on its own filter too, and no right on `$queue/...`. Amendment 2 governs a
   client's delete or purge of the queue by name. Its consumers count against the bus's subscription
   bound and the queue against its queue bound (`amqp:resource-limit-exceeded`).
7. **No-local** (Amendment 3, item 8) is not applied: it is left out of the echoed source and of the
   description, the queue excludes nobody and no link's own publishes are withheld. This ends Amendment 3
   item 1's treatment of a `shared` link with `durable` `none` or `link-detach` as a live subscription;
   the live topic link of its items 1 and 9 is now an unshared one only.
8. **The echo.** The container's source carries the client's address, no `durable` (so `none`),
   `expiry-policy` **`link-detach`**, no `timeout`, `distribution-mode` `copy`, the applied filters and
   the capabilities applied, `shared`, with `global` when asked. A refused attach has a null source as
   ever.
9. **Stand-in.** The queue is on the shared bus, so a message any protocol publishes is shared out the
   same way, and its changes are on the instance's event stream. It is never persisted. Reset and
   snapshot treat it as any queue that is not exclusive, so restoring a snapshot taken while links were
   attached, after they have gone, brings the queue back with no consumer: the next link under the name
   with the same description takes its messages, and it goes when that link ends.

### Alternatives considered (Amendment 4)

- **The bus's fan-out group** (`BusConnection.Subscribe(..., group:)`). A message waiting on a link
  that ends is lost, and one `released` cannot reach another link. Group names are one namespace with
  MQTT 5's shared subscriptions and NATS queue groups, so a matching name and filter would let another
  protocol's member take the messages. Two links asking different bus filters would silently form two
  groups instead of being refused. It has no advantage in link credit: neither it nor a queue consumer
  is chosen by credit.
- **The kept subscription's name.** A non-durable attach would replace, or join, a durable subscription
  of the same name, which sections 8.3.3 and 8.3.4 keep separate.
- **An exclusive queue.** Only one connection could consume it, and JMS shared consumers are commonly on
  several.
- **Deleting at a `closed` detach, as a kept subscription is.** A non-closing detach, a session's end
  and a lost connection would each need the container to delete; auto-delete covers them all.
- **The filters in the queue's name**, so differing links get separate subscriptions. Section 8.3.2
  makes that an error while a consumer is active.
- **Refusing at once on `UnknownQueue`.** A test closing one shared consumer while opening another would
  fail now and then; one more try removes that. An atomic declare, bind and consume on the bus would
  close the window completely, but is a bus operation for this one race.
- **Echoing the `expiry-policy` the client asked.** The terminus goes with its last link, so
  `link-detach` is the policy applied (decision 3.6), and Part 3 section 3.5.3 has the source say what
  is in force.
- **Leaving non-durable `shared` unserved and unechoed.** Part 3 allows it, but a JMS shared consumer
  would then receive duplicates, and root `CLAUDE.md` says nothing is left out because it is hard.

## Amendment 5 (BL-2047, 2026-11-27): who may get from or consume a subscription queue by name

Decided by Claude under Stewart's delegation.

Amendment 2 asks for `sub` on a subscription queue's filters before a delete or purge by name, but a
get or consume by name asked only for the `$queue/<name>` grant. A caller with `sub` on `$queue/#`
and none on a subscription's filter could so take its messages: AMQP 0-9-1 `basic.get`,
`basic.consume` with `no-ack`, `basic.reject` without requeue, or a STOMP `SUBSCRIBE` to
`/queue/surl-subscription-...`.

- `Surl.MessageBus`'s get and consume by name, on a queue carrying a subscription description, need
  **both** the `$queue/<name>` grant, as on any queue, **and** `sub` covering **every** filter the
  queue is bound to. Otherwise they are `AccessDenied` (AMQP 0-9-1 answers `403`), nothing is taken
  and no consumer is added. A `$queue` grant that names the queue exactly is no exception.
- A described queue bound to **no** filter is refused whenever any grant is configured, as in
  Amendment 2. With no grant, everyone may.
- The `$queue` grant is judged first, whether or not the queue exists. The filters are judged on the
  queue found, after `UnknownQueue` and `QueueLocked`, under the lock the message is taken under, and
  before any refusal that tells of the queue's consumers.
- `ConsumeSubscriptionQueue` (decision 3.7) is unchanged: `sub` on the topic filter and no `$queue`
  grant. A queue with no description is read as before. The test host's own reads (ADR-0164's browse)
  ask for no grant.
- The bindings are judged when the call is made. A consumer already added keeps receiving. Until
  BL-2164 builds Amendment 13, the binding swap Amendment 2 names also opens a get and a consume;
  Amendment 13 keeps other clients' bindings off a described queue. Amendment 8 says what a test host's
  restore that changes the queue's description does to its consumers.

### Alternatives considered (Amendment 5)

- **Letting an explicit `$queue/<name>` grant allow it.** A grant's filter may be a wildcard
  (`$queue/#`) written for ordinary queues, and telling an exact grant from a wildcard one is a second
  rule for a narrow gain. An account that should read a subscription is given `sub` on its filter,
  which says what it may see; secure by default.
- **Asking only for `sub` on the filters, without the `$queue` grant.** That would widen who may take a
  queue's messages by name; the subscriber already has `ConsumeSubscriptionQueue`.
- **Refusing every get and consume by name of a described queue.** A test reading a kept subscription
  from AMQP 0-9-1 or STOMP is a real use of the stand-in.

## Amendment 6 (BL-2012, 2026-11-27): a subscription queue takes no direct send

Decided by Claude under Stewart's delegation, while working BL-1992.

Decision 3.7 admits a subscriber on `sub` on its topic filter alone. A direct send is judged by no
right on that filter, and binding a queue to an AMQP 0-9-1 exchange other than `amq.topic` asks for no
grant, so a subscriber could bind its queue to such an exchange and be handed direct sends that its
right does not cover.

- A queue carrying a subscription description takes no direct send from a client, with or without
  `--topic-access` grants: `Surl.MessageBus`'s `PublishToQueue` and a batch's `ToQueue` entry answer
  `UnknownQueue`, as for a queue that does not exist, even for a message already expired. Nothing is
  queued and the queue's out-of-space fault is not asked for. `MessageTooLarge` and the `AccessDenied`
  of `pub` on `$queue/<name>` are judged first, as for any queue. Decision 3.2's queue so takes what
  its bindings copy in, and Amendment 4's "takes no direct send" is this rule.
- A batch holding such an entry publishes nothing (decision 1.6, whose list of refusals gains this
  one).
- What a client sees follows from the protocol it sends with:
  - **AMQP 0-9-1**, through any exchange but `amq.topic` (the default exchange, and direct, fanout,
    headers and declared topic exchanges): the queue is not routed to. Other queues the publish chose
    still take it. When none counts as routed, the message is returned with `312 NO_ROUTE` if
    `mandatory` or `immediate` is set, and otherwise dropped and noted in the exchange log.
  - **STOMP** `SEND` to `/queue/<name>`: ERROR `message:Resource limit exceeded`, then close, its
    answer to `UnknownQueue` (ADR-0100 decision 3.6).
  - **AMQP 1.0**: decision 3.4 already refuses the attach to a `surl-subscription-` address with
    `amqp:not-found`. For a described queue under another name, which no Surl server declares, a
    transfer would be `rejected` with `amqp:not-found`, and a commit with `amqp:transaction:rollback`.
- **Seeding is unchanged.** The test host's `SeedEnqueue` (`Surl.Api`'s `Messages.EnqueueAsync` and
  the control endpoint use it) still puts a message into a subscription queue, whatever its topic.
- Amendment 3 item 2's "Every other publish reaches it" is of topic publishes and the seed: a direct
  send from another protocol does not reach a subscription queue.
- A topic publish still reaches the queue through whatever it is bound to (Amendment 3's excluded
  publisher apart). This rule does not keep other clients' bindings off a described queue; Amendment 13
  does.

### Alternatives considered (Amendment 6)

- **Checking each message's topic against the subscription's filter at consume time.** A direct
  send's topic is the sender's own label, which no topic grant judged: AMQP 0-9-1 takes it from the
  routing key, which through a fanout or headers exchange can be any text, so a message could pass the
  check without the right the check stands for. It would also run on every message taken, and a sender
  would be answered as if a message the subscriber never receives had been taken.

## Amendment 7 (BL-2048, 2026-11-28): a queue's messages go only to links that can send them

Decided by Claude under Stewart's delegation.

A queue link consumes with 1000 unacknowledged (`MaxWaitingDeliveries`), and the bus chooses among a
queue's consumers by that room and their predicates alone (`NamedQueue.NextConsumerWithRoomFor`). So a
link with no credit takes its round-robin share, which waits on it until it grants credit or ends. A
temporary MSTest test in `Surl.Extended.Protocol.Amqp1.UnitTests`, run on 2026-11-28 and not kept,
showed it, each case on one connection with two links on one queue:

- With link 1 granted credit 10, link 0 granted none and four messages then published, link 1 was sent
  `two` and `four` and link 0 nothing, on a `/queue/` address, on a shared kept subscription and on a
  non-durable shared one.
- With four messages queued before either `/queue/` link attached, link 1, granted credit 10, was sent
  nothing: the queue counted two consumers and no ready message, and all four were ready again once the
  connection ended.
- A link whose credit went back to 0, withdrawn by a `flow` or used up by a drain, still took `one` and
  `three`.

Part 2 section 2.6.7 (link flow control) limits what a sender may send on one link by that link's
credit, and has `drain` use the credit up or give it back. Which of several links a queue's message goes
to is the node's choice, and this is Surl's. BL-2071 builds the bus part and BL-2072 the container part;
until both are done the code behaves as the test showed.

1. **The rule.** A message of a queue or subscription queue never waits on a link that cannot send it.
   A link can send when it has link credit, its session's remote `incoming-window` is above 0 and it
   holds fewer than 1000 unsettled deliveries. A message no consumer can take stays **ready** in the
   queue. Among the consumers that can, those of other protocols with room included, round robin runs as
   before among those whose predicate accepts the message (decision 2.4). It is one rule for every link
   that consumes a bus queue: `/queue/` and dynamic nodes, and kept subscriptions, shared or not, and
   non-durable shared ones, even while a queue has one consumer. A live topic link is unchanged: it has
   its own copy, nothing competes for it, and up to 1000 wait on it (ADR-0107 decision 5).
2. **What `Surl.MessageBus` adds (BL-2071): a consumer's delivery credit.**
   - `BusQueueConsumer.SetDeliveryCredit(uint)` sets the most deliveries the bus holds for the consumer
     that it has not yet claimed. A consumer never given a credit behaves exactly as before.
   - The bus assigns a message to such a consumer only while it has room as before **and** holds fewer
     than its credit, and calls its callback as before, which tells the caller only that a delivery is
     held. A held delivery counts as unacknowledged, is not marked handed out, publishes no `Delivered`
     change and cannot yet be acknowledged or rejected (`UnknownDeliveryTag`).
   - `BusQueueConsumer.TryClaimDelivery` takes the held delivery assigned first: it lowers the credit by
     one, marks the message handed out, publishes `Delivered`, and answers `false` when none is held.
     From then on the delivery is settled as any other.
   - Lowering the credit below the number held puts those assigned last back at their places, with no
     change published, and dispatches the queue again. A held delivery that goes back, for that or
     because the consumer ends or recovers, keeps the redelivered mark it had before it was assigned,
     and one persisted or snapshotted is saved with that mark.
   - `PublishToQueue(..., onlyWhenConsumed: true)` and `PublishToConsumedQueues` count a consumer only
     when it could be assigned the message, so one with no credit left is not ready.
3. **What the container does (BL-2072).**
   - Each queue and subscription-queue consumer is given credit 0 before it starts. Whenever the link's
     credit, its session's window or its count of unsettled deliveries changes, its consumer is given
     the link's credit, or 0 while the window is 0 or the link holds 1000 unsettled. (The bus's
     `maxUnacknowledged` does not cover the last: a delivery the client has stated an outcome for but
     not settled has left the bus and still counts on the link.)
   - A delivery is claimed only as the container starts writing it, so a queue delivery no longer waits
     in `Amqp1Link.Waiting`, which serves live topic links only. The one partly written when the window
     closes has been claimed and is finished as the window opens.
   - On a subscription queue the filters run on the claimed delivery (decision 3.2). One they refuse, or
     the client cannot name, is acknowledged, uses no link credit, and the consumer is given the link's
     credit again. Such a message so stays in the queue until a link able to send reaches it.
   - **Drain.** Setting the credit assigns, under the bus's lock, what the queue has ready for the link
     up to that credit, and the container claims and sends until none is held, so a drain cannot answer
     ahead of a delivery still on its way from another thread. It then gives back what credit is left and
     sets the consumer's to 0. As today, a drain while the link cannot send gives the credit back; the
     messages stay ready.
   - The `available` field of the container's `flow` for such a link is the queue's ready message count
     (`InspectQueue`), a hint that counts messages the link's filters would refuse.
4. **What does not change.** Settlement and outcomes, and `released`, `modified` and a rollback returning
   a sent delivery marked redelivered. Transactional acquisition (decision 1.5) takes a delivery as it is
   sent, which is the claim: a held one is in no transaction. A queue source is answered
   `distribution-mode` `move` whatever was asked, so no link browses. AMQP 0-9-1 and STOMP set no
   credit, so a queue only they consume behaves as before. Exclusive consumes, `ifUnused`, auto-delete
   and consumer counts count a link with no credit as a consumer.
5. **What other callers now see** on a queue an AMQP 1.0 link consumes without being able to send: the
   messages are ready, so `basic.get` takes them, `queue.purge` removes them, a declare's message count
   includes them and they expire as any ready message does; `basic.publish` `immediate` (ADR-0112
   decision 6) no longer counts that link as able to take a message. A client that grants credit and
   stops reading its socket still holds at most that credit's worth.
6. **This amends** decision 2.4 (round robin is among the consumers that accept the message **and** can
   take it), decision 3.2 (when a refused message is acknowledged), Amendment 4 item 2 (what has not been
   sent waits in the queue, not on a link, and is not marked redelivered when a link ends) and ADR-0107
   decision 5's "From a queue" bullet with its BL-1990 note (no delivery waits for credit on a queue
   link). ADR-0107 points here once BL-2072 edits it.
7. **Stand-in.** A test with two consumers of one queue gets every message on the one that is receiving,
   as it would from a broker. What nobody can take stays visible on the shared bus, where a test can
   browse it or another protocol take it; `Delivered` on the event stream means claimed for sending.
   Nothing new is random: the same frames in the same order give the same assignment, and a backlog goes
   first to the link that grants credit first. No new option or fault.

### Alternatives considered (Amendment 7)

- **Leaving messages to wait on a link with no credit.** The sender has broken no rule of Part 2, but a
  second consumer waits for ever for a message the queue was given, which a test cannot tell from a lost
  one.
- **The link rejecting with requeue what it cannot send.** The bus still sees room on that link and may
  hand the message straight back, it comes back marked redelivered though never sent, and `Delivered` is
  published for each round.
- **A credit the bus counts down as it hands deliveries over, with no claim.** Credit withdrawn, or a
  window closed, after the hand-over leaves the message on the link; and a drain can answer before the
  delivering thread has brought the message, telling the client the queue was empty.
- **The link pulling one message when it can send, as a get does.** Which link got a message would depend
  on which connection's sender ran first, one link could empty the queue before the next was asked, and
  the bus could not tell whether a consumer is ready for `immediate`.
- **Setting `maxUnacknowledged` from the link credit.** It bounds unsettled deliveries, which credit does
  not: one already sent and unsettled would use up room a new credit grants, and the race of the
  hand-over stays.
- **A predicate that refuses while the link has no credit.** A predicate must be pure, the bus is not
  told when its answer changes, so nothing is dispatched again, and it cannot count down within one
  dispatch.
- **Link credit alone, ignoring the session window.** A link with credit in a session whose window is 0
  would keep messages from the other links in the same way.
- **The rule only while a queue has several consumers.** Another consumer, or a `basic.get`, can come at
  any time, and a second path would hold messages out of its reach until then.

## Amendment 8 (BL-2051, 2026-11-28): a restore that changes a queue's description ends its consumers

Decided by Claude under Stewart's delegation.

Amendment 5 judges a get or consume by name when the call is made. A test host's `Restore` keeps a queue
that has consumers and gives it the snapshot's description and bindings, so a consumer let onto a queue
with no description, on its `$queue/<name>` grant alone, was handed the messages of the subscription
queue restored over it, though its `sub` on that subscription's filters was never asked.

- When a restore gives a live queue a subscription description other than the one it has (one where it
  had none, none where it had one, or other text), every consumer and get holder of the queue ends
  before the snapshot's messages go in. The bus hands a consumer so ended nothing more (a server may
  still write what it was handed before), it cannot be started, claim or settle anything, and it no
  longer counts against its connection's subscription bound. What it held is already dropped, as any
  restore drops unacknowledged deliveries. The restored messages stay ready for a caller judged on the
  restored queue.
- The queue stays, an auto-delete one included, with no consumer, as the snapshot holds it
  (Amendment 4, item 9). A non-durable shared link that was consuming it therefore no longer takes the
  queue with it when it ends: an exception to Amendment 4, item 5. The next attach under the name
  resumes or replaces the queue (Amendment 4, item 4).
- Amendment 9 says what a restore does with the flags and owner of the live queue, and ends consumers
  for changed flags too.
- The bus tells nobody, and no server tells its client: unlike an AMQP 0-9-1 `queue.delete`, which the
  broker announces with `basic.cancel` (ADR-0112 decision 5), a restore sends none.
- A restore that leaves the description and the flags (Amendment 9) as they were keeps the queue's
  consumers, which are handed the restored messages as before. A reset changes no queue's description
  or flags, so it ends no consumer.
- Descriptions are compared ordinally. A restore that changes only the bindings under the same
  description ends nobody. Amendment 13 keeps a client's bind and unbind off a described queue, not a
  restore's bindings.

### Alternatives considered (Amendment 8)

- **Judging each consumer again on the restored filters.** A consumer made by
  `ConsumeSubscriptionQueue` and one made by `Consume` are admitted by different rules, so the bus
  would have to keep how each was let in, to spare consumers in a case only a test's restore reaches.
  A queue that has become another subscription, or none, is not the one they asked for.
- **Ending them only when the queue gains a description.** A subscription consumer, admitted with no
  `$queue` grant, would then be handed an ordinary queue's messages, or another subscription's.
- **Keeping the consumers and offering them nothing.** They would count as consumers, holding off an
  `ifUnused` delete and an auto-delete queue's end, while never receiving.
- **Refusing the restore.** A reset or restore between tests must not fail because a client is still
  attached (ADR-0124).

## Amendment 9 (BL-2095, 2026-11-28): a restored queue has the snapshot's flags and no owner

Decided by Claude under Stewart's delegation.

A restore reused a live queue of a snapshot queue's name and kept its owning connection and flags. A
snapshot holds no exclusive queue, so a connection that declared the name exclusive before a restore
kept the restored queue locked to itself (`QueueLocked`; an AMQP 1.0 subscriber
`amqp:resource-locked`), and its end deleted the queue with the restored messages. A live auto-delete
queue likewise stayed auto-delete over a snapshot's durable one.

- A queue the snapshot holds takes the snapshot's flags and belongs to no connection, whatever live
  queue held its name. The former owner is then a caller like any other, and its end leaves the queue
  and its messages. Declaring it with the snapshot's flags is not refused for its flags; with former
  ones that differ from them it is `QueueFlagsDiffer`.
- When the live queue's flags differ from the snapshot's, its consumers and get holders end as
  Amendment 8 ends them for a changed description: nothing more is handed to them, nobody is told, an
  auto-delete queue stays, and Amendment 4 item 5's exception covers this too. Only an exclusive queue
  has an owner, so an owned live queue always differs.
- The live queue itself is kept and changed, so its delivery tags keep rising and a stale get tag
  settles no later delivery. Ending its consumers and changing its flags publish no `Deleted` change.
- A restore that leaves the flags and description as they were keeps the consumers, even if it changes
  the bindings or the excluded publisher.
- A queue the snapshot does not hold keeps its flags and owner, as on a reset, which changes neither.

### Alternatives considered (Amendment 9)

- **Replacing the queue object.** The new one would have to be given the old one's delivery tag count,
  or a stale get tag could settle a new delivery; changing the one object needs no copy.
- **Ending consumers only on an owned queue.** A queue with other flags is another queue, as a
  redeclare's `QueueFlagsDiffer` treats it, and a consumer of a durable queue restored as auto-delete,
  if kept, would delete it and its messages when it ended.
- **Keeping the owner's consumers.** They were let onto a queue only their connection could consume,
  and would go on taking the messages of one every caller shares.
- **Refusing the restore.** A reset or restore between tests must not fail because a client is still
  attached (ADR-0124).

## Amendment 10 (BL-2114, 2026-11-28): a rollback leaves a delivery retired outside the transaction as it is

Decided by Claude under Stewart's delegation.

AMQP 1.0 Part 4 section 4.4.4 says of an outcome the controller sends, before discharge, for a delivery
acquired in a transaction that it "MUST be associated with the same transaction", and states no rule
for a controller that sends one outside it. Decision 1.5 accepts such an outcome as retiring the
delivery outside the transaction. Amendment 1 says both that a rollback returns every acquired delivery
still unsettled on its link and that one settled outside the transaction stays retired, and under
`rcv-settle-mode` `first` a `disposition` that states an outcome without settling is both unsettled and
retired. A `modified` with `undeliverable-here` stated so leaves the delivery unacknowledged on the
bus, so the rollback requeued it and the bus could assign it to the same link again, against Part 3
section 3.4.5: "If the undeliverable-here is set, then any messages released MUST NOT be redelivered to
the modifying link endpoint." The test
`Amqp1ContainerConnectionTests.ServeAsync_RollBackOfAcquiredDeliveryModifiedUndeliverableHereOutsideTheTransaction_IsNotSentToTheLinkAgain`
failed that way before BL-2114's fix.

1. **The rule.** A rollback leaves as it is a delivery acquired in the transaction whose outcome has
   been applied: one stated outside any transaction, or one another transaction's commit applied. Of
   the acquired deliveries still unsettled, only those with no outcome applied leave the unsettled set
   and, from a queue, go back to it.
2. **`undeliverable-here`.** Such a delivery stays unacknowledged on the bus, exactly as outside any
   transaction, and its message goes back to the queue, marked redelivered, when the link ends. One the
   client left unsettled under `rcv-settle-mode` `first` also stays unsettled on its link through the
   rollback: the client may settle it, and it counts toward the link's 1000 unsettled until then. One
   the client settled, or one under `second`, left the unsettled set when the outcome was stated.
3. **The other outcomes.** `accepted`, `rejected`, `released` and `modified` without
   `undeliverable-here` have already acted on the bus. One the client left unsettled under `first` now
   also stays in the link's unsettled set until the client settles it, where before this amendment the
   rollback removed it.
4. **A commit applies a held outcome only to a delivery with no outcome applied,** as a later
   `disposition` outside a transaction does. So no later transaction acknowledges, drops or requeues a
   delivery already modified `undeliverable-here`. Under `rcv-settle-mode` `second` the commit still
   settles a delivery left unsettled.
5. **What does not change.** An outcome held in the rolled back transaction is forgotten,
   `undeliverable-here` included, so that message may be sent to the same link again.
6. **This amends** decision 1.5, decision 6's applying of held outcomes, and Amendment 1's third and
   last bullets.
7. **Stand-in.** A test that refuses a message for one consumer, outside the transaction, does not see
   it come back to that consumer when the transaction rolls back. No new option or fault.

### Alternatives considered (Amendment 10)

- **Skipping only `undeliverable-here` and removing the others as before.** Two rules for one thing:
  whether a delivery retired outside the transaction stayed unsettled would depend on its outcome.
- **Removing the `undeliverable-here` delivery from the unsettled set without requeueing it.** The bus
  would hold a delivery the link no longer counts toward its 1000 unsettled, and the client's settle
  would name nothing.
- **Refusing a non-transactional outcome for an acquired delivery.** Decision 1.5 already lets the
  link retire it outside the transaction, and a test may rely on that.

## Amendment 11 (BL-2127, 2026-11-28): a rollback leaves a delivery whose outcome another transaction holds

Decided by Claude under Stewart's delegation.

A client may acquire a delivery in one transaction and state its outcome in a second. That breaks
AMQP 1.0: Part 4 section 4.4.2 says the delivery must not be associated with a different undischarged
transaction than the outcome, and 4.4.4 that the outcome must be in the acquiring transaction. The
container accepts it all the same. When the client had left the delivery unsettled, the first
transaction's rollback requeued it although the second held its outcome, so the second's commit
changed nothing and a held `modified` with `undeliverable-here` did not keep the message from the
link, against decision 1.5 ("neither redelivered nor dropped until the transaction is discharged").
`Amqp1ContainerConnectionTests.ServeAsync_CommitAfterRollBackOfTheAcquiringTransaction_AppliesTheOutcomeAnotherTransactionHeld`
and `ServeAsync_RollBackOfAcquiredDeliveryWhoseUndeliverableHereAnotherTransactionHolds_IsNotSentToTheLinkAgain`
failed that way before BL-2127's fix. A delivery the client had settled was already left alone.

1. **The rule.** The first transaction's rollback does nothing with such a delivery: it stays with its
   link, unsettled if the client left it so, is not returned to its queue, and its outcome stays held
   in the second transaction. This holds whatever the held state is, one with no outcome included.
2. **The second transaction's discharge decides.** A commit applies the held outcome as it applies any
   other (Amendment 10 item 4). A rollback forgets it, as any held outcome: the delivery is then
   unsettled on its link (again, if the client had settled it) and acquired in no transaction, so the
   client may retire it, and otherwise a queue delivery goes back to its queue, marked redelivered,
   when the link ends.
3. **Both rolled back at once** (one coordinator link ending) follows the order the container rolls
   them back in: the delivery goes back to its queue if the second goes first, and stays with its link
   if the acquiring one does.
4. **This amends** decision 1.5, decision 6, Amendment 1's third bullet and Amendment 10 item 1: of the
   acquired deliveries still unsettled, only those with no outcome applied **and none held by another
   open transaction** leave the unsettled set.
5. **Stand-in.** What a test stated in a transaction it commits happens, whatever another transaction
   does first. No new option or fault.

### Alternatives considered (Amendment 11)

- **Refusing the second transaction's `disposition`,** as sections 4.4.2 and 4.4.4 would justify.
  Decision 1.5 and Amendment 1 would need a new refusal, and a test client that works against the
  container today would stop working, for no gain to the delivery's safety once the rule above holds.
- **Moving the acquisition to the second transaction,** so that its rollback requeues the delivery.
  The second would count an acquired delivery it never acquired against `MaxAcquiredDeliveries`, and
  a rollback would then do more than forget the outcomes stated in it.

## Amendment 12 (BL-2135, 2026-11-28): a rollback keeps a link within its 1000 unsettled

Decided by Claude under Stewart's delegation, pointing at
[ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) (every store a peer can fill is bounded).

A transactional `disposition` that settles frees room under the link's 1000 unsettled, and a rollback
put every such delivery back. A live topic link has no bus consumer whose 1000 unacknowledged would
stop it, so a client could take 1000, settle them in a transaction, repeat up to `MaxHeldOutcomes`
(100000) and discharge with `fail` true: the link then held 100000 unsettled until it ended, which the
client, having settled them, never names again. A queue link could pass 1000 the same way by first
stating outcomes outside the transaction without settling, which frees the bus's room.
`Amqp1ContainerConnectionTests.ServeAsync_RoundsOfSettledRetirementAndRollBackOnALiveTopicLink_LeaveNoMoreThanMaxWaitingDeliveriesUnsettled`
left 3000 unsettled before BL-2135's fix.

1. **The bound.** After a rollback, as at any other time, a sending link holds **at most 1000**
   deliveries unsettled (`MaxWaitingDeliveries`, ADR-0107 decision 7). A connection so keeps no more
   unsettled deliveries after rollbacks than its links may hold without any transaction.
2. **Which stay.** A rollback first does what Amendments 10 and 11 say. Then, while a link holds more
   than 1000, the deliveries the rollback put back on it because the client had settled them are
   **forgotten**, the earliest stated first: each stays settled, and a later `disposition` naming it
   changes nothing. A delivery the client never settled is never forgotten.
3. **A forgotten queue delivery** with no outcome applied goes back to its queue, marked redelivered,
   at once: the transaction did not retire it and the client no longer holds it. One with an outcome
   applied keeps what that outcome did, so one modified `undeliverable-here` stays unacknowledged on
   the bus until the link ends. A live topic delivery has nothing to return.
4. **This amends** decision 6, Amendment 1's second and third bullets and Amendment 11 item 2: a
   settled delivery is unsettled again after a rollback only as far as its link's bound takes it.
5. **Stand-in.** A test that settles up to 1000 deliveries of a link in a transaction and rolls it back
   finds them unsettled again, as before. Past that, which ones remain is the same every run. A link
   left holding 1000 is sent nothing more until the client settles one. No new option or fault.

### Alternatives considered (Amendment 12)

- **Counting a delivery settled in a transaction toward the 1000 until the discharge.** One transaction
  could then take no more than 1000 messages from a live topic link, and later ones would be dropped
  past 1000 waiting, where today a test can consume many more and commit them.
- **Putting back no settled delivery.** Amendment 1 lets a client retire one again after the rollback,
  and a test may rely on that.
- **A separate, connection-wide bound.** A second number for what the link's bound already covers.
- **Refusing the settling `disposition`, or detaching the link.** Either ends work the transaction can
  still commit.

## Amendment 13 (BL-2163, 2026-11-28): a subscription queue takes one filter and no unbind

Decided by Claude under Stewart's delegation, pointing at
[ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) (secure by default).

`Surl.MessageBus`'s `BindQueue` asks only for `sub` on the filter being bound, and `UnbindQueue` asks
for no grant. So an account with `sub` on a filter of its own can bind it to another subscriber's
queue, whose messages the subscriber then receives, and any client can unbind the subscriber's filter,
after which the queue takes nothing through it until it is bound again. This amendment is the rule
against both, which Amendments 2, 5, 6 and 8 point to. BL-2164 builds the bus part below and BL-2165
the container's redeclare. Until BL-2164 is done a client can still bind and unbind as just described.

1. **One filter.** On a queue carrying a subscription description that has a filter, binding a filter it
   already has succeeds and changes nothing, and binding any other is `AccessDenied`.
2. **Its declarer binds it first.** On a described queue with no filter, a bind is taken only from a
   connection that has declared or redeclared that queue naming its description; from any other it is
   `AccessDenied`. A declare naming no description does not count. Every connection that so declared
   counts, not only the last, so two shared links declaring at once can both bind. A declaration counts
   only for the queue it was made of, while that queue carries the description named: one deleted and
   made again under the name, or given another description by a restore, does not keep it. Nothing of it
   is persisted or snapshotted, so a described queue loaded or restored with no filter is bound after a
   new declare. The AMQP 1.0 container declares and binds on one connection, so its attaches go on as
   before. When its bind is refused `AccessDenied`, as when the queue was made again between its declare
   and its bind, it declares once more and binds once more (BL-2165). A queue now carrying its own
   description is so bound and consumed. One carrying another refuses the attach with
   `amqp:resource-locked` and stays. A second refused bind refuses the attach with
   `amqp:unauthorized-access`. A non-durable queue is still deleted as Amendment 4, item 5 says.
3. **No unbind.** Every `UnbindQueue` on a described queue is `AccessDenied`, whoever calls, the declarer
   included, and whether or not the queue has the filter named. A subscription's filter goes with its
   queue, or with a test host's restore (item 6).
4. **What a client sees.** AMQP 0-9-1's `queue.unbind` of a described queue from `amq.topic`, and its
   `queue.bind` there of any filter the queue does not have, are answered `403` (`ACCESS_REFUSED`), the
   channel closing. A binding key with no canonical form still reaches no bus call and is answered as
   before, as is a bind or unbind on any other exchange, which is that broker's own; Amendment 6 keeps
   what it routes out of the queue. STOMP has no bind.
5. **Order.** `InvalidFilter`, the `AccessDenied` of a bind's missing `sub`, `UnknownQueue` and
   `QueueLocked` come first, as for any queue. Items 1 to 3 are then judged on the queue found, under the
   lock the bindings change under, with or without `--topic-access` grants. A refused call changes
   nothing.
6. **What does not change.** A queue with no description binds and unbinds as before. Loading the queue
   files and a test host's restore set bindings directly, so either can give a described queue several
   filters or none. `ConsumeSubscriptionQueue` still takes only a queue bound to exactly its filter
   (decision 3.7), and a delete or purge by name is Amendment 2's. A described queue loaded with another
   filter than its subscription's cannot be mended by a bind or an unbind: it goes with a delete, or
   with an attach whose description differs while no link consumes it (decision 3.3).
7. **This amends** decision 3.2's binding, and ends the binding swap Amendments 2 and 5 name.
8. **Stand-in.** No other client's bind or unbind changes what a test's subscription takes; the test
   host's own seed (Amendment 6) and restore (item 6) still can. The bus keeps the description
   opaque, so it does not check that the first filter bound is the one described: the AMQP 1.0 container,
   which writes the description from the filter, binds that filter, and a test host that declares a
   described queue chooses its filter itself. No new option or fault.

### Alternatives considered (Amendment 13)

- **Asking for a grant on an unbind, `sub` on the queue's filters.** An account with `sub` on both its
  own filter and the subscription's could still swap them, and with no grants anyone could.
- **Letting any connection bind the first filter.** Another client could bind between the container's
  declare and its bind, and the subscriber's own bind would then be the refused one.
- **Keeping only the last declaring connection.** Of two shared links declaring at once, the first's bind
  would be refused although both name the same subscription.
- **Counting the declaring account instead of the connection.** Every anonymous client would be one
  declarer, and an account is not what named the description.
- **Binding the filter in the declare.** It closes the window with no record of declarers, but needs a
  further declare operation on the bus for the one caller that has this need.
- **Dropping at delivery what the subscription's filter does not match.** The bus would have to be told
  the filter apart from the opaque description, other filters' messages would still use the queue's
  bounds, and an unbind would still starve the subscriber.
- **Refusing a second bind of the filter the queue has.** The container binds again at every resume.

## Amendment 14 (BL-2110, 2026-11-28): a restore may leave the bus past its most queues

Decided by Claude under Stewart's delegation.

A restore keeps every live queue the snapshot does not hold that is exclusive to a connection or has a
consumer or get holder, and puts back every queue the snapshot holds without counting them against the
bus's `MaxQueues` (ADR-0100 decision 3.6). A bus full of live queues, restored to a snapshot of other
queues, so holds both.

1. **A restore may pass `MaxQueues`.** The bus then holds the snapshot's queues and the live queues
   kept, so it is past the bound by no more than the number kept. It refuses nothing, drops no snapshot
   queue and removes no kept queue.
2. **While at or past the bound, no new queue is declared.** A declare of a name the bus does not hold is
   `TooManyQueues`. Every operation on a queue it holds, a redeclare included, goes on as ever. Once
   deletes, ended connections, ended auto-delete queues or a later restore or reset bring the count below
   `MaxQueues`, declares succeed again.
3. **Only a test host's restore passes it.** No client's call makes a queue at or past the bound, so no
   peer can pass it (ADR-0006). A snapshot taken while past it holds every queue then not exclusive to a
   connection, and is restored whole, even when those alone number more than `MaxQueues`. So a host that
   restores one snapshot after another while clients keep consuming the queues restored before can leave
   more kept queues each time; no fixed multiple of `MaxQueues` bounds that.
4. **A reset adds no queue.** The declared queues it puts back are never deleted, so the bus already holds
   them; a reset after such a restore keeps the live queues and may leave the bus past the bound.
5. **The other queue bounds hold.** A restore leaves no kept queue a message the snapshot does not hold,
   so `MaxMessagesPerQueue` and `MaxQueuedBytes` hold as they did when the snapshot was taken. A bus on
   disk refuses restore (ADR-0124 decision 3), so a load, which enforces `MaxQueues`, never reads a
   queue index a restore left past it.
6. **This amends** ADR-0100 decision 3.6's `MaxQueues` bound, for a restore only.
7. **Stand-in.** A reset or restore between tests succeeds whatever clients are still attached
   (ADR-0124). No new option or fault.

### Alternatives considered (Amendment 14)

- **Refusing the restore.** A reset or restore between tests must not fail because a client is still
  attached (ADR-0124), and whether it did would depend on what clients had left open.
- **Removing kept queues until the snapshot fits.** It would delete a live client's queue under it,
  which neither a reset nor a restore otherwise does, and need a rule choosing which.
- **Leaving out snapshot queues that do not fit.** A restore would silently not be the snapshot a test
  asked for.
- **Counting kept queues against a second, separate bound.** It only moves the question to that bound.

## Amendment 15 (BL-2298, 2026-12-02): a subscription queue made again between the bind and the consume

Decided by Claude under Stewart's delegation.

Amendment 13 item 2 has the container declare and bind once more when its bind is refused. The consume that
follows takes only a queue bound to exactly its filter (decision 3.7), so a queue deleted and made again
between the bind and the consume, with the same description and no filter yet because another connection
declared it and has not bound it, was refused `AccessDenied`, and so `amqp:unauthorized-access`. For a
non-durable shared subscription the refusal then deleted that other connection's just-declared queue.

1. **One more bind and consume.** A consume refused `AccessDenied` is followed by the same step as a
   refused bind (declare and bind, as Amendment 13 item 2 says) and one more consume. A queue now carrying
   the subscription's description and no filter is bound and consumed.
2. **Bounded.** One retry per attach. A second refused consume is the attach's outcome, as before.
3. **Another filter still refuses.** A queue bound to a filter other than the subscription's refuses the
   retried bind `AccessDenied`, so the attach is `amqp:unauthorized-access` and the queue is left as
   Amendment 4 item 5 says (a non-durable one is deleted while no link consumes it).

Alternatives considered: looping until the consume succeeds (unbounded under a peer that keeps remaking the
queue), and refusing with `amqp:resource-locked` (the queue carries this subscription's own description, so
nothing else holds it).

## Amendment 16 (BL-2299, 2026-12-02): a subscription bind asks for the description

Decided by Claude under Stewart's delegation.

A queue with no description takes any filter from `BindQueue` (Amendment 13 restricts only a described queue).
A subscription queue replaced between the container's declare and its bind by a queue with no description was
therefore bound to the subscription's filter, and the consume then refused it `QueueDescriptionDiffers`
(`amqp:resource-locked`) while it stayed bound: its owner, judged for no `sub` on that filter, received what
was published on it.

1. **`BusConnection.BindSubscriptionQueue(queueName, filter, subscriptionDescription)`.** It binds as
   `BindQueue` does, but answers `QueueDescriptionDiffers` and binds nothing unless the queue carries exactly that
   description now, judged under the lock the bindings change under, after `UnknownQueue` and `QueueLocked`.
2. **The container uses it** for both its bind and its one retried bind. A queue with another description or none
   is `amqp:resource-locked` and stays, unbound.
3. **A client's `BindQueue` is unchanged.**

Alternative considered: checking the description in the container before calling `BindQueue` (a race: the queue
can be replaced between the check and the bind).