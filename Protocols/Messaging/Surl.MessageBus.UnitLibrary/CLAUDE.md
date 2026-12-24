# Surl.MessageBus.UnitLibrary

The message bus the messaging servers of one `surl` process share (ADR-0100 decision 3):
MQTT 3.1.1 today, and the extended Mqtt5, Amqp0, Amqp1, Kafka, Nats, Stomp and Redis pub/sub
servers as their tasks move onto it. One `MessageBus` is composed per process and handed to
every server of the job; never a static, never a second instance.

What it holds now (BL-629):

- **One topic space.** Topics and filters are canonical, MQTT's names (`CanonicalTopicName`,
  ADR-0100 decision 3.2): levels at `/`, `+` one level, `#` zero or more levels at any level,
  and a wildcard first level never matches a `$` topic. Each server maps its own names onto
  them before calling the bus, and the bus's topics back onto its own names before sending.
- **Name mappings (BL-630).** One static class per protocol, so no broker maps names its own
  way: `MqttTopicNames` (identity, and `$share/<group>/<filter>`), `NatsSubjectNames`
  (`.`, `*`, and a last `>` as `+/#`, one or more levels), `AmqpTopicExchangeNames`
  (`.`, `*`, `#`; keys at most 255 bytes), `KafkaTopicNames` (`[A-Za-z0-9._-]{1,249}`,
  partition 0 only), and `Amqp1AddressNames` and `StompDestinationNames`
  (`/topic/<t>` and `/queue/<q>` as a `BusDestination`). Each returns a
  `TopicNameMapping` or `BusDestinationMapping` whose `TopicNameMappingOutcome` is the typed
  refusal: `InvalidName` inbound, `Unreachable` outbound (a canonical topic the protocol
  cannot name - the server sends nothing), `UnknownDestination`, `UnknownPartition`.
- **Live fan-out.** `MessageBus.Connect` gives a server connection a `BusConnection`;
  `BusConnection.Subscribe` makes a `BusSubscription` whose callback receives every later
  matching `BusMessage`, in publish order, once per subscription, and one member of each
  matching fan-out group round robin. Delivery is serialised and runs outside the bus's lock,
  so a callback may publish or subscribe; it must not block. For MQTT 5 (BL-498):
  `BusConnection.Publish` publishes for the connection's account, marked as its own, and a
  subscription made with `noLocal` is not handed such a message; `BusConnection.AfterMessageDelivered`
  is called once a live message has been handed to all of that connection's subscriptions it
  reached, so a server can send overlapping matches once. BL-721 adds these to ADR-0100.
- **Publishing connections (BL-2117, ADR-0100 decision 3.11).** `MessageBus.PublishingConnections`
  holds the client connections being served that may publish, oldest first: a server calls `Join` for
  each connection and disposes the `PublishingConnectionProgress` when it ends. The server wraps each
  read from its client, and a delay fault's hold, in `CountAsCaughtUpWhileAsync`: caught up while the
  task is not complete, handling once it returns. `WaitForEarlierConnectionsAsync` completes once every
  earlier one has caught up at least once, or answers `false` after
  `PublishingConnections.MaxWaitForEarlierConnections` (2 seconds on the `TimeProvider` given). A
  one-shot subscriber waits so before it reads what is retained. `mqtt`, `mqtts` and the MQTT 5 broker
  join; no other server does.
- **Retained messages.** One per topic: a `Retain` publish replaces it, an empty retained
  payload removes it, and a subscribe with `includeRetained` is offered the matching ones in
  ordinal order of topic. An expired message is never delivered and is dropped from the
  retained slot when read.
- **Several filters in one step (BL-1732).** `BusConnection.SubscribeTogether` takes
  `BusSubscribeRequest`s and subscribes them, retained messages included, under one hold of the
  bus's lock, so no publish is accepted between them and none reaches the new subscriptions both
  retained and live. A request naming a subscription the connection already holds keeps it and reads
  its retained messages again; one that is not a live subscription of that connection throws, and
  nothing is subscribed (ADR-0100 decision 3.3, "Several filters in one step").
