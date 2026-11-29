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
completed:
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

- [ ] A test with a connected client, Receive Maximum 1 and one unacknowledged QoS 1 `PUBLISH` resets the
      state; a message published afterwards reaches the client.
- [ ] A test shows that after the reset the client's late `PUBACK` for the dropped publish does not let
      more `PUBLISH`es be unacknowledged than its Receive Maximum (`[MQTT-4.9.0-1]`).
- [ ] Taking a waiting message and putting it in flight cannot straddle `DropDeliveries`, and a test shows
      it.
- [ ] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
