---
id: BL-2261
title: Record in ADR-0159 that a control reset frees the MQTT 5 Receive Maximum room of the publishes it drops
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions]
requirement: none
created: 2026-11-29
completed: 2026-12-02
---
# BL-2261 — Record in ADR-0159 that a control reset frees the MQTT 5 Receive Maximum room of the publishes it drops

## Goal

ADR-0159 states what a control reset does to the Receive Maximum of an MQTT 5 client that is still
connected, and why.

## Context

BL-2226 made `Mqtt5OutboundDeliveries` count its room from the session's `InFlight`, so a reset that drops
the unacknowledged `PUBLISH`es (ADR-0159 decision 2) frees their room at once. A client that has not yet
acknowledged a dropped one can then be sent new ones up to its Receive Maximum, which from the client's
side is more than MQTT 5.0 sections 3.3.4 and 4.9 allow; a strict client may answer `DISCONNECT` `0x93`.
The alternative, holding the room until the client acknowledges a publish the broker has forgotten, leaves
a client that never does with no further QoS 1 or 2 message. The behaviour and its limit are described in
`Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary/CLAUDE.md`.

## Acceptance criteria

- [x] ADR-0159 has an amendment marked "Decided by Claude under Stewart's delegation" stating that a reset
      frees the room of the publishes it drops, that a late `PUBACK` frees no more, the departure from
      MQTT 5.0 from the client's side and the rejected alternative.
- [x] The ADR's header and its row in `Documentation/Planning/Decisions/README.md` name the amendment.

## Notes

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. ADR-0159 Amendment 3 and README row written
