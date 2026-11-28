---
id: BL-2192
title: Bound the write of every HTTP proxy limit refusal by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary, Protocols/Http/Surl.Protocol.HttpProxy.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2192 — Bound the write of every HTTP proxy limit refusal by one second

## Goal

Every limit refusal the HTTP proxy writes itself (408, 431, 413, 504) is given up on one second after the violation, with its completion of writes, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary/HttpProxyExchange.cs`, `AnswerAsync` and `WriteAnswerAsync` write and complete under the exchange's token (`Cancellation`). Limit answers are ADR-0088 decision 7's. Check `HttpProxyExchange.Http2.cs` for its own limit answers too. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers bytes queued ahead, the refusal and the completion of writes (cut the wait off too: a TLS close_notify takes no token). Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows a 431 ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] Tests show the same for the 408, 413 and 504 answers the proxy writes for a limit.
- [ ] The existing refusal tests still send the same bytes and close or keep the connection as before.
- [ ] `dotnet build Protocols/Http/Surl.Protocol.HttpProxy.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
