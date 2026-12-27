# Surl.Extended.Protocol.Memcached.UnitLibrary

An extended server (ADR-0083): it answers the `memcached` and `memcacheds` schemes, which upstream curl does
not have. ADR-0234 and its Amendment 1 decide how. It is judged by the shared specification (Memcached.md
version 2) and memcached 1.6.39's `doc/protocol.txt`, never by the Curl port's output, and its unit tests replay
bytes written from them.

Nothing registers the server yet, so `surl` does not serve it (BL-3047), and nothing seeds, lists, snapshots or
publishes a change to the items (BL-3046).

- `MemcachedServer` answers connections over the listener seam: every command, the login, the head timeout, the
  connection-limit refusal and the fault plan. Composition gives it `MemcachedServerOptions` (`AllowsAnonymous`,
  `AllowsPlaintextAuth`), the policy for the login a connection must make, a second policy over the same accounts
  with anonymous use off, plain-text logins allowed and no fault plan (for the login under the key `auth`), one
  `MemcachedItems` and a `TimeProvider`. No note or event holds a value or a password, and its redactor masks a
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
  `FlushAll`. Time comes from the injected `TimeProvider`. It holds 64 MiB of key and value bytes and 1000000
  items; expired items are removed when found, and all of them before an operation is refused at a bound. A value
  is at most `MaxValueByteCount` (1 MiB, or a smaller `--max-filesize`). Keys are Latin-1 strings inside, one
  character for each byte. A `MemcachedItem` is never changed in place.

This library references `Surl.Protocol.Abstractions.UnitLibrary` only, and never another protocol server,
original or extended. Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener` here;
the transport comes from the listener seam.
