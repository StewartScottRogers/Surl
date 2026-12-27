# Surl.Extended.Protocol.Redis.UnitLibrary

An extended server (ADR-0083): it will answer the `redis` and `rediss` schemes the Curl port adds,
which upstream curl does not have. ADR-0106 decides how. It is judged by its specifications - the
RESP page, RESP3.md and each command's reference page - never by the Curl port's output, and its
unit tests replay bytes written by hand from those pages' examples.

What is here so far is the RESP codec, the command reader (BL-488, ADR-0106 decisions 2, 5
and 6), and the server with its connection commands (BL-489, decisions 1, 2, 4, 5 and 6):

- `RespValue` is one reply; each subclass is one RESP2 or RESP3 type and `Encode()` writes it:
  `RespSimpleString` (`+`), `RespSimpleError` (`-`), `RespInteger` (`:`), `RespBulkString` (`$`),
  `RespNullBulkString` (`$-1`), `RespArray` (`*`), `RespNullArray` (`*-1`), `RespNull` (`_`),
  `RespBoolean` (`#`), `RespDouble` (`,`, with `inf`, `-inf` and `nan`), `RespBigNumber` (`(`),
  `RespBulkError` (`!`), `RespVerbatimString` (`=`), `RespMap` (`%`), `RespAttribute` (`|`, then
  the reply it describes), `RespSet` (`~`) and `RespPush` (`>`). A value is written as built:
  picking the RESP2 or RESP3 form of a reply is the caller's, by the connection's version.
- `RedisCommandReader.ReadCommandAsync` reads a connection's commands one at a time, however
  their bytes are split: arrays of bulk strings, and inline commands split by
  `RedisInlineCommandSplitter` with Redis's quoting. It skips blank lines, `*0` and negative
  counts, and returns a `RedisCommandReadOutcome`: the command's arguments; a protocol error with
  its `-ERR Protocol error: …` reply (invalid bulk or multibulk length, `expected '$'`, too big
  inline request, unbalanced quotes) for the server to write before closing; `CommandTooLarge`
  past `--max-filesize` plus 64 KiB (a line still waiting for its LF included), closed with no
  bytes; or `ConnectionClosed`. 0 is no limit (ADR-0006 section 1; BL-2149): `--max-filesize 0`
  removes the bulk-string and whole-command bounds, `--max-line 0` the line bound but not the
  whole-command one, and a bulk string and a line must each still fit in one array. The read
  buffer grows only as bytes arrive, not to a declared length. With
  `AppliesUnauthenticatedLimits` set it refuses more than 10 elements or a bulk string over
  16384 bytes, as Redis 7 does before a login; `WaitForCommandStartAsync` waits for a command's
  first byte so the server can time the command from it.
- `RedisServer` is the `IConnectionProtocolServer` (`redis`, `rediss`) and the
  `IConnectionRefusalWriter` (`-ERR max number of clients reached`). `RedisServerConnection`
  runs one connection: it asks the policy once whether an anonymous caller is let in, gives the
  first command what `ExchangeContext.GetFirstHeadTimeLeft()` says is left of `--head-timeout` as
  serving starts (ADR-0006 Amendment 6, BL-2236: with a `FirstHeadClockStartTimestamp`, the time
  since that start counts, an implicit-TLS handshake after it included; with none, the whole
  timeout, which is what a context gets until the serving engine sets the start, BL-2246) and each
  later one the whole `--head-timeout` from its first byte, writes a reader protocol error then
  closes, and closes with no bytes on `CommandTooLarge`.
  The error and the half-close, the wait for a message's write under way included, get
  `RedisServer.ProtocolErrorWriteDeadline` (one second, on the exchange's `TimeProvider`; BL-2139,
  ADR-0006 section 5), cut off by shutdown but not by a limit's cancellation (ADR-0059); past it
  the log says so and the exchange ends without an abort. A test clock used with the head clock's
  start overrides `GetTimestamp` and `TimestampFrequency` (`ManualTimeProvider` does).
- `RedisCommandTable` finds a command case-insensitively and answers an unknown command or
  subcommand and a wrong argument count before the login check, as Redis does; `RedisCommand`
  (and `RedisCommandContainer` for `CLIENT`) carries Redis's arity and whether it runs before a
  login. `RedisConnectionCommands` answers `HELLO`, `AUTH`, `SELECT`, `PING`, `ECHO`, `QUIT`,
  `RESET` and `CLIENT SETNAME|GETNAME|ID|SETINFO`; `RedisSession` is one connection's state
  (client id, RESP version, login, database, name); `RedisLogins` asks the policy;
  `RedisErrorReplies` holds ADR-0106 decision 5's texts; `RedisIntegers` reads integers as
  Redis does.

