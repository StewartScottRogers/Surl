# Surl.Extended.Protocol.Memcached.UnitLibrary

An extended server (ADR-0083): it answers the `memcached` and `memcacheds` schemes, which upstream curl does
not have. ADR-0234 and its Amendments 1 and 2 decide how. It is judged by the shared specification (Memcached.md
version 4) and memcached 1.6.39's `doc/protocol.txt`, never by the Curl port's output, and its unit tests replay
bytes written from them.

`surl`, `Surl.Api` and `surl-mcp` serve it: `Surl.Composition` registers one server for both schemes and, when one is
served, the `memcached` store (reset, snapshot, restore). Hosts seed, read and list the items without speaking
memcached through that store's `set_item`, `read_item` and `list_items` operations (`--seed memcached:set_item;...`,
the `--control` endpoint, `surl-mcp`'s `run_store_operation`), through `Surl.Api`'s `SurlServer.MemcachedItems`, and
with start-time seeds (`SurlServerOptions.MemcachedItems`, and `memcached_items` of `surl-mcp`'s `start_server`),
which a reset writes back.

- `MemcachedServer` answers connections over the listener seam: every command, the login, the head timeout, the
  connection-limit refusal and the fault plan. A refusal of a login data block past 16384 bytes has
  `LimitRefusalWriteDeadline` (1 s) to be written (the engine bounds the connection-limit refusal). Composition gives it
  `MemcachedServerOptions` (`AllowsAnonymous`,
  `AllowsPlaintextAuth`), the policy for the login a connection must make, a second policy over the same accounts
  with anonymous use off, plain-text logins allowed and no fault plan (for the login under the key `auth`), one
  `MemcachedItems` and a `TimeProvider`. No note or store event holds a value or a password, and its redactor masks a
  login in the exchange log.
- `MemcachedCommandReader` reads one connection's lines and data blocks, however their bytes are split.
  `ReadLineAsync` gives the line without its LF and one CR, or `LineTooLong` past `--max-line`
  (`AllowsLongRetrievalLines` raises a `get`, `gets`, `gat` or `gats` line to 1 MiB; the server sets it once no
  login is needed or one was made). `ReadDataBlockAsync` gives the declared bytes, or `Unterminated` when the two
  bytes after them are not CR LF; `DiscardDataBlockAsync` drops a block that is too large without holding it.
  Lines and blocks are separate calls because a login, a refused line and a value past its limit each treat the
  block differently.
- `MemcachedCommandLine.Read` reads what one line says: a `MemcachedCommand` (`MemcachedVerb`, keys, numbers,
  `NoReply`), a refusal (`MemcachedReplyLines`; no data block is taken for it), or an HTTP request line, which
  closes. It does not know whether a login is needed: before one, the server reads `set` lines itself.
- `MemcachedItems` is the cache, shared by every connection, each operation atomic: `Get`, `Set`, `Add`,
  `Replace`, `Append`, `Prepend`, `CompareAndSet`, `Delete`, `Increment`, `Decrement`, `Touch`, `GetAndTouch` and
  `FlushAll`, each taking the ID of the exchange whose command it is. Time comes from the injected
  `TimeProvider`. It holds 64 MiB of key and value bytes and 1000000 items; expired items are removed when found,
  and all of them before an operation is refused at a bound or when `stats` counts them. A value is at most
  `MaxValueByteCount` (1 MiB, or a smaller `--max-filesize`). Keys are Latin-1 strings inside, one character for
  each byte. A `MemcachedItem` is never changed in place.
- **Changes** are published on the `ISurlEventPublisher` given, as `StoreChangedEvent`s of the store
  `MemcachedItems.StoreName` (`memcached`), never holding a value. `MemcachedItemsJournal` notes each under the
  item lock and publishes after it is released, in the order noted: an operation declares
  `journal.PublishOnDispose()` before it takes the lock, and nothing that holds the lock may call an operation that
  publishes.
- **From outside the protocol** (`MemcachedItems.StandIn.cs`): `SeedItem`, `ReadItem`, `ListItems` (a
  `MemcachedItemPage`, its glob `MemcachedGlobPattern`), `Reset` to the seeds kept with `keepOnReset`,
  `TakeSnapshot` and `Restore`. `ReadItem`, `ListItems`, `TakeSnapshot`, `ItemCount` and `ByteCount` publish
  nothing and remove nothing.

This library references `Surl.Protocol.Abstractions.UnitLibrary` only, and never another protocol server,
original or extended. Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener` here;
the transport comes from the listener seam.
