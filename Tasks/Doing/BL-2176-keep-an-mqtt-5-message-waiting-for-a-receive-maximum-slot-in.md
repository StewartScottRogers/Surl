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
completed:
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

- [ ] A test with a persistent session, Receive Maximum 1 and two queued QoS 1 messages ends the
      connection before the first `PUBACK`; the resumed connection receives the first again with DUP 1 and,
      after its `PUBACK`, the second.
- [ ] A test shows the two arriving in their original order when a third was queued while no connection
      held the session (the ordering of MQTT 5.0 section 4.6).
- [ ] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
