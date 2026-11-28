---
id: BL-2183
title: Bound the write of every AMQP 1.0 limit close by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests, Documentation/Planning/Decisions/ADR-0107-how-the-amqp-1-0-container-answers-amqp1-and-amqp1s.md]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2183 — Bound the write of every AMQP 1.0 limit close by one second

## Goal

Every AMQP 1.0 `close` sent for a limit (idle time-out, oversize frame, partial deliveries past the message size) is written within one second of the violation or given up on, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary/Amqp1ContainerConnection.cs` (and its `.Open.cs` and `.Transfers.cs` parts), `CloseUnderGateAsync` waits for the state gate, and `CloseWithErrorAsync` writes the close and completes writes, all under the exchange token. `CloseForALimitAsync` (`--max-time`, `LimitCloseWriteDeadline`) is already bounded. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers the gate waits, bytes queued ahead, the close and the completion of writes (cut the wait off too: a TLS close_notify takes no token). Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows an oversize frame ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] Tests show the same for the idle time-out and for partial deliveries past the limit.
- [x] A test shows the same when a stalled delivery holds the state gate or write gate ahead of the close.
- [x] The existing close tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Failing tests first: all 8 new tests in `Amqp1ContainerConnectionTests.CloseWriteDeadline.cs` failed on unchanged production code.
- Fix: `Amqp1ContainerConnection.ErrorClose.cs` holds every error close behind one deadline, `ErrorCloseWriteDeadline` (renamed from `LimitCloseWriteDeadline`, which no longer said what it bounds). Past it, `writesCancellation` cuts off a delivery stalled ahead, so the state gate is released and the exchange ends.
- Decision (Claude under Stewart's delegation, ADR-0107 BL-2183 amendment): every `close` carrying an error is bounded, not only the three limits named; one path, and no client gains from a longer wait. `touches` gained that ADR; no task in Doing names it.
- `--max-time`'s close also gained the cut-off on completing writes (a TLS close_notify takes no token).
- Not covered, by design of the state gate: while a stalled write holds it, a transfer past the partial-delivery limit is not yet judged, so its second has not started; the exchange's own limits end such an exchange. Recorded in the same amendment.
- The pre-open refusal now writes `open` inside the deadline; same bytes.
- Verified 2026-11-28: solution build 0 warnings, fast tests pass (83 assemblies), AMQP 1.0 tests 1001/1001 six runs in a row, `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Amqp1.UnitLibrary` 0 failing members.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. Every AMQP 1.0 error close, the limit closes included, is written within one second of the violation or given up on, and the connection ends without an abort.