The keyspace and the key and string commands (BL-490, decisions 1, 3 and 6):

- `RedisKeyspace` is the server's 16 in-memory databases, one per `RedisServer`, shared by every
  connection and never written to disk. It counts keys and key and value bytes against 1000000
  keys and 256 MiB; `IsFull` makes a growing command `-OOM …`. `SyncRoot` is held for each
  keyspace command, so commands are atomic across connections.
- `RedisDatabase` holds one database's `RedisKeyEntry`s (key, `RedisStoredValue`, expiry in Unix
  milliseconds, `SCAN` sequence number) by name and in creation order. A key is absent from the
  instant `now >= expiry` and removed when next touched; nothing sweeps in the background. Keys
  are Latin-1 strings, one character per byte (`RedisKeys`).
- `RedisStoredValue` is a value of one type (`TypeName`, `ByteCount`); `RedisStringValue` is
  the string type, never changed in place. `RedisCollectionValue` (`RedisHashValue`,
  `RedisListValue`, `RedisSetValue`, BL-491) is changed in place and keeps its own byte count;
  `RedisDatabase.Recount` then recounts the keyspace and removes a key whose collection is empty.
- `RedisKeyspaceCommand.Reading` / `.Growing` wrap a command's answer in the lock and the
  `-OOM` check. `RedisKeyCommands` answers `DEL`, `UNLINK`, `EXISTS`, `EXPIRE`, `PEXPIRE`
  (`RedisExpireConditions`), `TTL`, `PTTL`, `PERSIST`, `TYPE`, `RENAME`, `KEYS`
  (`RedisGlobPattern`), `SCAN` (`RedisScanOptions`), `DBSIZE`, `FLUSHDB` and `FLUSHALL`;
  `RedisStringCommands` answers `GET`, `SET` (`RedisSetOptions`, `RedisSetExpiry`), `GETDEL`,
  `MGET`, `MSET`, `INCR`, `DECR`, `INCRBY`, `DECRBY`, `APPEND` and `STRLEN`. Each command reads
  the clock once: `RedisCommandCall.NowMilliseconds`, from the exchange's injected `TimeProvider`.

Hashes, lists, sets and pub/sub (BL-491, decisions 1, 2 and 6):