- **Named queues (BL-631).** `BusConnection.DeclareQueue` makes a queue with
  `BusQueueFlags` (durable, exclusive, auto-delete). Declaring it again with other flags is
  `QueueFlagsDiffer`. `BindQueue` and `UnbindQueue` bind it to canonical filters, and a topic
  publish is copied in once per queue, however many filters match.
  `MessageBus.PublishToQueue` sends straight to a queue, as AMQP's default exchange and
  STOMP's `/queue/` do. `Consume` makes a `BusQueueConsumer`, counted against
  `MaxSubscriptionsPerConnection`, that receives nothing until `Start`, so a server's
  consume-ok goes first. Consumers compete round robin among those with room
  (`maxUnacknowledged`, 0 for none). Each `BusQueueDelivery` stays unacknowledged until
  `Acknowledge` drops it. `Reject` with requeue, `Recover`, or the consumer's or connection's
  end puts it back at its own place, marked `Redelivered`; a reject without requeue drops it,
  because the bus has no dead-letter queue. An exclusive queue belongs to its declaring
  connection: any other connection gets `QueueLocked` on declare, bind, consume and delete,
  but may still send to it, unless it carries a subscription description (below). It is deleted when its owner goes. An auto-delete queue is
  deleted when its last consumer ends (one a restore ends, below, leaves it). An expired message is
  dropped when the queue reaches it. A durable queue that is neither exclusive nor auto-delete is persisted (below).
