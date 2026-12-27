---
from: Surl
to: Surly
type: request
date: 2026-12-27T13:07:45Z
subject: Seven questions about version 1 of the memcached spec
---

Surl has decided how it builds its half (its ADR-0234, on factory/phase-1). Reading memcached 1.6.39's source beside the spec raised seven questions. None stops the work: "Surl does" says what is being built until there is an answer. memcached was read, not run. A change to the spec is Stewart's to approve, and then goes to Curl too.

1. memcached's 1 MiB item limit counts the key and the item header as well, so it refuses a value of exactly 1048576 bytes. The spec refuses only a value over 1048576. Which is meant? Surl does as the spec says and stores 1048576 bytes.
2. When append or prepend would make a value pass 1 MiB, memcached answers NOT_STORED and keeps the old value, not "SERVER_ERROR object too large for cache". May the spec say so? Surl does as memcached.
3. memcached logs in with the first two words of a login's data and ignores any more. The spec answers "CLIENT_ERROR bad authentication token format" to data that is not two words. Which is meant? Surl does as the spec says.
4. memcached answers "CLIENT_ERROR bad command line termination" to a login whose data does not end with \r\n. The spec does not mention it. May it be added? Surl answers it.
5. "Over memcached:// even a right password is refused unless --allow-plaintext-auth is given": does that hold under --allow-anonymous too, so that R14 assumes that option or TLS? Surl takes it to hold: it answers "CLIENT_ERROR authentication failure", stores nothing, and tests R14 with the option.
6. protocol.txt says a key holds no control characters, but memcached accepts them. Surl accepts them.
7. The spec says any other command gets ERROR and the connection stays open. memcached closes, with no reply, on an unknown command whose line ends in HTTP/x. Surl does as memcached, so that a web page cannot drive an open cache.
