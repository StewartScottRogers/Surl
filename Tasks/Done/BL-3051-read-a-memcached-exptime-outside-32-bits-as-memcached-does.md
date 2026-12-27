---
id: BL-3051
title: Read memcached exptimes and flags outside 32 bits as memcached does
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3047]
touches: [Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitTests, Documentation/Planning/Decisions/ADR-0234-how-the-memcached-server-answers-memcached-and-memcacheds.md, Documentation/Conformance/Extended/Memcached.md]
requirement: FR-105
created: 2026-12-27
completed: 2026-12-27
---
# BL-3051 — Read memcached exptimes and flags outside 32 bits as memcached does

## Goal

An `exptime` or `flags` that does not fit in 32 bits is treated as memcached 1.6.39 treats it.

## Context

- Version 3 of the shared specification: https://github.com/StewartScottRogers/Surly/blob/19a82578c/Documentation/Planning/Protocols-In-Work/Memcached.md, cases R20 and R21. Sent in Surly's message `20261227T144602Z-Surly-to-Surl-Memcached-spec-is-now-version-3-...-390491`.
- Checked in memcached 1.6.39's `util.c`: `safe_strtol` reads a C `long` and stores it in an `int32_t`, so on a system whose `long` has 64 bits the low 32 bits count, as a signed number. Only a number outside 64 bits is refused.
- `MemcachedNumbers.TryReadSigned` refuses everything outside 32 bits today. `MemcachedCommandLine` uses it for the `exptime` of the storage commands, `touch`, `gat` and `gats`, and for the delay of `flush_all`; memcached reads all of them with `safe_strtol`.
- Version 4 (https://github.com/StewartScottRogers/Surly/blob/305f699db/Documentation/Planning/Protocols-In-Work/Memcached.md, message `20261227T150914Z-Surly-to-Surl-...-400188`) adds two points. For `flags` over 4294967295 the low 32 bits are kept. Checked in `util.c`: the default build reads flags with `safe_strtoul`, an unsigned 64 bit number stored in a `uint32_t`; past 64 bits is refused. A negative one within the signed 64 bit range is accepted there too and wraps: decide it by the source and record it. And case R22: after `bad data chunk`, the line ending that is left is an empty line and gets `ERROR`, which decision 2 already says.
- The data length stays as it is: Surl goes on refusing one outside its range, although memcached wraps that too. The spec does not ask for it, and a wrapped length would take a different number of bytes than the client declared.

## Acceptance criteria

- [x] Tests replay R20, R21 and R22 with the spec's bytes over a connection.
- [x] Tests cover `set`, `gat` and `flush_all` with 4294967296 and 2147483648, both ends of the 64 bit range, and one past each end with its refusal; a refused `set` leaves its data line to be read as a command.
- [x] Tests cover `flags` of 4294967296 and 4294967303 read back as 0 and 7, the largest 64 bit number, and one past it with its refusal.
- [x] ADR-0234 has a dated amendment for versions 3 and 4, and the matrix has R20 to R22 with the tests that prove them.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Memcached.UnitLibrary` was run and reports 100% line and branch coverage and no failing member.

## Notes

- `flags` follows `safe_strtoul` as the source has it: a `-` word whose value, negated modulo 2^64, has its top bit set is refused, so `-1` to `-9223372036854775808` are refused, not wrapped as the Context line expected. `-0` is 0 and a magnitude past 2^63 wraps (ADR-0234 Amendment 2).
- Changed tests: the `MemcachedCommandLineTests.Read_BadArgument_IsRefusedWithItsLine` rows `set k 4294967296 0 1`, `set k 0 2147483648 1` and `set k 0 -2147483649 1` became the past-64-bit rows.
- Coverage on the final code: line 100, branch 100, 201 members, 0 failing, worst CRAP 10.
## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. memcached exptimes and delays count by their low 32 bits and flags likewise, as memcached 1.6.39 reads them; past 64 bits is refused
