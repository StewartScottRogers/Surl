---
id: BL-2181
title: Bound the write of every XMPP limit stream error by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2181 — Bound the write of every XMPP limit stream error by one second

## Goal

Every XMPP stream error sent before closing for a limit is given up on, with its completion of writes, one second after the violation, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitLibrary/XmppServerConnection.cs`, `ServeUntilClosedAsync` sends both the `XmppStreamErrorException` path (head timeout, `--max-message`) and the `endCondition` path (login deadline, slow consumer) to `WriteErrorAsync` under `context.CancellationToken`, chained behind queued writes (`WriteAfterAsync`). The cancellation farewell (`FarewellWriteDeadline`) is already bounded. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers bytes queued ahead, the error and the completion of writes (cut the wait off too: a TLS close_notify takes no token). One rule for every stream error that closes is the simplest form, as BL-2140 did. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows an over-limit stanza ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] Tests show the same for the head timeout, the login deadline and the slow consumer, one of them with a stalled write queued ahead of the error.
- [x] The existing stream error tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Built to ADR-0006 section 5 and amendment 3; no new decision record. Done in the session without subagents (one library, one rule), as BL-2140 was.
- The six new tests failed on the unchanged code and pass with the change.
- One rule for every stream error that closes, `conflict` and the farewell included. `FarewellWriteDeadline` is renamed `ClosingErrorWriteDeadline`.
- The second starts at the first violation (`RequestEnd`, the caught stream error, or the cancellation); a later one does not restart it. Without that, each further stanza routed to a slow consumer would give the close more time.
- Every write of the stream ends at the deadline, so a write already stalled when the login deadline or slow consumer strikes is cut off too. Consequence: a stream asked to end while busy for more than a second (a `delay` fault) closes without its error, as "from the violation" says. Stated in the library's `CLAUDE.md`.
- A write given up on while waiting its turn still leaves the writes ahead of it to be waited for, so the farewell is never interleaved with a routed stanza.
- Completing the writes is inside the deadline and its wait is cut off too.
- Tests: `XmppClosingDeadlineTests` and one in `XmppStanzaRouterTests` (slow consumer). 401 XMPP tests pass, 8 repeated runs; `Measure-CodeQuality.ps1` on the library: 0 failing members; solution build 0 warnings, 31110 fast tests passed, format clean.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. Every XMPP stream error that closes a connection is given up on one second after the violation, without an abort