- `RedisCollections` reads or changes the collection at a command's key: `-WRONGTYPE …` for
  another type, a new empty collection for a growing command on an absent key, and the recount
  after. `RedisHashCommands`, `RedisListCommands` and `RedisSetCommands` answer the hash, list
  and set commands; fields and members are answered in the order added, and `SPOP` takes the
  member added first (the page's random pick, which no client can tell from a fixed one).
- `RedisPubSub` is the server's channels and patterns, shared by its connections: subscribe
  and unsubscribe confirmations, at most 10000 subscriptions a connection, and `Publish`,
  which reaches channel and matching pattern subscriptions and answers how many. Since BL-678
  (ADR-0100 decision 3.8, ADR-0126) a channel that is a bus topic (`RedisChannelNames`: valid
  UTF-8 and a canonical topic name) is published and subscribed on the shared `MessageBus`, so it
  reaches and hears every messaging protocol; any other channel stays among this server's
  connections. A connection with patterns holds one bus subscription to `#` and sends its
  `pmessage`s from `AfterMessageDelivered`, after the `message`; `PUBLISH` counts each matching
  pattern once; bus refusals are `-NOPERM …`, `-OOM …` and `-ERR max number of subscriptions
  reached`. `RedisServer(policy, messageBus)` takes the process's bus; `RedisServer(policy)`
  makes one of its own. `RedisSubscriber` is one
  connection as pub/sub sees it; `RedisPubSubCommands` answers `SUBSCRIBE`, `UNSUBSCRIBE`,
  `PSUBSCRIBE`, `PUNSUBSCRIBE` and `PUBLISH`, and refuses other commands on a subscribed RESP2
  connection. `RedisReplySequence` writes several confirmations as one reply.
- `RedisReplyWriter` writes all of a connection's bytes, one write at a time: its own replies,
  and messages other connections publish, which the publisher does not wait for. Past 32 MiB
  of unsent messages, or when one cannot be written, it cancels its `Token`, which every read
  and write of the connection uses, so the connection closes with no more bytes.
  `WriteLastReplyAsync` (BL-2139) writes a protocol error and half-closes under one hold of the
  gate and a token of the caller's in place of the exchange's: a message published after it takes
  the gate is dropped, one a limit cancels while it waits behind it leaves the reply its time, and
  one cut short before it still closes the connection with no more bytes.

Faults (BL-985, ADR-0124 decisions 4 and 9):

- `RedisCommandFaults` asks `ExchangeContext.Faults` at `FaultStage.Command` for each command
  about to run - after the unknown-command, argument-count, login and subscribed checks, so a
  fault never masks a refusal. The point names the scheme, listener, account logged in as, the
  command's name upper-cased (`GET`, `CLIENT|SETNAME`) and its first key - or a pub/sub
  command's first channel - as `path`; connection and whole-database commands name none.
  Delay and drop go through `CommandStageFaults`; an `error` rule answers `-<reply>` in place of
  running the command and publishes one `FaultAppliedEvent` (path, else command). A reply that is
  empty or holds CR or LF is noted as not applied. `RedisCommandFaultOutcome` says which.

The command line (BL-492) serves the server.

This library references `Surl.Protocol.Abstractions.UnitLibrary` and `Surl.MessageBus.UnitLibrary`
(ADR-0100 decision 3.1) - never another protocol server, original or extended. Never construct a
`Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener` here; the transport comes from
the listener seam.

Stand-in seams (BL-1159, ADR-0158 decisions 2 and 7): `RedisKeyspaceJournal` collects the keys a
command wrote or deleted (`RedisDatabase` notes each `Put`, `Recount`, removal and `Clear`);
`RedisKeyspaceCommand` publishes them as `StoreChangedEvent`s of `StoreKind.Keyspace` once the
command has answered (`RedisKeyspaceChange.Name` is `<db>/<key>`), and `Growing`/`GrowingAt` ask the
fault plan at `FaultStage.StoreWrite` first: an `out-of-space` rule answers `-OOM …` and writes nothing.

Seed, reset, snapshot and restore (BL-1160, ADR-0158 decisions 3 to 5): `RedisKeyspace` is public and
built by a composition as `new RedisKeyspace(timeProvider, events)`, then handed to
`RedisServer(policy, keyspace, messageBus)`. `SeedKey` writes one string key as `SET` does (expiry
on the keyspace's clock, 1 ms to 365 days; key and value at most 16 MiB; refused while the keyspace
is full) and never asks the fault plan, publishing `Seeded`; `Reset` returns to the configured
state - all 16 databases empty but for the keys seeded with `keepOnReset: true`, each with its seeded
value and its expiry measured again from the reset - and publishes one `Reset` (0 bytes) and nothing
else. `RedisKeptSeeds` holds those keys apart from the databases (BL-2028): a later kept seed of the
same database and key replaces the earlier one, nothing else changes them (no command, unkept seed,
snapshot or restore), and a kept seed is refused once they reach the keyspace's key or byte bound
(ADR-0158 amendment 4); `TakeSnapshot(maxBytes)` deep-copies the live keys with absolute expiry deadlines into an opaque
`RedisKeyspaceSnapshot` (over the bound it throws `InvalidOperationException`, never truncating) and
`Restore` puts it back and publishes `Restored` with the restored bytes, refusing another keyspace's
snapshot with `ArgumentException`. `RedisStoredValue.Copy()` is what keeps a snapshot and the
keyspace from sharing state; `RedisDatabase.Export`/`Replace` journal nothing.

Read-back (BL-1218, ADR-0164 decision 9): `RedisKeyspace.ReadKey` and `ListKeys` read live keys under `SyncRoot` through `RedisDatabase.Peek`/`PeekLive`, which remove no expired key and journal nothing, so a read publishes no event and asks no fault rule. `ListKeys` matches a `KEYS` glob (`RedisGlobPattern`) against the key bytes as the pattern's UTF-8 bytes (BL-3052; `?` counts one byte, as in `KEYS`), lists in ordinal order of the key bytes, with an `after` cursor and a limit, and lists a key of any type without its value; `ReadKey` returns a string's value as a copy and no value for another type. Tests: `RedisKeyspaceReadBackTests`.

Exchange naming (BL-3000, ADR-0124 decision 1): `PUBLISH` passes `BusExchange.Of(context)` to the bus, so every bus
change it makes names its exchange; a subscriber's bus connection is named too, though subscribing changes nothing.

Bus files (BL-2955): `PUBLISH` calls `MessageBus.SaveChangesAsync`, never cancelled, before its reply, so a
message on a channel that is a bus topic is in the data directory; `StorageFailed` is noted and the reply
unchanged.
