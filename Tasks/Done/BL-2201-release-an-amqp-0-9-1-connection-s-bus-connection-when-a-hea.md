---
id: BL-2201
title: Release an AMQP 0-9-1 connection's bus connection when a heartbeat write fails
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-29
---
# BL-2201 — Release an AMQP 0-9-1 connection's bus connection when a heartbeat write fails

## Goal

An AMQP 0-9-1 connection whose heartbeat write throws still releases its consumers and bus connection, so unsettled deliveries go back to their queues.

## Context

Found by the code review of BL-2182 (2026-11-28), by reading the code; nothing was run. In `Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary`, `SendHeartbeatsAsync` (`Amqp0BrokerConnection.Heartbeats.cs`) catches only its own cancellation, and `ServeAsync` (`Amqp0BrokerConnection.cs`) awaits `heartbeatsRunning` directly. An `IOException` from a heartbeat write therefore leaves `ServeAsync` there: `consumers.RemoveOwnedBy`, the bus connection's disposal, `FinishWritingAsync` and the disposal of the cancellation sources are all skipped. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test that drops a consuming client sees its unacknowledged message ready again.

## Acceptance criteria

- [x] A test with a connection whose heartbeat write throws `IOException`, after a delivery the client never acknowledged, shows the message ready in its queue again once `ServeAsync` has ended.
- [x] The same test shows the `IOException` still escapes `ServeAsync`.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Test: `Amqp0BrokerConnectionTests.ServeAsync_HeartbeatWriteFails_RequeuesTheUnacknowledgedDeliveryAndThrows`.
  It failed on unchanged code (ready count 0, expected 1), so the defect was real.
- Fix: `ServeAsync` captures what `heartbeatsRunning` threw, as it already does for serving and
  the final writes, runs the cleanup, then throws. When more than one failed, serving's failure
  (or cancellation) is thrown first, then the heartbeats', then the final writes': a cancelled
  exchange still ends with its cancellation, which ADR-0112 decision 7's path expects.
- A failed heartbeat write still does not itself end the connection; it ends when the read ends
  or the peer has been silent for two intervals, as before.
- Pipeline: plan, tests and implementation were done in the session rather than by separate
  agents, the change being three lines in one file; review was by `code-reviewer` (nothing under
  Must fix; its two wording points applied). Conformance skipped: no option, exit code or wire
  byte changes. No `SurlExitCode` is involved.
- Verify: solution build clean with `-warnaserror`, format check clean, fast tests 31288 passed,
  0 failed, 3 skipped.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. An AMQP 0-9-1 connection whose heartbeat write throws now releases its consumers and bus connection, and the IOException still escapes ServeAsync
