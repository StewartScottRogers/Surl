---
id: BL-2184
title: Bound the write of the Telnet line-too-long reply by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Terminal/Surl.Protocol.Telnet.UnitLibrary, Protocols/Terminal/Surl.Protocol.Telnet.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2184 — Bound the write of the Telnet line-too-long reply by one second

## Goal

The Telnet server's `line too long` reply (a line past `--max-line`) is written within one second of the violation or given up on, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Terminal/Surl.Protocol.Telnet.UnitLibrary`, `TelnetSession.AnswerData` queues the reply (ADR-0025) and sets the session cut short; `TelnetProtocolServer` writes the queued bytes under the exchange's cancellation token. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers bytes queued ahead, the reply and any completion of writes (cut that wait off too: a TLS close_notify takes no token). Writes that do not close the connection are unchanged. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows an over-long line ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] The existing line-too-long tests still send the same bytes and close as before.
- [ ] `dotnet build Protocols/Terminal/Surl.Protocol.Telnet.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
