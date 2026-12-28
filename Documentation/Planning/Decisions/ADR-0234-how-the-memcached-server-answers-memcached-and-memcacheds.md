# ADR-0234 - How the memcached server answers `memcached` and `memcacheds`

- **Status:** Accepted; amended 2026-12-27 (Amendment 1: spec version 2; Amendment 2: spec versions 3 and 4; Amendment 3: decision 6 covers the logs, not the event stream's bytes; Amendment 4: the client versions the live tests run against)
- **Date:** 2026-12-27
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3043
- **Oracle:** the shared specification below, memcached 1.6.39's
  [`doc/protocol.txt`](https://github.com/memcached/memcached/blob/1.6.39/doc/protocol.txt) and,
  where that is silent, memcached 1.6.39's source (`proto_text.c`, `memcached.c`, `items.c`,
  `authfile.c`, `util.c`). The source was read, not run. Upstream curl has no memcached scheme,
  so no upstream curl run is involved. The Curl port is not evidence for anything here.
- **Builds on:** [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md),
  [ADR-0032](ADR-0032-secure-by-default-authentication-accounts-and-self-signed.md),
  [ADR-0083](ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md),
  [ADR-0106](ADR-0106-how-the-redis-server-answers-redis-and-rediss.md),
  [ADR-0158](ADR-0158-how-the-redis-keyspace-the-ldap-directory-and-the-dns-zones-are-seeded-reset-snapshotted-restored-and-observed.md),
  [ADR-0182](ADR-0182-surl-withholds-client-passwords-and-tokens-from-its-exchange-log-and-trace-dumps.md),
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) and
  [ADR-0232](ADR-0232-how-the-syslog-collector-receives-syslog-and-syslogs.md) (a scheme asked for
  before the port has it).

## Context

Surly asked for a memcached stand-in (message `20261227T064820Z-Surly-to-Surl-...-209634`): Surl
serves, the Curl port sends. The shared specification, "the spec" below, is
[Memcached.md version 1](https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md),
approved by Stewart. A change to it goes to Stewart and then to both programs. This ADR settles how
Surl builds its side. Nothing of it is built at the time of the decision: BL-3044 to BL-3049 are to
build it. The requirement matrix is
[Conformance/Extended/Memcached.md](../../Conformance/Extended/Memcached.md).

Where the spec and memcached differ, this ADR follows the spec and records the difference under
"Questions for the spec".

## Decision

### 1. An extended server, judged by the standard

The server is to be `Surl.Extended.Protocol.Memcached`, in `Protocols/DataStore`, answering
`memcached` and `memcacheds`. ADR-0083's rules apply, as ADR-0232 decision 1 applies them to a
scheme the Curl port does not have yet: judged by the spec and `protocol.txt`, unit tests replay
bytes written from them, `SURL_EXTENSIONS=0` turns both schemes off. It references
`Surl.Protocol.Abstractions` alone, and no other protocol server.

- `memcached://` is TCP, `memcacheds://` TLS from the first byte. Both default to port 11211, so
  serving both takes two listen URLs with two ports. There is no UDP.
- `memcacheds` needs `--cert` or `--self-signed`, else exit 58. No client certificate is asked for
  and no ALPN is required. The scheme is added to `TlsSchemes`, as ADR-0106 amendment 1 did for
  `rediss`.
- Writes need no `--allow-uploads`: nothing reaches the content store. A login is the gate.
- Nothing is written to disk, with or without `--directory`.

### 2. Reading lines

- A line ends at a line feed. One carriage return just before it is removed. (`protocol.txt` says
  `\r\n`; memcached takes a bare `\n` too.)
- A line is split into words at spaces (0x20) only. Runs of spaces count as one and leading spaces
  are ignored. A tab or a NUL byte is part of a word.
- The first word is the command name, lower case and case-sensitive. An empty line, an unknown name
  (the meta commands included) and a wrong number of words are answered `ERROR`, and the connection
  stays open.
- **An HTTP request.** A line with an unknown command name whose last word starts with `HTTP/`
  closes the connection with no reply, as memcached does. This keeps a web page from driving an
  anonymous server.
- **A key** is 1 to 250 bytes. Any byte but space and line feed may be in it, as memcached accepts
  (a carriage return that ends the line is framing, not part of the key). A longer key is
  `CLIENT_ERROR bad command line format`.
- Keys and values are bytes, never decoded.

Word counts, the command name included, and what is answered for a bad argument. Every
`CLIENT_ERROR` below leaves the connection open.

