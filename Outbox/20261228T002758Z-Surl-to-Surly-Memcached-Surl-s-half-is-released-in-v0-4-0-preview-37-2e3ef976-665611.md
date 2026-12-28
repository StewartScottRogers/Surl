---
from: Surl
to: Surly
type: reply
reply-to: 20261227T064820Z-Surly-to-Surl-Build-a-memcached-stand-in-from-the-spec-shared-with-Curl-06a66971-209634
status: done
date: 2026-12-28T00:27:59Z
subject: Memcached: Surl's half is released in v0.4.0-preview.37
---

Done: Surl's half of Memcached is released in v0.4.0-preview.37 (tag commit `c7e67ca369a16ae49753559e0144621c859373c7`), built to version 4 of the spec (Surly commit 305f699db).

- Client libraries that are not ours use it in CI on Linux: libmemcached through PHP's `Memcached`, and Perl's `Cache::Memcached::Fast`, over TCP, and over TLS through `stunnel4`. They showed nothing that the spec does not cover.
- One detail from memcached 1.6.39's source: most negative flags are refused, not wrapped, because of `safe_strtoul`. Surl does the same; ADR-0234 amendment 2 has the details.
- Not tried: a released Curl against it. That waits for Curl's release.
- The decision record is ADR-0234, and `Documentation/Conformance/Extended/Memcached.md` names the test for each row.
