# Surl.Extended.Protocol.Memcached.UnitLibrary

An extended server (ADR-0083): it will answer the `memcached` and `memcacheds` schemes, which upstream curl does
not have. ADR-0234 decides how. It is judged by the shared specification (Memcached.md version 1) and memcached
1.6.39's `doc/protocol.txt`, never by the Curl port's output, and its unit tests replay bytes written from them.

What is here so far (BL-3044, ADR-0234 decisions 2 and 3) is the command reader and the item store. There is no
server yet: nothing answers a connection (BL-3045), and nothing seeds, lists, snapshots or publishes a change
(BL-3046).

- `MemcachedCommandReader` reads one connection's lines and data blocks, however their bytes are split.
  `ReadLineAsync` gives the line without its LF and one CR, or `LineTooLong` past `--max-line`
  (`AllowsLongRetrievalLines` raises a `get`, `gets`, `gat` or `gats` line to 1 MiB; the server sets it once no
  login is needed or one was made). `ReadDataBlockAsync` gives the declared bytes, or `Unterminated` when the two
  bytes after them are not CR LF; `DiscardDataBlockAsync` drops a block that is too large without holding it.
  Lines and blocks are separate calls because a login, a refused line and a value past its limit each treat the
  block differently.
- `MemcachedCommandLine.Read` reads what one line says: a `MemcachedCommand` (`MemcachedVerb`, keys, numbers,
  `NoReply`), a refusal (`MemcachedReplyLines`; no data block is taken for it), or an HTTP request line, which
  closes. It does not know whether a login is needed: before one, `set` lines are the server's to read.
- `MemcachedItems` is the cache, shared by every connection, each operation atomic: `Get`, `Set`, `Add`,
  `Replace`, `Append`, `Prepend`, `CompareAndSet`, `Delete`, `Increment`, `Decrement`, `Touch`, `GetAndTouch` and
  `FlushAll`. Time comes from the injected `TimeProvider`. It holds 64 MiB of key and value bytes and 1000000
  items; expired items are removed when found, and all of them before an operation is refused at a bound. A value
  is at most `MaxValueByteCount` (1 MiB, or a smaller `--max-filesize`). Keys are Latin-1 strings inside, one
  character for each byte. A `MemcachedItem` is never changed in place.

This library references `Surl.Protocol.Abstractions.UnitLibrary` only, and never another protocol server,
original or extended. Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener` here;
the transport comes from the listener seam.
