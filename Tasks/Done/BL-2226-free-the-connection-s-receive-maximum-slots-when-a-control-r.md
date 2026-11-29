---
id: BL-2226
title: Free the connection's Receive Maximum slots when a control reset drops an MQTT 5 session's unacknowledged publishes
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-29
---
# BL-2226 — Free the connection's Receive Maximum slots when a control reset drops an MQTT 5 session's unacknowledged publishes

## Goal

A client still connected when a control reset drops its session's unacknowledged `PUBLISH`es goes on
receiving new messages up to its Receive Maximum.

## Context

Found while delivering BL-2176 (2026-11-28), by reading the code; no test shows it yet, so start with a
failing one. `Mqtt5BrokerState.Reset` calls `Mqtt5Session.DropDeliveries` on a connected session
(ADR-0159 decision 2), which clears `InFlight`, but the connection's `Mqtt5OutboundDeliveries` keeps the
slots those publishes held: `Acknowledge` ignores a Packet Identifier no longer in flight, so no slot is
given back. A client with every slot taken then receives no further QoS 1 or 2 message on that
connection.

A narrower window, found by the review of BL-2176, is part of the same drop: a reset that runs after the
sending loop's `Mqtt5Session.TryTake` and before `NextPacketIdentifier` adds the message to `InFlight`
misses it, so it is sent and stays in flight after the reset.

## Acceptance criteria

- [x] A test with a connected client, Receive Maximum 1 and one unacknowledged QoS 1 `PUBLISH` resets the
      state; a message published afterwards reaches the client.
- [x] A test shows that after the reset the client's late `PUBACK` for the dropped publish does not let
      more `PUBLISH`es be unacknowledged than its Receive Maximum (`[MQTT-4.9.0-1]`).
- [x] Taking a waiting message and putting it in flight cannot straddle `DropDeliveries`, and a test shows
      it.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

- Fix: the semaphore of slots and `slotsOwed` are gone. Room is counted from `Mqtt5Session.InFlight`
  against the client's Receive Maximum (`WaitForRoomInFlightAsync`, `HasRoomInFlight`), and every removal,
  `DropDeliveries` included, wakes the sending loop. One sender at a time, so nothing is reserved.
- `TryTakeIntoFlight` takes the waiting message and puts it in flight under `InFlightGate`, which
  `DropDeliveries` also holds for the queue and `InFlight`. `queueHeadGate` is gone.
- Tests: `ResetSessions_ConnectedClientAtItsReceiveMaximum_...` (criterion 1),
  `Acknowledge_LatePubackForADroppedPublish_...` (2),
  `RunAsync_DeliveriesDroppedAsAMessageIsBeingSent_...` and `TryTakeIntoFlight_MessageDropped...` (3). The
  first five new tests failed before the fix. No test can run a drop between the take and the put, since
  nothing runs between them: that part rests on the single lock.
- Same drop, fixed with it: the resending of a resumed session's publishes now judges each one as it is at
  that moment, so a dropped one is not resent, and (found by review, older than this task) one answered
  `PUBREC` meanwhile gets `PUBREL`, not its `PUBLISH` again (`[MQTT-4.3.3-6]`).
- Choice: the room is freed at the reset, as criterion 1 requires, though the client may not yet have
  acknowledged the dropped publish. Holding the room until it does would stall a client that never does.
  Filed BL-2257 to amend ADR-0159: `Documentation/Planning/Decisions` was in BL-2221's `touches`.
- In the one-shot read, room a reset makes is seen after the client's next packet.
- `/feature` stages ran in the session, with `code-reviewer` for the review. No conformance run: upstream
  curl has no `mqtt5`.
- Measured: 487 MQTT 5 tests pass, library line and branch coverage 100%; whole solution build clean, fast
  tests 31321 passed in 83 projects.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A connected MQTT 5 client keeps receiving up to its Receive Maximum after a control reset drops its unacknowledged publishes
