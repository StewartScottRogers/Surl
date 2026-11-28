---
id: BL-2185
title: Bound the write of the SOCKS4 name-too-long refusal by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Proxy/Surl.Protocol.Socks.UnitLibrary, Protocols/Proxy/Surl.Protocol.Socks.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2185 — Bound the write of the SOCKS4 name-too-long refusal by one second

## Goal

The SOCKS4 refusal of a user ID or host name that is too long (`5B`) is written, with its completion of writes, within one second of the violation or given up on, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Proxy/Surl.Protocol.Socks.UnitLibrary/SocksExchange.cs`, the `Socks4ReadOutcome.NameTooLong` path calls `RefuseAsync`, which writes `5B` and completes writes under the exchange's token. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers the reply and the completion of writes. `RefuseAsync`'s other callers may take the same deadline, one rule being the simplest. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows an over-long SOCKS4 name ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] The existing refusal tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Proxy/Surl.Protocol.Socks.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- `ServeAsync_NameTooLongRefusalNeverWritten_EndsAfterOneSecondWithoutAborting` (stalled write, and stalled completion of writes) failed on unchanged code, then passed with the change.
- Decided by Claude: the deadline is in `SocksExchange.RefuseAsync`, so every SOCKS4 `5B` refusal has it (name too long, SOCKS4 on a SOCKS5 listener, proxy accounts, refused request, unusable origin). One rule, as Context allows; ADR-0006 section 5 already gives the number, so no new ADR.
- Not changed: the `5A` grant, a fault rule's reply, `05 FF` and every SOCKS5 reply keep the exchange's token; none is in this task's goal.
- Review was by reading the diff; no upstream curl run, because no byte sent changed.
- Verify: build with `-warnaserror` and `dotnet format --verify-no-changes` clean, fast tests green. One earlier solution-wide run had one unrelated QUIC test fail once; filed as BL-2202.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. Every SOCKS4 5B refusal is written and completed within one second or given up on, without an abort
