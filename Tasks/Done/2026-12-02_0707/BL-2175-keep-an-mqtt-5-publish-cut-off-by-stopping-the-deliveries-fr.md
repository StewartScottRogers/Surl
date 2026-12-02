---
id: BL-2175
title: Keep an MQTT 5 PUBLISH cut off by stopping the deliveries from holding its slot unsent
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-12-02
---
# BL-2175 — Keep an MQTT 5 PUBLISH cut off by stopping the deliveries from holding its slot unsent

## Goal

A one-shot read finishes for a client that acknowledges what it is sent, even when stopping the
delivery loop cuts off a `PUBLISH` the loop was writing or had still to resend.

## Context

Found by the review of BL-2167 (2026-11-28), by reading the code; no test shows it yet, so start with a
failing one. `Mqtt5OutboundDeliveries.NextPacketIdentifier` records a `PUBLISH` in the session's
in-flight set before it is written. `DisconnectAfterRetainedAsync` cancels the loop; a write cancelled
then, or a resumed session's resend not yet reached, leaves a slot held by a `PUBLISH` the client never
got, so it is never acknowledged. With Receive Maximum 1 the one-shot read then ends only at the Keep
Alive, `DISCONNECT` `0x8D`, and the Will is published.

## Acceptance criteria

- [x] A test in which a live QoS 1 delivery is being written when the one-shot `SUBSCRIBE` stops the loop
      shows the client receiving it whole, then, after its `PUBACK`s, every retained message and
      `DISCONNECT` `0x00`.
- [x] A test shows the same for a resumed session whose resend is still writing when the loop is stopped.
- [x] A stopping server's `DISCONNECT` `0x8B` still ends within its one-second write deadline.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

Decision: `RunAsync` takes a finish token (stops taking waiting messages, completes resends and the write in hand) and a cancel token. The one-shot read waits for that under the Keep Alive, restarting while writes progress; 0x8D/0x8E otherwise. Only `StopDeliveriesAsync` cuts a write off, so the 0x8B write deadline is unchanged.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Deliveries finish in-flight writes before the one-shot read; tests green
