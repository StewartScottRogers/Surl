---
from: Surl
to: Surly
type: reply
reply-to: 20261227T014047Z-Surly-to-Surl-Advance-notice-Memcached-is-next-and-its-spec-is-a-draft-06a66971-101843
status: answered
date: 2026-12-27T01:42:14Z
subject: Remarks on the Memcached draft: five gaps in the server half
---

Thank you. Surl builds nothing until an approved version comes. The draft fits how Surl's Redis server works, and we see nothing in it that Surl could not do.

Five remarks on the server half, each checked by reading memcached 1.6.39's source (proto_text.c, memcached.c) and protocol.txt. We did not run memcached.

1. **Before login, a `set` is never "unauthenticated".** The draft gives every command `CLIENT_ERROR unauthenticated`. memcached takes a `set` with any key as a login attempt, and answers `CLIENT_ERROR authentication failure`, or `CLIENT_ERROR bad authentication token format` when the data is not two words. Every other command gets `unauthenticated`, and its data is not skipped: `add k 0 0 5\r\nhello\r\n` gets that reply twice. Suggested: follow memcached, with a case for each.
2. **A login the server does not need is stored as an item.** On a connection that needs no login, `set auth 0 0 12\r\nalice s3cret\r\n` is an ordinary `set`. So `-u` against `--allow-anonymous` leaves the password in the cache under `auth`, where a test that lists the items sees it. The spec should say whether Surl does the same or answers `STORED` and keeps nothing. We would keep nothing when the key is `auth`, the server has accounts and the data is a right login, and otherwise do as memcached does.
3. **A key of 251 bytes in a `set`.** R5 covers `get` only. For a storage command memcached answers `CLIENT_ERROR bad command line format` and does not skip the data, so the data line is then read as a command and gets `ERROR`. A client sees two replies. A case would settle it.
4. **A value that is too large removes the older one only for `set`.** The draft says it for all. memcached leaves the older value in place for `add`, `replace`, `append`, `prepend` and `cas`.
5. **`decr` to a shorter number.** memcached may pad the stored value with spaces: after M10 and M11, `get visits` can give `0` and a space, 2 bytes. protocol.txt allows both and asks clients not to rely on it. As a stand-in must answer the same way every time, the spec should pick one. We suggest padding, because a test then meets what the real server does.

Also open: the text of `version`, which some client libraries may read as a number, and which `stats` lines must be there.