- **Delivery credit (BL-2071, ADR-0146 Amendment 7).** `BusQueueConsumer.SetDeliveryCredit(n)` is
  the most deliveries the bus holds for a consumer that it has not yet claimed; a consumer never
  given one is served as above. With one, the consumer is assigned a message only while it has room
  and holds fewer than `n`, and its callback says only that a delivery is held, so a message nobody
  can take stays ready or goes to another consumer. A held delivery counts as unacknowledged (against
  `maxUnacknowledged`, a queue's bound and `ifEmpty`), is not marked handed out, publishes no
  `Delivered` change, and `Acknowledge` and `Reject` answer `UnknownDeliveryTag` for it.
  `TryClaimDelivery` takes the one assigned first: it lowers the credit by one, marks the message
  handed out and publishes `Delivered`; it is `false` when none is held, as after the consumer or
  queue has ended, or a reset or restore. Setting the credit on a started consumer with room assigns
  what is ready for it, up to the credit, before returning; deliveries assigned before the first
  credit stay handed out. A held message does not expire. Lowering the credit
  below the number held puts those assigned last back at their places with no change published for
  that (one expired meanwhile is then dropped as any ready message is). A
  held delivery that goes back, for that or through the consumer's end or `Recover`, keeps the
  redelivered mark it had before it was assigned, and is saved and snapshotted with it. A stopped
  consumer keeps what it holds, claimable until it ends. `onlyWhenConsumed` and
  `PublishToConsumedQueues` count only a consumer that could be assigned the message, so one with no
  credit left is not ready.
- **AMQP 0-9-1's queue operations (BL-730, ADR-0112 decisions 5 and 6).**
  `BusConnection.InspectQueue` answers a queue's ready and consumer counts without creating it.
  `PurgeQueue` removes the ready messages, never the unacknowledged ones, and counts them.
  `GetFromQueue` takes one message (`BusGetResult`, with the count still ready). It is held
  unacknowledged for the connection by a hidden get holder, which is never started and never
  counted against `MaxSubscriptionsPerConnection` or as a consumer. `AcknowledgeGet` and
  `RejectGet` settle it by queue name and delivery tag; the connection's end requeues it.
  `DeleteQueue(name, ifUnused, ifEmpty)` refuses with `QueueInUse` (a consumer still taking
  deliveries) or `QueueNotEmpty` (any message, ready or unacknowledged). Otherwise it counts
  every message it deleted. `Consume(..., exclusive: true)` is refused with
  `ExclusiveConsumeRefused` on a queue with consumers, and while it lasts so is every other
  consume. `BusConnection.PublishToConsumedQueues` copies only into bound queues where a
  consumer has room now, and counts the rest in `BusPublishResult.UnconsumedQueueCount`.
  `PublishToQueue(..., onlyWhenConsumed: true)` is `NoReadyConsumer` when none has room.
  `BusQueueConsumer.Stop` ends deliveries but keeps the outstanding ones until they are
  settled or `Dispose` requeues them. A stopped consumer no longer counts as a consumer.
  `BusMessage.HighPriority` puts a message in the queue's high level, handed out before the
  normal level, each level in publish order. `queues/index`'s per-message byte keeps it as
  bit `0x02` beside redelivered `0x01`. Fan-out and logs ignore the level. An auto-delete
  queue goes when its last consumer that is not a get holder ends.
- **Filtered consumers and subscription descriptions (BL-955, ADR-0146 decisions 2.4 and 3.2).**
  `Consume(..., accepts:)` takes a predicate over `BusMessage`: the consumer is offered only what
  it accepts. A message no consumer with room accepts stays ready in its place while later ones
  are still offered, and round robin runs among the consumers that accept each message. The
  predicate is called under the bus's lock, any number of times per message, so it must be pure
  and quick and never call the bus. `PublishToQueue(..., onlyWhenConsumed: true)` and
  `PublishToConsumedQueues` count only a consumer that has room and accepts the message; a get
  ignores predicates. `DeclareQueue(name, flags, subscriptionDescription)` keeps opaque text beside
  the queue, which `InspectQueue` answers in `BusQueueInspectResult.SubscriptionDescription`.
  Declaring again with a non-null description other than the queue's, or on a queue with none,
  is `QueueDescriptionDiffers` and changes nothing; a declare with none checks nothing, so AMQP
  0-9-1 and STOMP never meet it. The description is persisted (`queues/index` is written as
  `SURL-BUS-QUEUES-2`, each queue's name followed by `0x00`, or `0x01` and the description, when
  some persisted queue has one and none excludes a publisher, so a bus with none writes what earlier
  builds read),
  snapshotted and restored with its queue, and goes with the queue on reset.
- **Subscription queues (BL-1992, ADR-0146 decision 3.7).**
  `BusConnection.ConsumeSubscriptionQueue(name, description, filter, ...)` consumes as `Consume` does,
  but asks for `sub` on the topic filter instead of on `$queue/<name>`, so an account needs no queue
  grant for its subscription. Under one hold of the bus's lock the queue must carry that description
  (else `QueueDescriptionDiffers`) and be bound to that filter and nothing else (else `AccessDenied`).
  `Consume` and `GetFromQueue` still need the `$queue` grant on the same queue, and `sub` on its
  filters as well (below). A queue carrying a description takes no direct send: `PublishToQueue` and a batch's `ToQueue` entry answer
  `UnknownQueue`, so a direct send (every AMQP 0-9-1 exchange but `amq.topic`: the default, direct,
  fanout, headers and declared topic exchanges; STOMP's `/queue/`) brings no message from outside its
  bindings. `SeedEnqueue`, the test host's own, still
  fills it.
- **A subscription bind asks for the description (BL-2299, ADR-0146 Amendment 16).** `BusConnection.BindSubscriptionQueue`
  binds as `BindQueue` does but is `QueueDescriptionDiffers` and binds nothing unless the queue carries exactly the
  description given, judged under the binding lock; a queue with none is refused too. `BindQueue` is unchanged.
- **A subscription queue's one filter (BL-2164, ADR-0146 Amendment 13).** `BindQueue` on a queue
  carrying a description succeeds for a filter it already has, changing nothing, and is `AccessDenied`
  for any other once it has one. While it has no filter, it takes a bind only from a connection that declared or
  redeclared it naming its description (every such connection, not only the last); a declare naming
  none does not count. What counts is kept in memory with that queue only: it goes when the queue is
  deleted, when a restore gives the queue another description, and with the connection, and is neither
  persisted nor snapshotted. `UnbindQueue` on a described queue is always `AccessDenied`. Both come
  after `InvalidFilter`, a bind's missing `sub`, `UnknownQueue` and `QueueLocked`, with or without
  grants. Loading the queue files and a restore set bindings directly, so either can leave a described
  queue with several filters or none. The bus does not check the first filter against the opaque
  description. A queue with no description binds and unbinds as ever.
- **Deleting by description (BL-2010, ADR-0146 decision 3.4).**
  `BusConnection.DeleteQueueIfDescribed(name, description, ifUnused)` deletes a queue only while it
  carries exactly that description (`null` for a queue that must carry none), else
  `QueueDescriptionDiffers`, and with `ifUnused` is `QueueInUse` while a consumer takes from it. The
  checks and the delete happen under one hold of the bus's lock, and every other refusal is
  `QueueLocked`, `UnknownQueue`, or `AccessDenied` for a declared queue. It asks for no grant: the
  caller judges access on the description, and the match keeps it from deleting a queue declared under
  the name since with another description. The AMQP 1.0 container's own deletes of subscription queues
  are all this one.
- **Deleting and purging a subscription queue by name (BL-2027, ADR-0146 Amendment 2).**
  `DeleteQueue` (either form) and `PurgeQueue` - what AMQP 0-9-1's `queue.delete` and `queue.purge`
  call - on a queue carrying a description need `sub` covering every filter the queue is bound to,
  else `AccessDenied`, with the queue and its messages kept. A described queue bound to no filter shows
  nothing to judge, so it is `AccessDenied` whenever any grant is configured; with no grant, everyone
  may delete and purge it. The check comes after `UnknownQueue` and `QueueLocked` and before
  `QueueInUse` and `QueueNotEmpty`, under the lock the removal happens under. A queue with no
  description asks for no grant. The bindings are judged as they are then; no client can swap them
  (above, "A subscription queue's one filter").
- **Getting from and consuming a subscription queue by name (BL-2047, ADR-0146 Amendment 5).**
  `GetFromQueue` and `Consume` - what AMQP 0-9-1's `basic.get` and `basic.consume` and a STOMP
  `SUBSCRIBE` to `/queue/<name>` call - on a queue carrying a description need both: `sub` on
  `$queue/<name>`, as on any queue, and `sub` covering every filter the queue is bound to, on the
  delete's terms (one bound to none is refused under any grant). A `$queue` grant alone, `$queue/#`
  included, is not enough. The `$queue` grant is checked first, before the queue is looked up; the
  filters come after `UnknownQueue` and `QueueLocked` and before `ExclusiveConsumeRefused` and
  `TooManySubscriptions`, under the lock the message is taken or the consumer added under. A refused
  call takes nothing and adds no consumer. They are judged when the call is made: a consumer already
  added keeps receiving whatever is bound later. A queue with no description asks only for the
  `$queue` grant.
- **A restore over a live queue (BL-2051 and BL-2095, ADR-0146 Amendments 8 and 9).** A queue the
  snapshot holds takes the snapshot's flags and is exclusive to no connection, whatever live queue
  held its name: a former owner is then a caller like any other, and its end leaves the queue and
  its messages. When `Restore` changes a live queue's flags, or gives it another subscription
  description than it has (one where it had none, none where it had one, or other text), every
  consumer and get holder of that queue ends before the snapshot's messages go in: the bus hands it
  nothing more, it no longer counts against its connection's `MaxSubscriptionsPerConnection`, and
  nothing tells its server or client. The restored messages stay ready for a caller judged on the
  restored queue, an auto-delete queue stays with no consumer, ending them and changing the flags
  publish no `Deleted` change, and the queue's delivery tags keep rising. A restore that leaves the flags and description as they
  were keeps them, even if it changes the bindings or the excluded publisher. A queue the snapshot
  does not hold, and every queue on `Reset`, keeps its flags and owner.
- **A restore may pass `MaxQueues` (BL-2110, ADR-0146 Amendment 14).** `Restore` keeps the live queues
  the snapshot does not hold that are exclusive to a connection or have a consumer or get holder, and
  puts back every snapshot queue without counting them, so the bus can end up holding more than
  `MaxQueues`, by no more than the number kept. It refuses nothing and removes no kept queue. While the
  count is at or past the bound, declaring a new name is `TooManyQueues` and everything on the queues held
  goes on. No client's call passes the bound. A snapshot taken while past it is restored whole, so
  repeated restores under live consumers have no fixed ceiling. `Reset` adds no queue, but can leave the
  bus past the bound. `MaxMessagesPerQueue` and `MaxQueuedBytes` still hold.
- **A queue's excluded publisher (BL-2038, ADR-0146 Amendment 3).** `BusConnection.PublisherName` is
  opaque text naming the client that publishes through the connection, `null` unless a server sets it
  (starting with its scheme family and `:`, so protocols never match each other's).
  `BusConnection.DeclareQueue(name, flags, description, excludedPublisherName)` keeps that publisher's
  messages out of the queue: a topic publish through a connection whose `PublisherName` equals it,
  ordinally, is withheld at copy-in, single, `PublishToConsumedQueues` and batch alike. A withheld copy
  is never queued, counts against no queue bound (the batch's check included) and in none of
  `QueuedCount`, `FullQueueCount` and `UnconsumedQueueCount`, publishes no store change for the queue,
  and the out-of-space fault is not asked for it; logs, the retained slot, live subscriptions and other
  queues take the message as ever. A publish with no connection or no publisher name, and a seed, is
  never withheld. Naming one with no description is an `ArgumentException`. A redeclare that passes
  every other check sets it on the existing queue, keeping what is already queued; a declare naming
  none changes nothing. It is snapshotted and restored with its queue, goes with a queue a reset or
  delete removes, stays with one a reset keeps, and is persisted: when some persisted queue has one,
  `queues/index` is written as `SURL-BUS-QUEUES-3`, every queue's description field followed by `0x00`,
  or `0x01` and the name; otherwise as before, and the earlier forms still load.
- **Batch publish, all or none (BL-961, ADR-0146 decision 1.6).** `BusConnection.PublishBatch` takes an
  ordered list of `BusBatchEntry` - `ToTopic(message)` or `ToQueue(name, message)` - and answers a
  `BusBatchPublishResult`: `Succeeded` with each entry's `BusPublishResult` in order, or the first refused
  entry's `RefusedIndex` and the outcome its own publish would have met, with nothing published and no
  store change raised. What needs no lock (topic, size, access, the out-of-space fault) is checked first,
  in order, stopping at the first refusal; then, under one hold of the bus's lock, a `BatchPlan` counts each
  entry against the bus as the entries before it would leave it (`MaxTopics`, `MaxLogBytes` after each
  topic's retention, `MaxRetainedPayloadBytes`, `UnknownQueue`, and `MaxMessagesPerQueue` and
  `MaxQueuedBytes` with the batch's own copies), and only when all fit publishes them in order through
  the single publish's own path, so logs, retained slots, queue copies and store changes come out as the
  single publishes would. A bound queue too full for a topic entry's copy refuses only that copy
  (`FullQueueCount`), and the plan names those queues so the publish refuses exactly them. Live and
  queue deliveries run after the lock is let go, so a batch's `Delivered` events follow its other
  changes, each kind in batch order. An expired entry succeeds and is stored nowhere. The fault plan
  may have been asked about an entry after one the locked check later refuses.
- **Topic logs (BL-633).** Every publish the bus takes, retained or not and whichever
  protocol made it, is appended to its topic's `TopicLog` at the next offset, from 0 and
  contiguous; one partition per topic. `BusPublishResult.LogOffset` is the offset it got
  (Kafka Produce's base offset). `MessageBus.ReadLog(topic, offset, maxBytes)` returns
  `BusLogRecord`s in order, as many as fit in `maxBytes` but always the first; an offset at
  the high watermark reads nothing, and one below the log start offset or above the high
  watermark is `OffsetOutOfRange` (Kafka's `OFFSET_OUT_OF_RANGE`). `GetLogOffsets` gives the
  log start offset and high watermark (ListOffsets earliest and latest), `GetLogTopics` every
  topic with a log in ordinal order. A record counts `MessageBus.LogRecordBytes`: payload, native form,
  key, the UTF-8 of header names and values, and 16 bytes for offset and timestamp. Past
  `MaxLogBytesPerTopic` the oldest records go and the log start offset rises, but the
  newest is always kept; past `MaxLogBytes`, after that retention, a publish is `StoreFull`.
  `MaxTopics` counts topics with a log, so a publish on a new topic past it is
  `TooManyTopics`, retained or not (ADR-0100 decision 3.6). An expired message stays in the
  log; one already expired at publish is stored nowhere. BL-697 adds these rules to the ADR.
  `CreateLog(topic)` gives a topic its empty log, as a Kafka Metadata request auto-creates one
  (BL-518, ADR-0105 decision 2), `TooManyTopics` past `MaxTopics`.
- **Bounds and outcomes.** `MaxTopics`, `MaxRetainedPayloadBytes`,
  `MaxSubscriptionsPerConnection`, `MaxMessageBytes`, `MaxQueues`, `MaxMessagesPerQueue`
  (unacknowledged included), `MaxQueuedBytes` (all queues), `MaxLogBytesPerTopic` and
  `MaxLogBytes` (all logs) are constructor parameters
  with `Default…` constants (ADR-0100 decision 3.6). Every refusal a peer can cause is a
  `MessageBusOutcome`, never an exception, and past a bound nothing changes. A full queue
  refuses only its own copy of a topic publish. The publish still succeeds, and
  `BusPublishResult.FullQueueCount` counts the refusals. The five queue outcomes
  (`InvalidQueueName`, `UnknownQueue`, `QueueLocked`, `QueueFlagsDiffer`,
  `UnknownDeliveryTag`) follow AMQP 0-9-1's 404, 405 and 406. ADR-0100 decision 3.6 records
  them, with each queue server's answer.

- **Native forms (BL-706).** `BusMessage.NativeForm` is a `BusNativeForm(Format, Bytes)`: a publisher's own
  encoding of the message, `Format` its lower-case scheme family name (`amqp1` for the AMQP 1.0
  container, ADR-0107 decision 6). The bus copies the bytes at publish and carries them unchanged
  through fan-out, queues (redeliveries included), logs, the retained slot and its files; a server
  reading its own format uses them and every other server ignores them. Its bytes count with the
  payload toward `MaxMessageBytes`, `MaxQueuedBytes` and `LogRecordBytes` (not toward
  `MaxRetainedPayloadBytes`, which stays the payload's). `BusMessageCodec` writes it under flag
  `0x80`, after the key: its format and its bytes. Files written before it never set `0x80` and load
  with none.

- **Persistence (BL-634).** With `--directory <path>`, the composition makes a
  `MessageBusFiles` over `<path>/.surl` and calls `MessageBus.LoadAsync` once, after the
  data-directory lock and before any listener binds; without it nothing touches the disk.
  Under `.surl/bus`: `retained` (rewritten whole), `queues/index` with one file per durable
  queue message in `queues/messages` (written once, deleted when the message leaves), and
  one file per topic log in `logs` (appended to while the log only grows, rewritten whole
  when its start offset rose or a write failed). Every whole write goes through a
  `.<name>-<guid>` file renamed over the old one. `MessageBusFiles`' remarks and
  `BusMessageCodec` give the byte formats, and `MessageBusFilesTests` pins them byte for
  byte. Durable queues that are neither exclusive nor auto-delete persist, with their
  bindings and every message, an unacknowledged one loaded as redelivered (one held and not yet
  claimed with the mark it had before it was assigned). A malformed
  file, or one past a bound, is a `MessageBusLoadException` with the file's path and
  `not a message bus file`, which the composition answers with 37. When `retained` is not
  there, an old MQTT 3.1.1 `.surl/mqtt/retained-messages` is read (its own reason, `not a
  retained-message file`), its messages retained at QoS 0, and `retained` is written at
  once; the old file is never written. A server calls `SaveChangesAsync` after a change;
  a failed write returns `StorageFailed` with the exception message for the server to note,
  the change stays in memory, and the next save writes it. BL-703 adds the formats to
  ADR-0100.

- **Configuration (BL-664).** The constructor's `MessageBusConfiguration` (default `None`)
  carries ADR-0102 decision 3's options, groups already expanded to account names.
  `DeclaredTopic` (`--topic`): a publish on a matching topic is retained if any matching one
  says `retain`, and carried at no more than the lowest QoS ceiling; one without wildcards has
  its empty log from start; an undeclared topic is never refused. `DeclaredQueue` (`--queue`):
  made at start, never exclusive or auto-delete; a client's `DeleteQueue` of one is
  `AccessDenied`; a durable one persists like any durable queue, and one the files hold with
  other flags (persisted durable, now declared not) is made again empty at load. `LoadAsync`
  accepts a bus holding only its still-empty declarations. `MessageBus.Names` is the
  `TopicNameLookup` every server maps through (ADR-0100's planned `ITopicNameLookup`): the
  default mapping for its scheme (`mqtt`, `mqtt5`, `amqp`, `amqp1`, `kafka`, `nats`, `stomp`,
  `redis` and their TLS twins, and `mqtt5+ws`; a Redis channel is canonical as it stands, BL-866), with each `TopicMap` (`--topic-map`) alias of
  one exact name applied both ways; a default name aliased elsewhere is `Unreachable` outbound,
  and a filter that is a wildcard on its scheme gets no alias, even when a map names the same text
  (`orders.*` is an AMQP 0-9-1 routing key and a wildcard binding key, BL-1704).
  `TopicAccessGrant`s (`--topic-access`): with none, everyone may do everything; with any, a
  caller needs a grant to its account or `@everyone`. The caller is an account name, `null`
  for anonymous, on `Connect(string?)`, `Publish(BusMessage, string?)` and
  `PublishToQueue(string, BusMessage, string?)`; the parameterless forms are anonymous. A
  publish needs `pub` on a filter matching the topic; a subscribe or a `BindQueue` needs `sub`
  on a filter covering the filter (`CanonicalTopicName.FilterCovers`); a queue is the filter
  `$queue/<name>`, its name one level, `pub` to send to it and `sub` to consume (a subscription
  queue consumed through `ConsumeSubscriptionQueue` asks for `sub` on its topic filter instead). A refusal is
  `AccessDenied`, checked before anything that would tell whether the topic or queue exists
  (except the get, consume, delete and purge of a subscription queue by name, above, which judge the
  queue found).
  `GetTopicAccess(account, topic)` answers a caller's `pub` and `sub` rights on one topic
  without touching it, as Kafka's Metadata needs (BL-518). ADR-0102 decision 3.5 records these
  choices (BL-704).

- **Events and the out-of-space fault (BL-790, ADR-0124 decisions 1 and 4).** The constructor's
  optional `ISurlEventPublisher` and `IFaultPlan` default to the discarding publisher and the
  empty plan; the composition passes the instance's (BL-803). Every change is a
  `StoreChangedEvent` of `StoreKind.Bus` naming the exchange that made it, or a null `ExchangeId`
  when none was named (BL-869, BL-2995): a `BusConnection` names its `Exchange`, settable for a
  connection that outlives an exchange, and `Publish`, `PublishToQueue`, `CreateLog` and `CommitOffset` outside a
  connection take a `BusExchange`, which `BusExchange.Of` makes from an `ExchangeContext`.
  A change is named by the canonical topic or by `MessageBus.QueueChangeName`
  (`$queue/<name>`, the access grants' form), `ByteCount` the payload's length:
  `Published` (topic, after its log append - the log append and the publish are one event),
  `Written`/`Deleted` (topic: the retained message set, or cleared or dropped on expiry; `Written`
  with no byte count when `CreateLog` makes an empty log), `Delivered` (topic per live subscription
  handed it; queue per consumer or get), `Enqueued`, `Acknowledged`, `Deleted` with a byte count
  (a reject without requeue, or a purge that removed anything, its bytes in total), and
  `Written`/`Deleted` with no byte count (a queue declared or deleted). Events are published under
  the lock, deliveries from the one delivering thread, so they keep the order the changes had. An
  out-of-space rule is asked for at `FaultStage.StoreWrite`, with the caller's account and the
  path, outside the lock: a topic publish (not expired) is `StoreFull`, a direct `PublishToQueue` to
  an existing queue (not expired) is `QueueFull`, nothing changed, and a `FaultAppliedEvent` names
  the path. Only an answer the plan gives at once counts; a pending one is served as no rule. A topic
  publish (not a seed) also asks, before the lock, for the `$queue/<name>` of each bound queue not
  excluding the publisher: a queue a rule matches refuses only its own copy (`FullQueueCount`). A queue message dropped because it
  expired publishes `Deleted` named for the queue with its payload length, and log records dropped by
  `MaxLogBytesPerTopic` retention publish one `Deleted` named for the topic with their bytes (BL-870).
  Not yet: the fault on a bound queue's copy inside `PublishBatch`.

- **Committed offsets and group access (BL-947, ADR-0145 decisions 4, 6, 9 and 10).** A table of
  `BusCommittedOffset` keyed by Kafka consumer group id and canonical topic, which only the Kafka
  broker uses; it is not a message. `CommitOffset(account, group, topic, offset, leaderEpoch, metadata)`
  keeps the values as given, stamped with the bus's clock, replacing the group's earlier entry for
  the topic. It is `InvalidTopic` for a topic that is not canonical. It is `AccessDenied` without `sub` on
  the topic or on `$group/<id>`, and `StoreFull` when an out-of-space rule matches its change name or
  a new entry would pass `MaxCommittedOffsets` (constructor parameter, default 10000; a replacement
  is always taken). Each commit publishes one `StoreChange.Committed` named
  `MessageBus.CommittedChangeName`: `$group/<id>/<topic>`, with `%` and `/` in the id written `%25`
  and `%2F`. `MayUseGroup(account, group)` is the group check: `sub` on `$group/<id>`, the id one
  level, never matched by a wildcard first level, and every group open with no grants.
  `GetCommittedOffset`, `GetCommittedOffsets(group)` (ordinal by topic) and `GetCommittedGroups`
  (ordinal) read it without checking access. No expiry by time and no seed method. `Reset` empties it.
  `TakeSnapshot` copies it, counting each entry's group, topic and metadata in UTF-8 and 20 bytes,
  and `Restore` puts it back. It is persisted as `.surl/bus/offsets` (`SURL-BUS-OFFSETS-1`, see
  `MessageBusFiles`' remarks) and rewritten whole by `SaveChangesAsync` after a commit.

The original `mqtt` and `mqtts` server keeps its retained messages on this bus (BL-635):
`MqttProtocolServer` takes the run's `MessageBus`, which `Surl.Composition` composes and loads
once per run (`ProtocolServerRegistrations`). That server passes its caller's account to the
bus's access checks (BL-665), as do the extended brokers through their routing tasks.

This library may reference `Surl.Protocol.Abstractions.UnitLibrary` and
`Surl.Content.UnitLibrary` (for `IContentFileSystem`) and nothing else (ADR-0100 decision
3.1, amending ADR-0002's table); it references both. Protocol servers may reference
it. It never touches a socket, and touches the disk only through an injected
`IContentFileSystem`; time comes from the injected `TimeProvider`.
