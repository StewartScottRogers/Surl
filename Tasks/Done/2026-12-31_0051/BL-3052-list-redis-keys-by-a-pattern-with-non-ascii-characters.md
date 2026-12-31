---
id: BL-3052
title: List Redis keys by a pattern with non-ASCII characters
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests, Application/Surl.Api.UnitTests]
requirement: FR-061
created: 2026-12-27
completed: 2026-12-27
---
# BL-3052 — List Redis keys by a pattern with non-ASCII characters

## Goal

Listing Redis keys from a host with a pattern such as `café:*` finds the keys a client wrote in UTF-8.

## Context

- Found by reading while BL-3048 was done; no test shows it yet. `RedisKeys.Name` holds a key as one character per byte (Latin-1), so the UTF-8 key `café:1` is held as `cafÃ©:1`. `RedisKeyspace.ListKeys` compares the caller's pattern with that name without converting it, so a pattern with a character outside ASCII does not match.
- `Surl.Api`, `Surl.Mcp` and the control endpoint all list keys through `RedisKeyspace.ListKeys`.
- Memcached items already do this: a pattern is matched as its UTF-8 bytes (BL-3048).
- Check first how `KEYS` and `SCAN` get their pattern from the wire bytes. If they are right, they do not change.

## Acceptance criteria

- [x] A test that failed before the change lists a UTF-8 key by a non-ASCII pattern through `RedisKeyspace.ListKeys`, and one does it through `Surl.Api` for a key written over Redis.
- [x] Tests show that `KEYS` and `SCAN` match a UTF-8 pattern over a connection, and that ASCII patterns answer as before; no existing test is edited.
- [x] The documentation of `ListKeys` says how the pattern is matched, including what `?` counts.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Redis.UnitLibrary` was run and reports 100% line and branch coverage and no failing member.

## Notes

- `KEYS` and `SCAN` were already right: both turn the wire bytes into one character per byte. New tests over a connection passed before the change; they did not change.
- Only `RedisKeyspace.ListKeys` changed: it matches the pattern as its UTF-8 bytes, so `Surl.Api`, `Surl.Mcp` and the control endpoint get it. `?` counts one byte, as in `KEYS`.
- Before the change the `café:*` and `*é:1` cases and the `Surl.Api` test failed.
- Measured 2026-12-27: line 100, branch 100, 556 members, 0 failing, worst CRAP 10.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. RedisKeyspace.ListKeys matches a pattern as its UTF-8 bytes, so Surl.Api, Surl.Mcp and the control endpoint find non-ASCII keys
