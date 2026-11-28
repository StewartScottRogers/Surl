---
id: BL-2167
title: Let a one-shot MQTT 5 read send more retained messages than the Receive Maximum
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests, Documentation/Planning/Decisions/ADR-0093-how-the-mqtt-5-broker-answers-mqtt5-mqtt5s-and-mqtt5-ws.md]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2167 — Let a one-shot MQTT 5 read send more retained messages than the Receive Maximum

## Goal

With `--mqtt5-disconnect-after-retained`, a client that acknowledges what it is sent receives every
retained message and `DISCONNECT` `0x00`, even when the QoS 1 and 2 ones outnumber its Receive Maximum.

## Context

Found while working BL-2142 (2026-11-28), by reading the code; no test shows it yet, so start with a
failing one. `Mqtt5BrokerConnection.DisconnectAfterRetainedAsync` runs inside the loop that reads the
client's packets and calls `Mqtt5OutboundDeliveries.SendAsync` for each retained message. `SendAsync`
waits for an in-flight slot, and slots are freed only when that same loop reads a `PUBACK` or `PUBCOMP`,
so the connection waits until the idle timeout. ADR-0093 decision 9 describes the one-shot read.

## Acceptance criteria

- [x] A test with Receive Maximum 1 and two retained QoS 1 messages, the client sending `PUBACK` for
      each, receives `SUBACK`, both messages and `DISCONNECT` `0x00` with no clock advance.
- [x] A test shows the same for QoS 2 messages with `PUBREC` and `PUBCOMP`.
- [x] The client's Will is still discarded.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

- Plan: no separate architect stage (one method in one library). Both acceptance tests failed first
  (the second `PUBLISH` never arrived).
- Fix: `DisconnectAfterRetainedAsync` calls `ReadUntilRoomForAsync`, which reads the client's packets
  under the Keep Alive until `Mqtt5OutboundDeliveries.HasRoomFor` says a slot is free. It stays on the
  one reading loop, so no second reader or concurrent sender was added.
- Decision (Claude, ADR-0093 decision 9 amendment): while waiting, a further `SUBSCRIBE` is noted and
  not answered; every other packet is answered as usual; `DISCONNECT` `0x00` does not wait for the
  last message's acknowledgement.
- ADR-0093 was added to `touches` for that amendment; no task in Doing names it.
- Tests: `Mqtt5BrokerTests.DisconnectAfterRetainedFlowControl.cs`. MQTT 5 library 100% line and branch
  coverage (measured before the last test-only change).
- No pinned-curl run: `mqtt5` is an extended scheme (ADR-0083); bytes are written from MQTT 5.0.
- Follow-ups from the review, both older than this task: BL-2175, BL-2176.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A one-shot MQTT 5 read reads acknowledgements while the retained messages outnumber the Receive Maximum, then sends them all and DISCONNECT 0x00