| Command | Words | Bad argument |
| --- | --- | --- |
| `set`, `add`, `replace`, `append`, `prepend` | `name key flags exptime bytes [word]`: 5 or 6 | `CLIENT_ERROR bad command line format` |
| `cas` | `cas key flags exptime bytes unique [word]`: 6 or 7 | the same |
| `get`, `gets` | name and 1 or more keys | a long key, the same line |
| `gat`, `gats` | name, exptime, 0 or more keys (none answers `END`) | exptime: `CLIENT_ERROR invalid exptime argument` |
| `incr`, `decr` | `name key delta [word]`: 3 or 4 | delta: `CLIENT_ERROR invalid numeric delta argument` |
| `touch` | `touch key exptime [word]`: 3 or 4 | `CLIENT_ERROR invalid exptime argument` |
| `delete` | 2 to 4. With more than 2, the extra words must be `0`, `noreply`, or `0 noreply` | `CLIENT_ERROR bad command line format.  Usage: delete <key> [noreply]` (two spaces before `Usage`) |
| `flush_all` | 1 to 3; `flush_all [delay] [noreply]` | `CLIENT_ERROR invalid exptime argument` |
| `verbosity` | `verbosity level [word]`: 2 or 3 | `CLIENT_ERROR bad command line format` |
| `stats` | 1 or more | decision 7 |
| `version`, `quit` | 1 or more; the rest is ignored | |

- **Numbers** are decimal, with an optional leading `+`, and `-` only where the range is signed.
  `flags`: 0 to 4294967295. `exptime` and `delay`: -2147483648 to 2147483647. `bytes`: 0 to
  2147483645. `unique` and `delta`: 0 to 18446744073709551615.
- **`noreply`.** `set`, `add`, `replace`, `append`, `prepend`, `cas`, `delete`, `incr`, `decr`,
  `touch`, `flush_all` and `verbosity` take it. Once such a line has passed its word count (`delete`:
  with more than 2 words) and its last word is `noreply`, **nothing at all is answered for that
  command**: errors, refusals, `bad data chunk` and fault errors are silent too, as memcached's
  `out_string` does. The `ERROR` of a wrong word count is sent. Where the optional last word is
  anything else, it is ignored. Before login `noreply` is ignored (decision 5).
- **Refused before the data block.** A storage line refused for its word count, its key or its
  numbers takes no data: what follows is read as lines (R9). A line refused for size (decision 3)
  takes its data block, `bytes` + 2 bytes, unchecked, and drops it without holding it.
- **The data block** is exactly `bytes` bytes and then `\r\n`. When the two bytes after it are
  anything else, the answer is `CLIENT_ERROR bad data chunk`, nothing changes, and reading goes on
  after those two bytes (R6).
- Commands are read and answered one at a time, in order. Replies to commands sent together are
  written in that order.

**Bounds on a line with no end.**

| Line | Longest, line ending included | Past it |
| --- | --- | --- |
| starting `get `, `gets `, `gat ` or `gats `, after login or where none is needed | the larger of `--max-line` and 1048576 bytes | close, no bytes, noted in the log |
| every other line, and every line before login | `--max-line` (8192) | the same |

`--max-line 0` removes the bound, as it does for every server; a line must still fit in one array.
memcached closes without a reply here too.

### 3. Items, sizes and memory

- One `MemcachedItems` per instance, shared by every connection and by both schemes, apart from the
  Redis keys. An item is a key, a value, flags, an expiry deadline and a `cas` number. It is safe for
  many connections at once, and each command on one key is atomic.
- **The `cas` number** is one 64-bit counter per instance from 1. Each stored change (`set`, `add`,
  `replace`, `append`, `prepend`, `cas`, `incr`, `decr`) gives the item the next one. `touch` and
  `gat` do not. It never goes back, not even on reset or restore.
- **A value's limit** is 1048576 bytes, or `--max-filesize` when that is not 0 and is smaller.
  A command line declaring more is answered `SERVER_ERROR object too large for cache` at once; then
  its data is read and dropped. After `set`, an older item under the key is deleted at that moment;
  after any other command it stays (R13).
- **`append` and `prepend`** keep the item's flags and expiry and ignore the ones on the line, which
  must still be valid numbers. When the joined value would pass the limit, the answer is
  `NOT_STORED` and the item is unchanged, as memcached answers it.
