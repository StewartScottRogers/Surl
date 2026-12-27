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
completed: 2026-12-27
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

- [x] The fault is shown first: a test, or a figure in the Notes, from before the change.
- [x] A test reads a line of 1 MiB with the bound off and checks the number of times the buffer grows or bytes are copied, not a clock.
- [x] A test shows that a declared bulk length still allocates only as its bytes arrive.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Redis.UnitLibrary` was run and reports 100% line and branch coverage and no failing member.

## Notes

- Fault shown before the change with `ReadCommandAsync_InlineLineOfOneMebibyteWithNoMaxLine_DoublesTheBufferSevenTimes` set to a 64 KiB line: the reader used 49160 buffers (49159 growths of one byte, 2,013,700,117 bytes copied, computed from those lengths) where 8 were expected. The 1 MiB line was not run before the change.
- After: a 1 MiB line uses 8 buffers, 16 KiB doubling to 2 MiB (7 growths, 2,080,768 bytes copied). Coverage measured: 100% line, 100% branch, 556 members, 0 failing, worst CRAP 10.
- A line now doubles the buffer (`ReadMoreAsync(Array.MaxLength, ...)`); a bulk string still passes its declared length as the most the buffer may grow to. The two bulk-string tests passed before and after the change.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. A Redis command line longer than the first buffer now doubles it; a bulk string still allocates only as its bytes arrive.
