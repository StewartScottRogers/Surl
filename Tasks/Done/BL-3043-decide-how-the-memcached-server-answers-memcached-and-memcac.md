---
id: BL-3043
title: Decide how the memcached server answers memcached and memcacheds
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0234-how-the-memcached-server-answers-memcached-and-memcacheds.md, Documentation/Planning/Decisions/README.md, Documentation/Conformance/Extended/Memcached.md, Documentation/Product/Requirements.md]
requirement: FR-105
created: 2026-12-27
completed: 2026-12-27
---
# BL-3043 — Decide how the memcached server answers memcached and memcacheds

## Goal

An ADR decides how `surl memcached://` and `memcacheds://` serve a stand-in cache, and a requirement matrix traces each decision to the task that builds it.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md. Stewart approved version 1. Expected bytes come from it and from memcached 1.6.39's `doc/protocol.txt`, never from the Curl port.
- Asked for by Surly's message `20261227T064820Z-Surly-to-Surl-Build-a-memcached-stand-in-...-209634`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Follow ADR-0106 (the Redis server), ADR-0158 (seeding, reset, snapshot and observation of its keys), ADR-0083 (extended servers), ADR-0100 (shared stores) and ADR-0232 (a scheme asked for before the port has it).
- Decide what the spec leaves open: the limits (ADR-0006), above all how much memory items may take when nothing is evicted, and what a client is answered at that limit; how a line with no end is bounded; what `verbosity` and the `stats` arguments answer; what an exchange and an item change publish on the event stream; how a login's bytes are redacted from the log and the event stream; and the `--fault` stages and commands.
- Decide how a test seeds, reads, lists, resets, snapshots and restores items through `Surl.Api`, `Surl.Mcp` and the control endpoint, growing the existing key surface and never repurposing it. Items are apart from the Redis keys, and Redis keys keep their current answers.
- Decide which two client libraries that are not ours, such as pymemcache and libmemcached, are used as live clients in `Integration` tests and on which CI runner. No package joins the solution and no Python is committed; say how the clients are installed and run within those rules, or choose others.
- Work through every case in the spec. Where `protocol.txt` or memcached's source disagrees with it, or it leaves a gap, write the question in the Notes for the coordinator to send.

## Acceptance criteria

- [x] `ADR-0234` exists, marked "Decided by Claude under Stewart's delegation", answers every point in the Context, and is listed in the folder's `README.md`.
- [x] `Documentation/Conformance/Extended/Memcached.md` lists the server-side requirements and cases M1 to M17, L1 to L4 and R1 to R14, each "covered by" a named task or "n/a: <reason>".
- [x] `Documentation/Product/Requirements.md` has FR-105 for the memcached server, written as intent until it is built.
- [x] Any question about the spec is written in the Notes for the coordinator to send to Surly.

## Notes

Decided in [ADR-0234](../../Documentation/Planning/Decisions/ADR-0234-how-the-memcached-server-answers-memcached-and-memcacheds.md); matrix in `Documentation/Conformance/Extended/Memcached.md`; dated notes added to BL-3044 to BL-3049.

Checked: the spec at `485535349`; memcached 1.6.39's `doc/protocol.txt` and, read and not run, `proto_text.c`, `memcached.c`, `items.c`, `util.c`, `authfile.c`; the Redis server, its store registration and its hosts' surface; the three client and tunnel packages' pages for Ubuntu 24.04 and the runner image's readme. Inferred, not run: how memcached answers at a limit with `-M`, that the packages install and work on the runner, and that `stunnel4` is the tunnel's command name there.

Questions for the coordinator to send to Surly, about the spec (version 1). Surl follows the answer given until told otherwise:

1. memcached 1.6.39's 1 MiB item limit counts the key and the item header too, so it refuses a value of exactly 1048576 bytes; the spec refuses only a value over 1048576. Which is meant? Surl stores 1048576 bytes.
2. When `append` or `prepend` would make a value pass 1 MiB, memcached answers `NOT_STORED` and keeps the old value, not `SERVER_ERROR object too large for cache`. May the spec say so? Surl does as memcached.
3. memcached logs in with the first two words of a login's data and ignores any more; the spec says data that is not two words gets `CLIENT_ERROR bad authentication token format`. Which is meant? Surl follows the spec.
4. memcached answers `CLIENT_ERROR bad command line termination` to a login whose data is not ended by `\r\n`; the spec does not mention it. May it be added? Surl answers it.
5. "Over `memcached://` even a right password is refused unless `--allow-plaintext-auth` is given": does that hold under `--allow-anonymous` too, so that R14 assumes that option or TLS? Surl takes it to hold, answers `CLIENT_ERROR authentication failure` and stores nothing, and tests R14 with the option.
6. `protocol.txt` says a key holds no control characters; memcached accepts them. Surl accepts them.
7. The spec says any other command gets `ERROR` and the connection stays open; memcached closes, with no reply, a line with an unknown command that ends in `HTTP/x`. Surl does as memcached.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. ADR-0234, the memcached requirement matrix and FR-105 written; fast tests 40957 passed, 0 failed