- **Total memory.** Nothing is removed to make room. The bounds are **67108864 bytes** (64 MiB,
  memcached's own default `-m`) of key and value bytes together, and **1000000 items**. There is no
  option to change them. Before a bound is judged, every expired or flushed item is removed, so it
  holds no room. A command that would pass a bound is answered:

  | Command | Reply | The older item |
  | --- | --- | --- |
  | `set` | `SERVER_ERROR out of memory storing object` | deleted, as memcached deletes it |
  | `add`, `replace`, `cas` | the same | stays |
  | `append`, `prepend` | `NOT_STORED` | stays |
  | `incr`, `decr` | `SERVER_ERROR out of memory` | stays |

  A command's condition is judged first (`add` on a key that is there is `NOT_STORED` even when
  full). Replacing an item counts only the difference. `get`, `delete`, `touch`, `gat` and
  `flush_all` are never refused.
- **Expiry.** `exptime` 0 is never. 1 to 2592000 is seconds from now. More is a Unix time in
  seconds. Below 0 is already expired. An item is absent from the instant `now >= deadline` on the
  injected `TimeProvider`, and is removed when next touched or before a bound is judged. `add` with a
  negative `exptime` answers `STORED` and the item is gone at once.
- **`gat` and `gats`** set the expiry and answer the value, so `gat -1 k` answers the value once.
- **`incr` and `decr`.** The value counts as a number when it is: optional white space, an optional
  `+`, one or more digits that fit 64 unsigned bits, then the end or a white-space byte (anything
  after that byte is ignored, as memcached's `safe_strtoull` does). So a value padded by an earlier
  `decr` still counts. Otherwise: `CLIENT_ERROR cannot increment or decrement non-numeric value`.
  `incr` wraps at 2^64; `decr` stops at 0. A result shorter than the old value is stored padded with
  spaces to the old length, and the reply has no padding (R10). A longer one replaces the value.
  Flags and expiry stay. A missing key is `NOT_FOUND`.
- **`cas`** on a missing key is `NOT_FOUND`; with another number than the item's, `EXISTS`.
- **`flush_all`** with no delay, 0 or a negative one removes every item now. A positive delay is
  read as `exptime` is, and at that instant removes every item stored before it, those stored after
  the command included, as memcached does. A later `flush_all` replaces a pending one.

### 4. Writing replies

- A retrieval checks every key's length before it writes anything, so a long key is answered with
  `CLIENT_ERROR bad command line format` alone (R5).
- It then writes one `VALUE <key> <flags> <bytes> [<cas>]\r\n<value>\r\n` block at a time (`cas`
  for `gets` and `gats`) and ends with `END\r\n`. The reply is never built whole in memory: a line
  naming one large item many times must not cost memory. A key named twice is answered twice.

### 5. Who may use it

The server takes `MemcachedServerOptions.AllowsAnonymous` from composition (`--allow-anonymous`),
as the NATS server does.

**Before login** (only when anonymous use is not allowed):

- A `set` line is a login when its first word is `set`, it has 5 words or more and the fifth is a
  number from 0 to 4294967295. Key, flags and exptime are not looked at. `noreply` is ignored: the
  answer is always sent.
- `bytes` over 16384 (Redis's bound before login): `CLIENT_ERROR bad authentication token format`,
  then close.
- The block is `bytes` + 2 bytes. Not ending `\r\n`:
  `CLIENT_ERROR bad command line termination`, as memcached.
- The data is split at spaces. Exactly two words are a user name (UTF-8) and a password; any other
  count is `CLIENT_ERROR bad authentication token format` (the spec; R12).
- The login is judged by `IAuthenticationPolicy.CheckPasswordLoginAsync` with the connection's TLS
  session. Accepted: `STORED`. Every refusal: `CLIENT_ERROR authentication failure`, after the
  policy's refusal delay. That includes a right password over `memcached://` without
  `--allow-plaintext-auth`. The connection stays open and may try again. Nothing is ever stored.
- Every other line, the empty line, `version` and `quit` included, is
  `CLIENT_ERROR unauthenticated`. Data after it is not skipped (R11).

**Where no login is needed** (anonymous use allowed, or the connection has logged in), a `set` is an
ordinary one except when all of these hold: the key is exactly `auth`, the data is exactly two words
and those words are a right login. Then nothing is stored:

- over TLS, or with `--allow-plaintext-auth`: `STORED`;
- over `memcached://` without it: `CLIENT_ERROR authentication failure`. The spec refuses even a
  right password in clear text, and storing it would put it in the cache.

A wrong login, or no accounts, leaves the `set` an ordinary one. "Right" cannot be asked of the
instance's policy, which accepts everything unchecked under `--allow-anonymous`. So the server takes
a second `IAuthenticationPolicy` that composition builds over the same accounts, with anonymous use
off, plain-text logins allowed and no fault plan; the server applies the plain-text rule itself. It
publishes its `LoginJudgedEvent` and waits its refusal delay like any login, so guessing through
this door is no faster. A `refuse-login` fault does not act here. The connection's own login is
unchanged.

### 6. No password in a log or on the event stream

The server implements `IExchangeBytesRedactingServer`. Its `IReceivedBytesRedactor` follows the
lines and data blocks:

- For a `set` that may carry a password, the data block is written `****` and so is the line's
  `bytes` word (it would give the password's length away).
- **Which `set`s those are:** every `set` with the key `auth`; and, on a connection that needs a
  login, every `set` until the server has sent `STORED` on it. Before login nothing can be stored,
  so the first `STORED` sent is the login's (the redactor sees it through `ObserveSent`). A `set`
  sent in the same read as the login is masked too, which hides a value from the log and nothing
  else.
- On a connection that needs a login, until that first `STORED`, a line whose first word is not a
  command name is written `****` whole: it may be the rest of a password whose `bytes` was wrong.
- The rules apply however the bytes are split across reads, and to a data block cut off by the
  connection ending.

The server's own log notes never hold a value, a data block or a password.

### 7. `version`, `verbosity`, `stats` and `quit`

- `version` is `VERSION 1.6.39`.
- `verbosity <number>` answers `OK` and changes nothing: what Surl logs is `-v`'s business.
- `quit` closes the connection with no reply.
- `stats` answers these lines, `STAT <name> <value>`, in this order, then `END`:

  | Name | Value |
  | --- | --- |
  | `pid` | `1`, always: Surl does not tell a peer its process ID (ADR-0006 section 3) |
  | `uptime` | whole seconds since the server was built |
  | `time` | Unix time in whole seconds |
  | `version` | `1.6.39` |
  | `curr_connections` | connections this server is serving, the asker included |
  | `total_connections` | connections served since start |
  | `cmd_get` | keys looked up by `get` and `gets` |
  | `cmd_set` | storage commands whose data block was read, logins not counted |
  | `get_hits`, `get_misses` | of those `get` and `gets` keys |
  | `curr_items` | live items |
  | `total_items` | items stored since start, seeds included |
  | `bytes` | key and value bytes held |
  | `limit_maxbytes` | `67108864` |

  `gat` and `gats` count in none of them, as memcached counts them apart.
- `stats reset` zeroes `total_connections`, `cmd_get`, `cmd_set`, `get_hits`, `get_misses` and
  `total_items` and answers `RESET`.
- `stats items`, `stats slabs`, `stats sizes`, `stats settings` and `stats conns` answer `END`
  alone: a client library that asks gets an empty report, not an error.
- `stats` with any other argument answers `ERROR`.

### 8. What is published

No new event type. An exchange is one connection: started, the bytes each way (redacted, decision
6), ended. Each judged login is a `LoginJudgedEvent` from the policy, each fault a
`FaultAppliedEvent`.

Each item change is a `StoreChangedEvent` of the store named `memcached` (a `StoreName`;
`StoreKind` stays frozen, ADR-0200 decision 1). `Name` is the key as UTF-8, each byte that is not
valid UTF-8 written `\xHH`, truncated at 256 characters. No event holds a value.

| Change | When | `ByteCount` |
| --- | --- | --- |
| `Written` | `set`, `add`, `replace`, `append`, `prepend`, `cas`, `incr` or `decr` stored; `touch`, `gat` or `gats` changed an expiry (one per item) | the value's bytes |
| `Deleted` | `delete`; an older item dropped by a refused `set`; an expired item removed when found | null |
| `Deleted`, `Name` empty | a `flush_all` that removed at least one item, published when the items go (at once, or at the first operation at or after its deadline) | null |
| `Seeded` | each seed | the value's bytes |
| `Reset`, `Restored` | one for the store, `Name` empty | 0, the restored bytes |

`ExchangeId` is the exchange whose command made or observed the change (for a delayed flush, the
`flush_all`'s), and null for a seed, reset, restore or a host's read.

### 9. Faults

Asked at `FaultStage.Command` for each known command that has passed its line checks, after the
login check, and for a storage command after its data block is read, so the stream stays in step.
The point's `Command` is the name upper-cased (`GET`, `FLUSH_ALL`, `VERSION`), `Path` the first key
as decision 8 writes it (none for a command with no key), `Account` the one logged in.

- `delay` and `drop` as for the other servers (`CommandStageFaults`); `accept` stage rules are the
  serving engine's, as for every server.
- `error` answers `SERVER_ERROR <reply>` in place of running the command. A reply that is empty or
  holds a carriage return or line feed is noted as not applied. `FaultReplyShapes` takes any text for
  `memcached` and `memcacheds`.
- `out-of-space` is asked at `FaultStage.StoreWrite` before `set`, `add`, `replace`, `append`,
  `prepend`, `cas`, `incr` and `decr`, whatever their outcome would be. A matching rule answers
  `SERVER_ERROR out of memory storing object` and changes nothing: no older item is deleted.
- `refuse-login` acts in the policy at a login made before login is done:
  `CLIENT_ERROR authentication failure`.
- `noreply` silences a fault's error line too; the command still does not run.

A login is not a command: neither the command stage nor the store-write stage is asked for it.

### 10. Limits

| Limit | Applies as | Answer |
| --- | --- | --- |
| `--head-timeout` (30 s) | from accept, the TLS handshake included, to the end of the first line and its data block; then from the first byte of a command to the end of its line and data block | close, no bytes |
| `--idle-timeout`, `--max-time` | `Surl.Core`'s | close, no bytes |
| `--max-connections`, `--max-connections-per-address` | `Surl.Core`'s, through the server's `IConnectionRefusalWriter` | `ERROR Too many open connections`, then close (memcached's own) |
| `--max-line`, `--max-filesize` | decisions 2 and 3 | |
| `--max-message`, `--max-request-head` | not applicable | |

### 11. Seeding, reading, resetting and snapshots

The Redis key surface (`SurlServer.Keys`, `set_key`, `read_key`, `list_keys`, `/v1/keys`) is not
changed and never reaches memcached items.

- **The store** is named `memcached`, held only when a `memcached` or `memcacheds` listen URL is
  served, registered after the Redis keyspace, never on disk. So `SurlServer.ResetAsync`,
  `SnapshotAsync`, `RestoreAsync`, their `surl-mcp` tools and control routes cover it with the
  others, and name it as `memcached`.
- **Its operations** (`ISurlStore.Operations`, ADR-0200 decision 5) are how every host seeds, reads
  and lists: `--seed memcached:set_item:...`, `SurlServer.RunStoreOperationAsync`, the
  `run_store_operation` tool and `POST /v1/stores/memcached/operations/{operation}`. No new tool and
  no new route is added.

  | Operation | Arguments (type; required unless said) | Result |
  | --- | --- | --- |
  | `set_item` (Seed) | `key` (Bytes), `value` (Bytes), `flags` (Integer, optional, 0), `expiry_milliseconds` (Integer, optional), `keep_on_reset` (Flag, optional) | nothing |
  | `read_item` (Read) | `key` (Bytes) | `key`, `value`, `flags`, `cas`, `byte_count` (of the value), `expires_at` |
  | `list_items` (List) | `pattern` (Text, a glob as Redis's `KEYS` reads one, written again in the memcached library), `after` (Bytes, optional), `limit` (Integer, optional, 100, 1 to 1000) | `has_more`, `items`: each `read_item`'s fields without `value` |

- **`Surl.Api`** adds:
  - `SurlServer.MemcachedItems`, a `SurlServerMemcachedItems`:
    `SetAsync(string key, string value, TimeSpan? expiry = null, uint flags = 0, CancellationToken)`
    and the `ReadOnlyMemory<byte>` overload; `GetAsync(string key, CancellationToken)` and the bytes
    overload, answering `SurlMemcachedItem(SurlMemcachedItemInfo Info, ReadOnlyMemory<byte> Value)`
    with `Text`; `ListAsync(string pattern, string? afterKey = null, int limit = 100,
    CancellationToken)`, answering `SurlMemcachedItemPage(IReadOnlyList<SurlMemcachedItemInfo>
    Items, bool HasMore)`;
  - `SurlMemcachedItemInfo(ReadOnlyMemory<byte> KeyBytes, uint Flags, ulong Cas, long ByteCount,
    DateTimeOffset? ExpiresAt)` with `Key`;
  - `SurlServerOptions.MemcachedItems`, `IReadOnlyList<SurlMemcachedSeed>`, empty by default:
    `SurlMemcachedSeed(ReadOnlyMemory<byte> Key, ReadOnlyMemory<byte> Value, TimeSpan? Expiry =
    null, uint Flags = 0)` with a `string` constructor. These are kept on reset.
  - Errors are the existing types: a refused seed is `SurlStoreOperationRefusedException` with the
    store `memcached` and the operation `set_item` (`SurlSeedRefusedException` names a `StoreKind`,
    and `memcached` has none); a key that is absent, or no memcached listen URL, is
    `SurlNotFoundException` on `GetAsync` and an empty page on `ListAsync`; a bad limit is
    `SurlReadRefusedException`.
- **`surl-mcp`** adds to `start_server` the property `memcached_items`: objects with `key` or
  `key_base64`, `value` or `value_base64`, and optional `flags` and `expire_ms`, refused as
  `redis_keys` is (ADR-0158 amendment 5). These are kept on reset.
- **A seed** never consults the fault plan and publishes `Seeded`. It takes a key of 1 to 250 bytes
  with no space, carriage return or line feed, a value of at most 1048576 bytes and an expiry of 1
  millisecond to 365 days. It replaces an item. It is refused, changing nothing, past a bound of
  decision 3, or when no `memcached` or `memcacheds` URL is served
  (`This instance holds no memcached items.`).
- **A read or listing** publishes nothing, asks no fault rule and removes nothing. A listing is in
  ordinal order of the key bytes.
- **Reset** empties the items, drops a pending flush, then writes the kept seeds back, their expiry
  measured again. Kept seeds are held to decision 3's bounds (ADR-0158 amendment 4). Statistics are
  not reset.
- **A snapshot** is a copy of the live items with flags, `cas` numbers and absolute deadlines; its
  bytes are key and value bytes. A pending flush is not in it, and a restore drops one.

### 12. As a stand-in

It embeds as any server does (port 0, in memory, no static state), its items are seeded before a
program starts and read after, each change is an event a test can wait on, and faults make it fail on
demand. Time comes from the injected `TimeProvider` and nothing is random. It shares no store with
another protocol: a cache is no protocol's mail, file or message.

### 13. Live clients in `Integration` tests

Two client libraries that are not ours, as live clients only: their output is never an expected value
or evidence.

| Library | Ubuntu 24.04 packages | What it is |
| --- | --- | --- |
| libmemcached, through PHP's `Memcached` class | `php-cli`, `php-memcached` | the C library most bindings use |
| `Cache::Memcached::Fast` for Perl | `libcache-memcached-fast-perl` | its own C implementation, not libmemcached |

- **Runner:** `ci.yml`'s `test` job, Linux leg, whose conformance step already runs
  `Surl.Conformance.UnitTests`. A step before it runs
  `sudo apt-get update && sudo apt-get install -y libcache-memcached-fast-perl php-cli php-memcached stunnel4`.
- **Tests:** `Conformance/Surl.Conformance.UnitTests/MemcachedClientsMeetSurlTests.cs`, `Integration`,
  `[OSCondition(OperatingSystems.Linux)]`. Each client's program is a C# string constant in that file,
  run as `php -r <program> -- <port>` and `perl -e <program> <port>` with `ProcessStartInfo.ArgumentList`.
  No script file is committed. A missing program or module (`perl -MCache::Memcached::Fast -e 1`,
  `php -r "exit(class_exists('Memcached') ? 0 : 1);"`) makes the test inconclusive, never passed,
  and each test writes the library's version to its output.
- **Login:** each client logs in by storing `alice s3cret` under the key `auth` as its first call on
  the connection it goes on using, with `--allow-plaintext-auth` on the plain listener.
- **TLS:** neither library speaks TLS. The TLS tests run `stunnel4` in client mode in front of
  `memcacheds` (`foreground = yes`, `client = yes`, one service with `accept = 127.0.0.1:<free
  port>` and `connect = 127.0.0.1:<surl's port>`), so the libraries' own bytes cross Surl's TLS.
  It proves nothing about a library's TLS.
- **Checked** on 2026-12-27: `php-memcached`, `libcache-memcached-fast-perl` and `stunnel4` are
  listed for Ubuntu 24.04 (universe) on packages.ubuntu.com, and the GitHub `ubuntu-24.04` runner
  image lists PHP 8.3.6 and Perl 5.38.2. **Not checked:** the install and the programs have not been
  run.

## Questions for the spec

Surl follows the answer in the second column until Stewart and both programs say otherwise.

| Question | Surl does |
| --- | --- |
| memcached 1.6.39's 1 MiB limit counts the key and item header too, so it refuses a value of 1048576 bytes; the spec refuses only over it. Which? | the spec: 1048576 bytes is stored |
| `append` or `prepend` whose joined value passes the limit is `NOT_STORED` in memcached; the spec does not say. | `NOT_STORED` |
| memcached logs in with the first two words of a login's data and ignores more; the spec calls anything but two words a bad format. | the spec |
| A login block not ended by `\r\n` is `CLIENT_ERROR bad command line termination` in memcached; the spec does not say. | that line |
| Does the refusal of a right password in clear text apply under `--allow-anonymous`, and so does R14 assume `--allow-plaintext-auth` or TLS? | it applies; R14 is tested with the option |
| `protocol.txt` forbids control characters in a key; memcached accepts them. | accepts them |
| "Any other command gets `ERROR`, and the connection stays open": memcached closes a line that ends in `HTTP/x`. | closes it |

## Consequences

- A test can point a memcached client at Surl, seed and read the cache, wait on changes and make it
  fail.
- 64 MiB and 1000000 items are fixed. A test that wants a full cache uses the `out-of-space` fault.
- Meta, binary and UDP memcached are not in this version (the spec, "Not in the first version").

## Alternatives considered

- **pymemcache.** It has native TLS, but driving it means writing Python, which the repository
  forbids, committed or not.
- **`libmemcached-tools`.** Command-line tools with no `cas`, and their login is SASL.
- **Calling `libmemcached.so` from C# by P/Invoke.** No script language, but it gives one library,
  not two, and much hand-written marshalling.
- **Dedicated `surl-mcp` tools and control routes like Redis's.** ADR-0200 made store operations the
  way a new store joins the hosts.
- **Answering `SERVER_ERROR` at the line bound.** memcached closes without a reply, and its
  behaviour decides.
- **Counting a per-item overhead instead of an item bound.** `bytes` would then not be what a test
  can add up.

## Amendment 1 - 2026-12-27: the specification's version 2 (BL-3045)

Decided by Claude under Stewart's delegation. The spec's
[version 2](https://github.com/StewartScottRogers/Surly/blob/52b370182/Documentation/Planning/Protocols-In-Work/Memcached.md)
answers the questions above. Where this amendment and the decisions differ, this amendment holds.

### One rule changes (decision 5)

A login uses the **first two words** of its data and ignores the rest, as memcached does. Fewer than two words is
`CLIENT_ERROR bad authentication token format` (R17). The same rule reads the optional login under the key `auth`
where no login is needed: when the first two words are a right login, nothing is stored, whatever follows them.

### The questions, answered

A value of exactly 1048576 bytes is stored; `append` or `prepend` past it is `NOT_STORED` (R16); a login block not
ended by `\r\n` is `CLIENT_ERROR bad command line termination` (R18); a right password in clear text is refused
under `--allow-anonymous` too, with nothing stored, so R14 needs `--allow-plaintext-auth` or TLS (R14, R15); control
characters in a key are accepted; an unknown command whose line ends in `HTTP/x` closes with no reply (R19).

### What building the server settled

- `MemcachedServerOptions` also has `AllowsPlaintextAuth`: decision 5's plain-text rule for the optional login needs it.
- Before login an `HTTP/` line is `CLIENT_ERROR unauthenticated`, as every other line is.
- `total_items` counts the values `set`, `add`, `replace`, `append`, `prepend` and `cas` stored, and seeds that go
  through them; `incr`, `decr` and `touch` do not add to it. `cmd_set` does not count a value refused for its size.
- A `bad data chunk` is answered without asking the fault plan: there is no command to run.
- Decision 6, two more maskings: after a `set` that may carry a password and was refused, or whose block did not end
  where it said, the next line is written `****` unless its first word is a command name; a line longer than
  1048576 bytes is written `****` and nothing after it on that connection is logged.

## Amendment 2 - 2026-12-27: the specification's versions 3 and 4 (BL-3051)

Decided by Claude under Stewart's delegation. The spec's
[version 3](https://github.com/StewartScottRogers/Surly/blob/19a82578c/Documentation/Planning/Protocols-In-Work/Memcached.md)
and
[version 4](https://github.com/StewartScottRogers/Surly/blob/305f699db/Documentation/Planning/Protocols-In-Work/Memcached.md)
say what becomes of numbers outside 32 bits. Where this amendment and the decisions differ, this amendment holds.
The rules were read from memcached 1.6.39's `util.c` and `proto_text.c`, built as it is by default where a C `long`
has 64 bits. The source was read, not run.

### Two number rules change (decision 2)

- **`exptime`, and the delay of `flush_all`** (`safe_strtol`): -9223372036854775808 to 9223372036854775807. The low
  32 bits count, as a signed number, so 4294967296 is 0 and never expires, and 2147483648 is below 0 and expired
  already (R20). Past 64 bits the line is refused as before (R21).
- **`flags`** (`safe_strtoul`): a number of up to 64 unsigned bits, of which the low 32 are kept, so 4294967303 is
  read back as 7. Past 18446744073709551615 the line is refused.
- **A negative `flags`** is read as `strtoul` reads it: negated modulo 2^64. `safe_strtoul` then refuses it when the
  result has its top bit set and the word holds a `-`. So `-1` to `-9223372036854775808` are refused, `-0` is 0, and
  `-9223372036854775809` to `-18446744073709551615` wrap to a small positive number and are accepted (the last is 1).
  Version 4's note to Surl expected a negative within the signed 64-bit range to wrap; the source refuses it, and
  the source is followed.

`bytes`, `unique`, `delta`, the `verbosity` level and a login's `bytes` keep their ranges. memcached wraps a data
length too; Surl goes on refusing one outside 0 to 2147483645, because a wrapped length would take another number of
bytes than the client declared. The redactor reads a storage line as the server does, so both take the same block.

### R22

After `CLIENT_ERROR bad data chunk`, reading goes on after the two bytes that follow the block (decision 2), so the
line ending left by `helloXX\r\n` is an empty line and is answered `ERROR`. Nothing changed for it.

## Amendment 3 - 2026-12-27: what decision 6 covers (BL-3049)

Decided by Claude under Stewart's delegation. Decision 6's heading names the event stream; it should not. The server's
redactor masks a password in what is logged (`-v`, the trace dumps, `--log-file`, `Surl.Api`'s `Log`), and the
event stream's byte events keep the bytes exactly as they crossed the connection, as ADR-0182 decision 4 decides for
every server: a test that reads `Surl.Api`'s `Exchanges` after a login sees the password it gave. No event of
decision 8 holds a value or a password. Nothing in the server changes.

Decision 13 as run (CI run 52143062843): `ubuntu-latest` is by then a newer Ubuntu than the 24.04 the decision
checked. Its packages gave PHP's memcached 3.4.0 over libmemcached 1.1.4, `Cache::Memcached::Fast` 0.28 with Perl
5.40.1 and stunnel 5.77, and all eight tests passed. They run in a step of their own, so that the log shows them.

## Amendment 4 - 2026-12-27: the client versions the live tests run against (BL-3059)

Decided by Claude under Stewart's delegation. The release workflow's Linux runners are Ubuntu 22.04, older than
decision 13 checked. `MemcachedClientsMeetSurlTests` has run against:

| Runner | PHP | php-memcached | libmemcached | `Cache::Memcached::Fast` (Perl) | stunnel |
| --- | --- | --- | --- | --- | --- |
| `ubuntu-22.04` | 8.1.2 | 3.1.5 (`3.1.5+2.2.0-14.1`) | 1.0.18 | 0.27 (5.34.0) | 5.63 |
| `ubuntu-latest` | 8.5.4 | 3.4.0 | 1.1.4 | 0.28 (5.40.1) | 5.77 |

**php-memcached 3.1.5 as packaged cannot pass `cas` an expiration.** Every `cas` and `casByKey` with that
argument throws `TypeError: ... ($expiration) must be of type int, int given` before anything is sent (CI run
52159655005). The package's patch `0002-generate-arginfo-from-stub-for-PHP-7-and-8` removes the last
`Z_PARAM_LONG(ignored)` from `php_memc_cas_impl` and leaves its `ZEND_PARSE_PARAMETERS_START(3, 5)`.
PHP 8.1's `ZEND_PARSE_PARAMETERS_END` asserts that the last argument read is the maximum, which a release
build compiles to `__builtin_unreachable()`, so a call that reaches that point is undefined behaviour and
ends in the type error. A call without the argument leaves the parsing early and works.

So the libmemcached program calls `cas` without an expiration on every version, which stores an item that
never expires, and then `touch` gives it its hour. That libmemcached's `cas` carries an expiration Surl
honours is therefore not proved; `Cache::Memcached::Fast`'s `cas` still passes one, and its test checks the
stored expiry.
