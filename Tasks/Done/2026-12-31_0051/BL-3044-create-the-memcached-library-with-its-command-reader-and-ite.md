---
id: BL-3044
title: Create the memcached library with its command reader and item store
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3043]
touches: [Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitTests, Surl.slnx]
requirement: FR-105
created: 2026-12-27
completed: 2026-12-27
---
# BL-3044 — Create the memcached library with its command reader and item store

## Goal

A new library reads memcached text commands from a byte stream and keeps items in memory as memcached 1.6.39 does, with no network and no server yet.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md. Stewart approved version 1. Expected bytes come from it and from memcached 1.6.39's `doc/protocol.txt`, never from the Curl port.
- Asked for by Surly's message `20261227T064820Z-Surly-to-Surl-Build-a-memcached-stand-in-...-209634`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Create the pair of projects with the `new-project` skill: `Surl.Extended.Protocol.Memcached.UnitLibrary` and `.UnitTests`, in `Protocols/DataStore`, beside Redis. Neither library references the other.
- The store holds value, flags, expiry and the `cas` number, and takes time from the injected `TimeProvider`. It is safe for many connections at once.
- The reader never throws on what a peer sends. Names are lower case. A line refused before its data block leaves that data to be read as a line of its own (R9).
- A value over 1048576 bytes is read and dropped without being held; after `set` the older value goes too, after any other command it stays (R13).

## Acceptance criteria

- [x] Reader tests cover M1, M5 and M7 with the spec's bytes, R5 to R9, `noreply`, several commands in one read, and M1 one byte at a time.
- [x] Store tests cover set, add, replace, append, prepend, cas, delete, incr, decr with its padding (R10), touch, `flush_all` with its delay, and the four meanings of `exptime`.
- [x] Tests cover the item memory limit and the unended line as ADR-0234 decides, and two connections changing one item at once.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Memcached.UnitLibrary` was run and reports 100% line and branch coverage and no failing member.

## Notes

- 2026-12-27 (BL-3043): build to ADR-0234 decisions 2, 3 and 8. The store is `MemcachedItems`; 64 MiB and 1000000 items (let a constructor take smaller bounds for tests); a value's limit is the smaller of 1048576 and a non-zero `--max-filesize`; a line past `--max-line` (retrieval lines: the larger of it and 1048576) closes with no reply.

- 2026-12-27: Built: `MemcachedCommandReader` (lines and data blocks), `MemcachedCommandLine` (what a line says) and `MemcachedItems`. Coverage 100% line and branch, 0 failing members, 157 tests.
- For BL-3045: an oversized `set` is `Delete(key)` then `DiscardDataBlockAsync`; before login the server reads `set` lines itself (`MemcachedCommandLine` knows no login); the reader has no wait-for-first-byte method yet for `--head-timeout`; the reply lines of the data block and the store outcomes are still to be written.
- For BL-3046: expired items are removed when found, and all of them only when an operation would otherwise be refused at a bound or `ItemCount`/`ByteCount` is read, so their `Deleted` events come then.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. The memcached library reads lines, data blocks and command words and keeps items as memcached 1.6.39 does; no server yet.
