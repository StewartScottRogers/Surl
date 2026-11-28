---
id: BL-2167
title: Let a one-shot MQTT 5 read send more retained messages than the Receive Maximum
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-11-28
completed:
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

- [ ] A test with Receive Maximum 1 and two retained QoS 1 messages, the client sending `PUBACK` for
      each, receives `SUBACK`, both messages and `DISCONNECT` `0x00` with no clock advance.
- [ ] A test shows the same for QoS 2 messages with `PUBREC` and `PUBCOMP`.
- [ ] The client's Will is still discarded.
- [ ] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
