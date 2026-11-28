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
completed:
---
# BL-2185 — Bound the write of the SOCKS4 name-too-long refusal by one second

## Goal

The SOCKS4 refusal of a user ID or host name that is too long (`5B`) is written, with its completion of writes, within one second of the violation or given up on, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Proxy/Surl.Protocol.Socks.UnitLibrary/SocksExchange.cs`, the `Socks4ReadOutcome.NameTooLong` path calls `RefuseAsync`, which writes `5B` and completes writes under the exchange's token. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers the reply and the completion of writes. `RefuseAsync`'s other callers may take the same deadline, one rule being the simplest. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows an over-long SOCKS4 name ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] The existing refusal tests still send the same bytes and close as before.
- [ ] `dotnet build Protocols/Proxy/Surl.Protocol.Socks.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
