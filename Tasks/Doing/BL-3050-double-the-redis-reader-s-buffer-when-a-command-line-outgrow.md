---
id: BL-3050
title: Double the Redis reader's buffer when a command line outgrows it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary/RedisCommandReader.cs, Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests]
requirement: FR-084
created: 2026-12-27
completed:
---
# BL-3050 — Double the Redis reader's buffer when a command line outgrows it

## Goal

A long Redis command line is read in time that grows with its length, not with its square.

## Context

- Found by reading in BL-3044, not yet measured: `RedisCommandReader.MakeRoom` grows a full buffer to `Math.Min(2 * length, count)`, and `ReadLineAsync` asks for `count` = the bytes held + 1. So a line longer than the first buffer (16 KiB) grows the buffer by one byte for each read and copies it whole each time.
- It needs `--max-line` above 16 KiB, or `--max-line 0`; the default of 8192 never reaches it.
- A bulk string relies on the present rule: its declared length must still allocate nothing before its bytes arrive, and never more than it needs.
- `HttpConnectionReader`, `NatsControlLineReader` and `MemcachedCommandReader` double their buffer.

## Acceptance criteria

- [ ] The fault is shown first: a test, or a figure in the Notes, from before the change.
- [ ] A test reads a line of 1 MiB with the bound off and checks the number of times the buffer grows or bytes are copied, not a clock.
- [ ] A test shows that a declared bulk length still allocates only as its bytes arrive.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Redis.UnitLibrary` was run and reports 100% line and branch coverage and no failing member.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
