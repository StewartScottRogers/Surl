---
id: BL-2142
title: Write the MQTT 5 broker's refusals and DISCONNECTs within the one-second write deadline
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2142 — Write the MQTT 5 broker's refusals and DISCONNECTs within the one-second write deadline

## Goal

The `mqtt5` and `mqtt5s` broker gives up on a refusing `CONNACK` or a server `DISCONNECT`, those for a limit included, one second after it decides to send it, and then closes gracefully. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2143 re-states NFR-017.

## Context

Found while working BL-2120 (2026-11-28). In `Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary/Mqtt5BrokerConnection.cs`, `DisconnectAsync` (packet too large `0x95`, quota `0x97`, receive maximum `0x93` and the rest) stops deliveries and writes under no deadline, and `RefuseConnectAsync` (`CONNACK` `0x95`, `0x97` and the rest) does the same, so a peer that stops reading holds the connection until the idle timeout. ADR-0006 section 5 gives a limit's refusal a one-second write deadline. ADR-0093's DISCONNECT table also says `0x8B` Server shutting down is written within that one second, but `ShutdownNoticeTimeout` is 2 s: make it one second too. The deadline runs on `context.TimeProvider` and covers stopping the deliveries and waiting for the write gate. When it passes, note it and close without aborting. `mqtt5+ws` shares this code; keep it working. A connection past a connection limit is closed with no bytes, as ADR-0006 section 5 says for framed protocols; leave it. Stand-in: a test with a stalled client sees the exchange end at the deadline, and a Will is still settled as before; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a `DISCONNECT` `0x95` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection.
- [x] A test shows the same for a refusing `CONNACK`.
- [x] A test shows the `0x8B` shutdown notice is given up on after one second.
- [x] A test shows the same bound when a delivery in progress never completes.
- [x] The existing tests still send the same bytes, and `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean with the fast tests passing and no `TestCategory=Integration` needed.

## Notes

Delivered in the session (the change is small and in one library), no separate planning agents and no new
ADR: ADR-0006 section 5 and ADR-0093 decision 6 already decide the one second.

- `Mqtt5BrokerConnection.Farewell.cs`: `SendFarewellAsync` gives every refusing `CONNACK` and every broker
  `DISCONNECT` (`0x00` of the one-shot read and `0x8B` included) `FarewellWriteDeadline`, one second on
  `context.TimeProvider`, to stop the deliveries, take the write gate and write. Past it the packet is noted
  as given up on and the delivery still writing is not waited for again.
- `0x8B`: `ShutdownNoticeTimeout` (2 s) is gone. The give-up note now reads like the others
  ("The DISCONNECT 0x8B was not written within its 1-second write deadline; ..."); the one test that pinned
  the old text moved to `Mqtt5BrokerTests.Farewell.cs`. No bytes changed.
- Choice: `mqtt5+ws` writes a close `1000` after the broker, which would have held a stalled client until the
  idle timeout, so `Mqtt5WebSocketServer.CloseWriteDeadline` gives it one second of its own (ADR-0006
  section 5's rule applied to it). A stalled WebSocket client therefore ends after at most two seconds.
- Choice: the one-shot read's retained `PUBLISH`es are not farewells and keep the exchange's token; the
  deadline starts when the `DISCONNECT` `0x00` after them is decided.
- Verified: whole solution builds with `-warnaserror`, format check clean, fast tests 30,953 passed, 0 failed,
  3 skipped; the 14 MQTT 5 integration tests pass; the library measured 100% line and branch coverage.
- Filed as follow-ups, found by reading the code: BL-2160 (a failed delivery write skips settling the
  session and Will), BL-2161 (a one-shot read past the Receive Maximum waits for the idle timeout), BL-2162
  (a limit's cancellation is answered `0x8B`, where ADR-0093 says close with no bytes).

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. The mqtt5 broker gives up on a refusing CONNACK or a DISCONNECT after one second and closes without aborting
