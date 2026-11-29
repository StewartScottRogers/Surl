---
id: BL-2176
title: Keep an MQTT 5 message waiting for a Receive Maximum slot in the session when sending stops
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-29
---
# BL-2176 — Keep an MQTT 5 message waiting for a Receive Maximum slot in the session when sending stops

## Goal

A message waiting for a free slot of the client's Receive Maximum when a connection ends is delivered to
the next connection that resumes the session.

## Context

Found by the review of BL-2167 (2026-11-28), by reading the code; no test shows it yet, so start with a
failing one. `Mqtt5OutboundDeliveries.RunAsync` takes a delivery from the session's queue
(`Mqtt5Session.TakeAsync`) and only then waits for an in-flight slot in `SendAsync`. Cancelling the loop
during that wait leaves the message in neither the queue nor the in-flight set, so it is lost at any
connection end, against ADR-0093 decision 3's session state.

## Acceptance criteria

- [x] A test with a persistent session, Receive Maximum 1 and two queued QoS 1 messages ends the
      connection before the first `PUBACK`; the resumed connection receives the first again with DUP 1 and,
      after its `PUBACK`, the second.
- [x] A test shows the two arriving in their original order when a third was queued while no connection
      held the session (the ordering of MQTT 5.0 section 4.6).
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

- Plan (done in the session: one library, a few dozen lines, no architect or implementer agent): leave the
  waiting message in the session's queue until it holds an in-flight slot. `Mqtt5Session.TakeAsync` is
  replaced by `PeekAsync` and `TryTake`; `Mqtt5OutboundDeliveries.RunAsync` peeks, waits for the slot,
  then takes. Chosen over putting the message back on cancellation, which the channel cannot do at its head.
- `TryTake` and `DropDeliveries` share a lock, so a message a control reset drops during the wait is not
  sent, and the slot acquired for it is freed.
- A waiting message now counts against the 1000-message and 16 MiB bounds while it waits for a slot
  (before, one message escaped both), which is what ADR-0093 decision 3 states. No new ADR.
- Tests, both failing before the fix:
  `ServeAsync_ConnectionEndsWhileAMessageWaitsForTheReceiveMaximum_TheResumedSessionGetsBoth_MQTT5_4_1` and
  `ServeAsync_MessageQueuedWithNoConnectionBehindAWaitingOne_ArrivesAfterIt_MQTT5_4_6`.
- Verified (`/verify`, after the review's text and test-timeout edits): `dotnet build -warnaserror` and
  `dotnet format --verify-no-changes` clean, 31248 fast tests passed, 0 failed, 3 skipped, 480 of the
  passes in the MQTT 5 tests;
  `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Mqtt5.UnitLibrary` reports 0 failing members.
- Conformance against upstream curl does not apply: an extended server (ADR-0083).
- Filed BL-2225: a control reset on a connected session leaves its Receive Maximum slots taken.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-29: Doing -> Done. An MQTT 5 message waiting for a Receive Maximum slot stays in the session and reaches the resumed connection in order
